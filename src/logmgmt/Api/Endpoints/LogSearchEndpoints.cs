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
/// The routes that search and read log entries. Each restricts the request to what the caller may read, redacts what it
/// found and records the read before an entry leaves.
/// </summary>
internal static partial class LogSearchEndpoints
{
	// Bounds of one request, so that a filter cannot cost more than the search itself. The id bounds are those of the table.
	private const int MAXIMUM_TEXT_LENGTH = 1000;
	private const int MAXIMUM_TRACE_ID_LENGTH = 127;
	private const int MAXIMUM_SPAN_ID_LENGTH = 63;
	private const int MAXIMUM_APPLICATIONS = 1000;

	/// <summary>Maps the routes.</summary>
	/// <param name="group">The group of the log API.</param>
	public static void Map(RouteGroupBuilder group)
	{
		_ = group.MapPost("logs/search", SearchAsync);
		_ = group.MapGet("logs/{id:guid}", ReadAsync);
	}

	private static async Task<IResult> SearchAsync(
		LogSearchRequest request,
		HttpContext context,
		ILogQueryRepository repository,
		ILogRedactor redactor,
		CancellationToken cancellationToken)
	{
		if (await CallerAsync(context, cancellationToken).ConfigureAwait(false) is not { } caller)
		{
			return Unnamed();
		}

		if (Refuse(request, redactor, caller.CanReadSensitive) is { } refusal)
		{
			return BadRequest(refusal);
		}

		LogQuery query = new()
		{
			From = request.From,
			To = request.To,
			ApplicationIds = Restrict(request.ApplicationIds, caller.Access),
			MinimumLevel = request.MinimumLevel,
			TraceId = request.TraceId,
			SpanId = request.SpanId,
			Text = request.Text,
			SearchExceptionText = caller.CanReadSensitive,
			ExcludeException = !caller.CanReadSensitive,
			Properties = request.Properties ?? new Dictionary<string, string>(),
			HasException = request.HasException,
			PageSize = request.PageSize ?? LogQuery.DEFAULT_PAGE_SIZE,
			Cursor = request.Cursor,
		};
		try
		{
			query.Validate(context.RequestServices.GetRequiredService<LogMgmtApiOptions>().MaximumRange);
		}
		catch (ArgumentException exception)
		{
			return BadRequest(exception.Message);
		}

		bool matchRedacted = !caller.CanReadSensitive && redactor.MasksMessages && !string.IsNullOrWhiteSpace(query.Text);
		LogPage page = matchRedacted
			? await RedactedTextSearch.SearchAsync(repository, redactor, query, cancellationToken).ConfigureAwait(false)
			: await repository.SearchAsync(query, cancellationToken).ConfigureAwait(false);
		LogEntryResponse[] entries =
		[
			.. page.Records.Select(record => Response(matchRedacted ? record : redactor.Redact(record, caller.CanReadSensitive))),
		];
		// The audit keeps what was asked, but not the value of a masked key, nor a cursor, which holds a hash of it.
		bool masked = request.Properties?.Keys.Any(redactor.IsSensitiveProperty) == true;
		LogSearchAuditFilter filter = new()
		{
			From = query.From!.Value,
			To = query.To!.Value,
			ApplicationIds = request.ApplicationIds ?? query.ApplicationIds,
			MinimumLevel = query.MinimumLevel,
			TraceId = query.TraceId,
			SpanId = query.SpanId,
			Text = query.Text,
			SearchExceptionText = query.SearchExceptionText,
			Properties = request.Properties?.ToDictionary(
				static property => property.Key,
				property => redactor.IsSensitiveProperty(property.Key) ? LogRedactor.MASK : property.Value),
			HasException = query.HasException,
			PageSize = query.PageSize,
			Cursor = masked && query.Cursor is not null ? LogRedactor.MASK : query.Cursor,
		};

		return await RecordAsync(context, caller.Actor, JsonSerializer.Serialize(filter, LogAuditJsonContext.Default.LogSearchAuditFilter), entries.Length, cancellationToken)
			.ConfigureAwait(false) ?? TypedResults.Ok(new LogPageResponse { Entries = entries, NextCursor = page.NextCursor });
	}

	private static async Task<IResult> ReadAsync(
		Guid id,
		DateTimeOffset timestamp,
		HttpContext context,
		ILogQueryRepository repository,
		ILogRedactor redactor,
		CancellationToken cancellationToken)
	{
		if (await CallerAsync(context, cancellationToken).ConfigureAwait(false) is not { } caller)
		{
			return Unnamed();
		}

		LogRecord? record = await repository.GetAsync(id, timestamp, excludeException: !caller.CanReadSensitive, cancellationToken).ConfigureAwait(false);

		// An entry of another application answers as one that does not exist.
		if (record is not null && !caller.Access.Allows(record.ApplicationId))
		{
			record = null;
		}

		string filter = JsonSerializer.Serialize(new LogReadAuditFilter(id, timestamp), LogAuditJsonContext.Default.LogReadAuditFilter);

		return await RecordAsync(context, caller.Actor, filter, record is null ? 0 : 1, cancellationToken).ConfigureAwait(false)
			?? (record is null ? TypedResults.NotFound() : TypedResults.Ok(Response(redactor.Redact(record, caller.CanReadSensitive))));
	}

