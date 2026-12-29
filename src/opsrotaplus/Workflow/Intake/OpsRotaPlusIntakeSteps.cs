// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Text.Json.Nodes;

using GoldBull.OpsRotaPlus.Alerts;

using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace GoldBull.OpsRotaPlus.Workflow.Intake;

/// <summary>
/// Implements <see cref="IOpsRotaPlusIntakeSteps"/> over the alert service and the intake store.
/// </summary>
/// <remarks>
/// The engine records the text of a step failure in history and logs it, and a store may quote what it was given. So a
/// failure that is not the delivery's own is replaced by one that names only its type.
/// </remarks>
[SuppressMessage("Performance", "CA1812:Avoid uninstantiated internal classes", Justification = "Created by dependency injection.")]
internal sealed partial class OpsRotaPlusIntakeSteps(
	IOpsRotaPlusAlertService alerts,
	IOpsRotaPlusAlertIntakeStore store,
	IOpsRotaPlusDataOperations data,
	IOptions<OpsRotaPlusIntakeOptions> intake,
	IOptions<OpsRotaPlusStepsOptions> options,
	ILogger<OpsRotaPlusIntakeSteps> logger) : IOpsRotaPlusIntakeSteps
{
	// How often a firing starts over when its alert is resolved while it is applied.
	private const int OPEN_ATTEMPTS = 3;

	// A compare and set only fails when another delivery changed the alert in between.
	private const int UPDATE_ATTEMPTS = 20;

	private enum Change
	{
		Opened,
		Updated,
		Resolved,
		Ignored,
		Unroutable,
	}

	/// <inheritdoc/>
	public Task<ParseAlertResultV1> ParseAlertAsync(ParseAlertRequestV1 request, CancellationToken cancellationToken = default)
	{
		ArgumentNullException.ThrowIfNull(request);
		cancellationToken.ThrowIfCancellationRequested();

		if (!intake.Value.Sources.TryGetValue(request.Hook, out AlertSourceOptions? source))
		{
			throw new IntakeUnconfiguredException($"The hook {request.Hook} has no source settings.");
		}

		try
		{
			return Task.FromResult(Parse(request, source));
		}
		catch (AlertParseException failure)
		{
			// A new one, so that no cause that quotes the body is recorded with it.
			throw new AlertParseException(failure.Message);
		}
#pragma warning disable CA1031 // Every failure is replaced, whatever its type.
		catch (Exception failure)
#pragma warning restore CA1031
		{
			throw new IntakeFailedException($"Reading a delivery of hook {request.Hook} failed ({failure.GetType().Name}).");
		}
	}

	/// <inheritdoc/>
	/// <remarks>
	/// Every alert of the delivery is tried before the step fails for one that did not work or that has no assignment
	/// group. Only a new alert needs one: a firing of an open alert updates it, whatever group the delivery now matches. A
	/// new alert whose group does not exist counts as one without a group, so that it is not retried.
	/// </remarks>
	public async Task<ApplyAlertResultV1> ApplyAlertAsync(ApplyAlertRequestV1 request, CancellationToken cancellationToken = default)
	{
		ArgumentNullException.ThrowIfNull(request);

		AlertActor actor = new() { Name = $"source:{request.Hook}" };
		int[] changes = new int[Enum.GetValues<Change>().Length];
		List<string> failures = [];

		foreach (IntakeAlertRouteV1 route in request.Routes)
		{
			try
			{
				Change change = route.Firing
					? await FireAsync(route, cancellationToken).ConfigureAwait(false)
					: await ResolveAsync(request.Hook, route, actor, cancellationToken).ConfigureAwait(false);
				changes[(int)change]++;
			}
			catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
			{
				throw new OperationCanceledException(cancellationToken);
			}
#pragma warning disable CA1031 // The other alerts of the delivery are still applied, and the failure is replaced.
			catch (Exception failure)
#pragma warning restore CA1031
			{
				failures.Add(failure.GetType().Name);
			}
		}

		if (failures.Count > 0)
		{
			throw new IntakeFailedException(
				$"Applying a delivery of hook {request.Hook} failed for {failures.Count} of {request.Routes.Count} alerts ({failures[0]}).");
		}

		if (changes[(int)Change.Unroutable] is > 0 and int unroutable)
		{
			throw new IntakeUnroutableException($"{unroutable} firing alerts of hook {request.Hook} have no assignment group.");
		}

		return new ApplyAlertResultV1(changes[(int)Change.Opened], changes[(int)Change.Updated], changes[(int)Change.Resolved], changes[(int)Change.Ignored]);
	}

	/// <inheritdoc/>
	public async Task ReportIntakeFailureAsync(ReportIntakeFailureRequestV1 request, CancellationToken cancellationToken = default)
	{
		ArgumentNullException.ThrowIfNull(request);

		if (intake.Value.FailureAssignmentGroupId is not Guid group)
		{
			LogNobodyToTell(request.Hook, request.Reason);
			return;
		}

		LogNotApplied(request.Hook, request.Reason);
		string reason = request.Reason switch
		{
			IntakeFailureReasonV1.Unreadable => "unreadable",
			IntakeFailureReasonV1.Unconfigured => "unconfigured",
			IntakeFailureReasonV1.Unroutable => "unroutable",
			_ => "failed",
		};

		try
		{
			await alerts.OpenAsync(
				new AlertOpenRequest
				{
					AssignmentGroupId = group,
					DedupKey = string.Create(CultureInfo.InvariantCulture, $"intake:{request.Hook}:{reason}:{request.Day:yyyy-MM-dd}"),
					Severity = AlertSeverity.High,
					Data = new JsonObject { ["hook"] = request.Hook, ["reason"] = reason },
				},
				cancellationToken).ConfigureAwait(false);
		}
		catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
		{
			throw new OperationCanceledException(cancellationToken);
		}
#pragma warning disable CA1031 // Every failure is replaced, whatever its type.
		catch (Exception failure)
#pragma warning restore CA1031
		{
			throw new IntakeFailedException($"Reporting a delivery of hook {request.Hook} failed ({failure.GetType().Name}).");
		}
	}

	private ParseAlertResultV1 Parse(ParseAlertRequestV1 request, AlertSourceOptions source)
	{
		AlertSignalV1 signal = AlertParser.Parse(request.Body, request.Hook, source);

		// Applying nothing must not pass for applying a delivery.
		if (signal.Members.Count == 0 && signal.TruncatedCount == 0)
		{
			throw new AlertParseException("The delivery holds no alert.");
		}

		AlertRouteResultV1 routed = AlertRouter.Route(signal, source);

		foreach (int rule in routed.InvalidRules)
		{
			LogInvalidRule(request.Hook, rule);
		}

		int limit = options.Value.MaxAlertDataBytes;
		List<IntakeAlertRouteV1> routes =
		[
			.. routed.Routes.Select(route => new IntakeAlertRouteV1(
				route.DedupKey,
				route.AssignmentGroupId,
				route.Signal.Status == AlertSignalStatusV1.Firing,
				route.Signal.Severity,
				route.Signal.TicketReference,
				route.Signal.TruncatedCount > 0,
				AlertDataV1.FromSignal(route.Signal).ToJson(limit),
				[.. route.Signal.Members.Select(member => new IntakeMemberV1(
					member.Fingerprint, member.StartsAt, member.EndsAt, member.Status == AlertSignalStatusV1.Firing))])),
		];

		return new ParseAlertResultV1(routes, routed.InvalidRules);
	}

	private async Task<Change> FireAsync(IntakeAlertRouteV1 route, CancellationToken cancellationToken)
	{
		for (int attempt = 0; attempt < OPEN_ATTEMPTS; attempt++)
		{
			Alert? open = await store.FindOpenAsync(route.DedupKey, cancellationToken).ConfigureAwait(false);
			Guid? group = route.AssignmentGroupId ?? open?.AssignmentGroupId;

			if (open is null)
			{
				if (await store.FindLastResolvedAsync(route.DedupKey, cancellationToken).ConfigureAwait(false) is { } last
					&& IntakeAlertData.WasResolved(last.Data, route))
				{
					return Change.Ignored;
				}

				// The store refuses an alert of a group that does not exist, and every retry would only delay the failure page.
				if (group is null || await data.GetAssignmentGroupByIdAsync(group.Value, cancellationToken).ConfigureAwait(false) is null)
				{
					return Change.Unroutable;
				}
			}

			AlertOpenResult result = await alerts.OpenAsync(
				new AlertOpenRequest
				{
					AssignmentGroupId = group!.Value,
					DedupKey = route.DedupKey,
					Data = IntakeAlertData.Compose(current: null, route, options.Value.MaxAlertDataBytes),
					Severity = route.Severity,
					TicketReference = route.TicketReference,
				},
				cancellationToken).ConfigureAwait(false);

			if (result.Created)
			{
				return Change.Opened;
			}

			// Null when the alert was resolved since it was found: the firing then needs an alert of its own.
			if (await UpdateAsync(result.Alert, route, cancellationToken).ConfigureAwait(false) is not null)
			{
				return Change.Updated;
			}
		}

		throw new InvalidOperationException("The alert kept being resolved.");
	}

	private async Task<Change> ResolveAsync(string hook, IntakeAlertRouteV1 route, AlertActor actor, CancellationToken cancellationToken)
	{
		// Never create or get: a resolve of something unknown must not page anybody.
		if (await store.FindOpenAsync(route.DedupKey, cancellationToken).ConfigureAwait(false) is not { } open
			|| await UpdateAsync(open, route, cancellationToken).ConfigureAwait(false) is not { } updated)
		{
			// An earlier run of this step may have resolved the alert and failed before it opened it again.
			return await ReopenIfFiredSinceAsync(hook, route, actor, cancellationToken).ConfigureAwait(false) ? Change.Opened : Change.Ignored;
		}

		// The sender works out the status after cutting a delivery, so an alert that was cut may still fire.
		if (route.Truncated)
		{
			LogCutResolve(hook, open.Id);
			return Change.Updated;
		}

		if (IntakeAlertData.IsOlderThanTheAlert(updated, route))
		{
			LogOldResolve(hook, open.Id);

			// An earlier run of this step may have opened the alert again and failed to start its escalation, which opening it
			// once more makes up for. An alert whose escalation ran out is not escalated again for this.
			if (open.Status == AlertStatus.Open)
			{
				await alerts.OpenAsync(Again(open, updated), cancellationToken).ConfigureAwait(false);
			}

			return Change.Updated;
		}

		AlertStatus? before = await alerts.ResolveAsync(open.Id, actor, cancellationToken).ConfigureAwait(false);

		if (before is null or AlertStatus.Resolved)
		{
			return Change.Ignored;
		}

		// A firing may have been added between the look above and the resolve.
		_ = await ReopenIfFiredSinceAsync(hook, route, actor, cancellationToken).ConfigureAwait(false);

		return Change.Resolved;
	}

	// A resolved alert takes no more data, so what it holds decides: a firing that the delivery does not cover would be lost
	// with it. Only what this source resolved is opened again; a person's resolve stands.
	private async Task<bool> ReopenIfFiredSinceAsync(string hook, IntakeAlertRouteV1 route, AlertActor actor, CancellationToken cancellationToken)
	{
		if (await store.FindLastResolvedAsync(route.DedupKey, cancellationToken).ConfigureAwait(false) is not { ResolvedBy: { UserId: null } by } resolved
			|| by.Name != actor.Name
			|| !IntakeAlertData.HoldsNewerFiring(resolved.Data, route))
		{
			return false;
		}

		LogFiredMeanwhile(hook, resolved.Id);
		await alerts.OpenAsync(Again(resolved, resolved.Data), cancellationToken).ConfigureAwait(false);
		return true;
	}

	private static AlertOpenRequest Again(Alert alert, JsonNode data)
		=> new()
		{
			AssignmentGroupId = alert.AssignmentGroupId,
			DedupKey = alert.DedupKey,
			Data = data.DeepClone(),
			Severity = alert.Severity,
			TicketReference = alert.TicketReference,
		};

	// Answers the data the open alert now holds, or null when it was resolved meanwhile.
	private async Task<JsonNode?> UpdateAsync(Alert alert, IntakeAlertRouteV1 route, CancellationToken cancellationToken)
	{
		Alert? current = alert;

		for (int attempt = 0; attempt < UPDATE_ATTEMPTS && current is not null; attempt++)
		{
			JsonObject merged = IntakeAlertData.Compose(current.Data, route, options.Value.MaxAlertDataBytes);

			if (JsonNode.DeepEquals(merged, current.Data)
				|| await store.UpdateDataAsync(current.Id, current.Data, merged, cancellationToken).ConfigureAwait(false))
			{
				return merged;
			}

			current = await store.FindOpenAsync(route.DedupKey, cancellationToken).ConfigureAwait(false);
		}

		return current is null ? null : throw new InvalidOperationException("The alert data kept changing.");
	}

	[LoggerMessage(Level = LogLevel.Warning, Message = "Routing rule {Rule} of hook {Hook} cannot be evaluated and matches nothing.")]
	private partial void LogInvalidRule(string hook, int rule);

	[LoggerMessage(Level = LogLevel.Warning, Message = "A delivery of hook {Hook} resolves alert {AlertId} but says that alerts were cut, so the alert stays open.")]
	private partial void LogCutResolve(string hook, Guid alertId);

	[LoggerMessage(Level = LogLevel.Information, Message = "A delivery of hook {Hook} resolves alert {AlertId} as it was before an alert of it started again, so it stays open.")]
	private partial void LogOldResolve(string hook, Guid alertId);

	[LoggerMessage(Level = LogLevel.Warning, Message = "Alert {AlertId} of hook {Hook} fired again while it was resolved, so a new alert is opened for it.")]
	private partial void LogFiredMeanwhile(string hook, Guid alertId);

	[LoggerMessage(Level = LogLevel.Warning, Message = "A delivery of hook {Hook} was not applied ({Reason}).")]
	private partial void LogNotApplied(string hook, IntakeFailureReasonV1 reason);

	[LoggerMessage(Level = LogLevel.Error, Message = "A delivery of hook {Hook} was not applied ({Reason}), and no assignment group is configured to tell.")]
	private partial void LogNobodyToTell(string hook, IntakeFailureReasonV1 reason);
}
