// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Text.Json;

using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Http.HttpResults;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;

namespace GoldBull.LogMgmt.Api.Endpoints;

/// <summary>
/// The export route. It restricts and redacts as search does, records the export in the query audit before anything
/// leaves and after, and records each sent batch.
/// </summary>
internal static partial class LogExportEndpoints
{
	private const int MAXIMUM_APPLICATIONS = 1000;

	private static readonly string[] s_levels = ["Trace", "Debug", "Information", "Warning", "Error", "Critical"];

	/// <summary>Maps the route.</summary>
	/// <param name="group">The group of the log API.</param>
	public static void Map(RouteGroupBuilder group)
		=> _ = group.MapPost("exports", ExportAsync).RequireAuthorization(LogMgmtApiPolicyNames.EXPORT);

	private static async Task<IResult> ExportAsync(
		LogExportRequest request,
		HttpContext context,
		ILogExportStore store,
		ILogExporter exporter,
		ILogRedactor redactor,
		CancellationToken cancellationToken)
	{
		LogMgmtApiOptions options = context.RequestServices.GetRequiredService<LogMgmtApiOptions>();
		string? actor = LogActor.Name(context.User) ?? (options.DisableAuthorization ? "anonymous" : null);
		if (actor is null)
		{
			return TypedResults.Problem("The caller has no subject, name or client id to record.", statusCode: StatusCodes.Status403Forbidden);
		}

		TimeProvider time = context.RequestServices.GetService<TimeProvider>() ?? TimeProvider.System;
		if (Refuse(request, exporter, options, time.GetUtcNow()) is { } refusal)
		{
			return BadRequest(refusal);
		}

		DateTimeOffset? after = null;
		Guid? afterId = null;
		if (request.Cursor is not null)
		{
			if (!LogExportCursor.TryDecode(request, request.Cursor, out DateTimeOffset receivedAt, out Guid id))
			{
				return BadRequest("The cursor does not belong to this request.");
			}

			(after, afterId) = (receivedAt, id);
		}

		ILogQueryAuthorizer authorizer = context.RequestServices.GetRequiredService<ILogQueryAuthorizer>();
		LogQueryAccess access = await authorizer.GetAccessAsync(context.User, cancellationToken).ConfigureAwait(false);
		IAuthorizationService authorization = context.RequestServices.GetRequiredService<IAuthorizationService>();
		bool sensitive = (await authorization.AuthorizeAsync(context.User, LogMgmtApiPolicyNames.READ_SENSITIVE).ConfigureAwait(false)).Succeeded;
		LogExportQuery query = new()
		{
			ReceivedFrom = request.ReceivedFrom!.Value,
			ReceivedTo = request.ReceivedTo!.Value,
			ApplicationIds = request.ApplicationIds is null ? access.ApplicationIds : [.. request.ApplicationIds.Where(access.Allows).Distinct()],
			MinimumLevel = request.MinimumLevel,
			AfterReceivedAt = after,
			AfterId = afterId,
			ExcludeException = !sensitive,
			Limit = OtlpLogExporter.MAXIMUM_ENTRIES,
		};

		LogExportGate gate = context.RequestServices.GetRequiredService<LogExportGate>();
		if (!gate.TryEnter(actor))
		{
			return TypedResults.Problem("An export of this caller is running.", statusCode: StatusCodes.Status409Conflict);
		}

		try
		{
			ILogger logger = context.RequestServices.GetRequiredService<ILoggerFactory>().CreateLogger(typeof(LogExportEndpoints).FullName!);
			ILogQueryAuditStore audits = context.RequestServices.GetRequiredService<ILogQueryAuditStore>();
			if (!await AuditAsync(audits, logger, actor, Filter("started", request, query), 0, cancellationToken).ConfigureAwait(false))
			{
				return TypedResults.Problem("The export could not be recorded, so nothing is sent.", statusCode: StatusCodes.Status500InternalServerError);
			}

			Run run = new(request, query, actor, sensitive);
			try
			{
				await SendAsync(run, store, exporter, redactor, options.Exports, time, logger, cancellationToken).ConfigureAwait(false);
			}
			finally
			{
				// Also after a caller that gave up: entries have left.
				if (!await AuditAsync(audits, logger, actor, Filter("finished", request, query, run.TooLarge), run.Sent, CancellationToken.None).ConfigureAwait(false))
				{
					run.Failure ??= "The count of the export could not be recorded in the query audit.";
				}
			}

			return TypedResults.Ok(run.Response());
		}
		finally
		{
			gate.Leave(actor);
		}
	}