	// Who asks, what they may read, and whether that includes sensitive data. Null for a caller the audit cannot name.
	private static async Task<Caller?> CallerAsync(HttpContext context, CancellationToken cancellationToken)
	{
		LogMgmtApiOptions options = context.RequestServices.GetRequiredService<LogMgmtApiOptions>();
		string? actor = LogActor.Name(context.User) ?? (options.DisableAuthorization ? "anonymous" : null);
		if (actor is null)
		{
			return null;
		}

		ILogQueryAuthorizer authorizer = context.RequestServices.GetRequiredService<ILogQueryAuthorizer>();
		LogQueryAccess access = await authorizer.GetAccessAsync(context.User, cancellationToken).ConfigureAwait(false);
		IAuthorizationService authorization = context.RequestServices.GetRequiredService<IAuthorizationService>();
		AuthorizationResult sensitive = await authorization.AuthorizeAsync(context.User, LogMgmtApiPolicyNames.READ_SENSITIVE).ConfigureAwait(false);

		return new Caller(actor, access, sensitive.Succeeded);
	}

	private static string? Refuse(LogSearchRequest request, ILogRedactor redactor, bool canReadSensitive)
	{
		if (request.Text?.Length > MAXIMUM_TEXT_LENGTH
			|| request.TraceId?.Length > MAXIMUM_TRACE_ID_LENGTH
			|| request.SpanId?.Length > MAXIMUM_SPAN_ID_LENGTH
			|| request.ApplicationIds?.Count > MAXIMUM_APPLICATIONS
			|| request.Properties?.Any(static property => property.Key.Length > MAXIMUM_TEXT_LENGTH || property.Value?.Length > MAXIMUM_TEXT_LENGTH) == true)
		{
			return "A filter is too long.";
		}

		// A filter on a hidden value would tell whether a guess is right.
		return !canReadSensitive && request.Properties?.Keys.Any(redactor.IsSensitiveProperty) == true
			? "A filter on a masked property needs the right to read sensitive data."
			: null;
	}

	// The applications asked for that the caller may read; null for all of them.
	private static IReadOnlyList<Guid>? Restrict(IReadOnlyList<Guid>? requested, LogQueryAccess access)
		=> requested is null ? access.ApplicationIds : [.. requested.Where(access.Allows).Distinct()];

	// Null when the read is recorded. Nothing is returned otherwise.
	[SuppressMessage("Design", "CA1031:Do not catch general exception types", Justification = "Whatever stops the audit, no entry may leave.")]
	private static async Task<IResult?> RecordAsync(HttpContext context, string actor, string filter, int rowCount, CancellationToken cancellationToken)
	{
		try
		{
			ILogQueryAuditStore audits = context.RequestServices.GetRequiredService<ILogQueryAuditStore>();
			await audits.RecordAsync(new LogQueryAudit { Actor = actor, Filter = filter, RowCount = rowCount }, cancellationToken).ConfigureAwait(false);

			return null;
		}
		catch (Exception exception) when (!cancellationToken.IsCancellationRequested)
		{
			LogAuditFailed(context.RequestServices.GetRequiredService<ILoggerFactory>().CreateLogger(typeof(LogSearchEndpoints).FullName!), exception);

			return TypedResults.Problem("The read could not be recorded, so nothing is returned.", statusCode: StatusCodes.Status500InternalServerError);
		}
	}

	private static LogEntryResponse Response(LogRecord record) => new()
	{
		Id = record.Id,
		ApplicationId = record.ApplicationId,
		Timestamp = record.Timestamp,
		Level = record.Level,
		TraceId = record.TraceId,
		SpanId = record.SpanId,
		Message = record.Message,
		Exception = record.Exception,
		Properties = record.Properties,
	};

	private static ProblemHttpResult BadRequest(string detail) => TypedResults.Problem(detail, statusCode: StatusCodes.Status400BadRequest);

	private static ProblemHttpResult Unnamed()
		=> TypedResults.Problem("The caller has no subject, name or client id to record.", statusCode: StatusCodes.Status403Forbidden);

	[LocalizedLoggerMessage(LogLevel.Error, "A read of log entries could not be recorded in the query audit, so nothing was returned.")]
	private static partial void LogAuditFailed(ILogger logger, Exception exception);

	private sealed record Caller(string Actor, LogQueryAccess Access, bool CanReadSensitive);
}