	// Batch after batch, until none is left, one fails or a bound of the call is reached.
	[SuppressMessage("Design", "CA1031:Do not catch general exception types", Justification = "The answer must say where to go on, whatever fails.")]
	private static async Task SendAsync(
		Run run,
		ILogExportStore store,
		ILogExporter exporter,
		ILogRedactor redactor,
		LogExportOptions options,
		TimeProvider time,
		ILogger logger,
		CancellationToken cancellationToken)
	{
		long started = time.GetTimestamp();
		LogExportQuery query = run.Query;
		try
		{
			for (int batch = 0; batch < options.MaximumBatches && time.GetElapsedTime(started) < options.TimeLimit; batch++)
			{
				LogExportPage page = await store.ReadAsync(query, cancellationToken).ConfigureAwait(false);
				IReadOnlyList<LogExportEntry> read = page.Entries;
				if (read.Count == 0)
				{
					run.More = false;
					return;
				}

				LogExportEntry[] entries = [.. read.Select(entry => entry with { Record = redactor.Redact(entry.Record, run.Sensitive) })];
				LogExportSendResult result = await exporter.SendAsync(run.Request.Destination, entries, cancellationToken).ConfigureAwait(false);
				if (result.Sent > 0)
				{
					LogExportRecord sent = new()
					{
						Destination = run.Request.Destination,
						ReceivedFrom = entries[result.FirstSent].ReceivedAt,
						ReceivedTo = entries[result.Consumed - 1].ReceivedAt,
						EntryCount = result.Sent,
						RejectedCount = (int)result.Rejected,
						Actor = run.Actor,
					};
					// The entries have left, so the record is made even for a caller that gave up.
					await store.RecordAsync(sent, CancellationToken.None).ConfigureAwait(false);
					run.Sent += result.Sent;
					if (result.Rejected > 0)
					{
						run.Rejections.Add(new LogExportRejection
						{
							ReceivedFrom = sent.ReceivedFrom,
							ReceivedTo = sent.ReceivedTo,
							Count = result.Rejected,
							Message = result.Message,
						});
					}
				}

				run.TooLarge.AddRange(result.TooLarge);
				LogExportEntry last = entries[result.Consumed - 1];
				run.Cursor = LogExportCursor.Encode(run.Request, last.ReceivedAt, last.Record.Id);
				if (result.Consumed == read.Count && !page.HasMore)
				{
					run.More = false;
					return;
				}

				query = query with { AfterReceivedAt = last.ReceivedAt, AfterId = last.Record.Id };
			}
		}
		catch (LogExportException exception)
		{
			run.Failure = exception.Message;
		}
		catch (Exception exception) when (!cancellationToken.IsCancellationRequested)
		{
			LogRunFailed(logger, exception);
			run.Failure = "The entries could not be read or the batch could not be recorded.";
		}
	}

	private static string? Refuse(LogExportRequest request, ILogExporter exporter, LogMgmtApiOptions options, DateTimeOffset now)
	{
		if (string.IsNullOrEmpty(request.Destination) || !exporter.HasDestination(request.Destination))
		{
			return "The destination is not configured.";
		}

		if (request.ReceivedFrom is not { } from || request.ReceivedTo is not { } to || to <= from)
		{
			return "An export needs a start and a later end of the arrival window.";
		}

		if (to - from > options.MaximumRange)
		{
			return "The arrival window is too long.";
		}

		if (to > now - options.Exports.GracePeriod)
		{
			return "The arrival window must end at least the grace period before now, so that its writes are complete.";
		}

		if (request.ApplicationIds?.Count > MAXIMUM_APPLICATIONS)
		{
			return "A filter is too long.";
		}

		return request.MinimumLevel is not null && !s_levels.Contains(request.MinimumLevel, StringComparer.Ordinal)
			? "The level is not known."
			: null;
	}

	private static string Filter(string phase, LogExportRequest request, LogExportQuery query, List<Guid>? tooLarge = null)
		=> JsonSerializer.Serialize(
			new LogExportAuditFilter
			{
				Export = phase,
				Destination = request.Destination,
				ReceivedFrom = query.ReceivedFrom,
				ReceivedTo = query.ReceivedTo,
				ApplicationIds = request.ApplicationIds ?? query.ApplicationIds,
				MinimumLevel = query.MinimumLevel,
				Cursor = request.Cursor,
				TooLarge = tooLarge is { Count: > 0 } ? tooLarge : null,
			},
			LogAuditJsonContext.Default.LogExportAuditFilter);

	[SuppressMessage("Design", "CA1031:Do not catch general exception types", Justification = "Whatever stops the audit is reported.")]
	private static async Task<bool> AuditAsync(ILogQueryAuditStore audits, ILogger logger, string actor, string filter, int rowCount, CancellationToken cancellationToken)
	{
		try
		{
			await audits.RecordAsync(new LogQueryAudit { Actor = actor, Filter = filter, RowCount = rowCount }, cancellationToken).ConfigureAwait(false);

			return true;
		}
		catch (Exception exception) when (!cancellationToken.IsCancellationRequested)
		{
			LogAuditFailed(logger, exception);

			return false;
		}
	}

	private static ProblemHttpResult BadRequest(string detail) => TypedResults.Problem(detail, statusCode: StatusCodes.Status400BadRequest);

	[LocalizedLoggerMessage(LogLevel.Error, "An export could not be recorded in the query audit.")]
	private static partial void LogAuditFailed(ILogger logger, Exception exception);

	[LocalizedLoggerMessage(LogLevel.Error, "An export stopped early.")]
	private static partial void LogRunFailed(ILogger logger, Exception exception);

	// What one call has done so far.
	private sealed class Run(LogExportRequest request, LogExportQuery query, string actor, bool sensitive)
	{
		public LogExportRequest Request => request;

		public LogExportQuery Query => query;

		public string Actor => actor;

		public bool Sensitive => sensitive;

		public int Sent { get; set; }

		public bool More { get; set; } = true;

		public string? Cursor { get; set; } = request.Cursor;

		public string? Failure { get; set; }

		public List<LogExportRejection> Rejections { get; } = [];

		public List<Guid> TooLarge { get; } = [];

		public LogExportResponse Response() => new()
		{
			Sent = Sent,
			Rejections = Rejections,
			TooLarge = TooLarge,
			More = More,
			Cursor = More ? Cursor : null,
			Failure = Failure,
		};
	}
}
