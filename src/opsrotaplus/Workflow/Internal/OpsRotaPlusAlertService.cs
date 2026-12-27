// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Globalization;
using System.Text;

using GoldBull.OpsRotaPlus.Workflow.Escalation;
using GoldBull.Workflow;

using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace GoldBull.OpsRotaPlus.Workflow.Internal;

/// <summary>
/// Opens and changes alerts through the store, and keeps a run of the escalation workflow going for those that need one.
/// </summary>
/// <remarks>
/// The stored alert is always written first. A run reads it, so an event only shortens a wait, and a start that did not
/// happen is made up for by the next report of the alert.
/// </remarks>
internal sealed partial class OpsRotaPlusAlertService(
	IOpsRotaPlusAlertStore store,
	IWorkflowClient client,
	IOptions<OpsRotaPlusStepsOptions> options,
	ILogger<OpsRotaPlusAlertService> logger) : IOpsRotaPlusAlertService
{
	// Every new run has this plan number; the run raises it when it plans the levels again.
	private const int FIRST_PLAN = 1;

	/// <inheritdoc/>
	public async Task<AlertOpenResult> OpenAsync(AlertOpenRequest request, CancellationToken cancellationToken = default)
	{
		ArgumentNullException.ThrowIfNull(request);
		int limit = options.Value.MaxAlertDataBytes;

		if (request.Data is { } data && Encoding.UTF8.GetByteCount(data.ToJsonString()) > limit)
		{
			throw new ArgumentException(string.Create(CultureInfo.InvariantCulture, $"The alert data is larger than {limit} bytes."), nameof(request));
		}

		AlertOpenResult result = await store.CreateOrGetAsync(request, options.Value.DefaultSeverity, cancellationToken).ConfigureAwait(false);
		Alert alert = result.Alert;
		await RecordAsync(alert.Id, alert.RunNumber, result.Created ? AlertEventKind.Opened : AlertEventKind.Repeated, null, null, cancellationToken)
			.ConfigureAwait(false);

		if (result.SeverityRaised)
		{
			await RecordAsync(alert.Id, alert.RunNumber, AlertEventKind.SeverityRaised, null, null, cancellationToken).ConfigureAwait(false);
		}

		if (result.Created)
		{
			await StartRunAsync(alert, alert.RunNumber, cancellationToken).ConfigureAwait(false);
		}
		else
		{
			await ResumeAsync(alert, cancellationToken).ConfigureAwait(false);
		}

		return result;
	}

	/// <inheritdoc/>
	public async Task<AlertStatus?> AcknowledgeAsync(Guid alertId, AlertActor actor, CancellationToken cancellationToken = default)
	{
		ArgumentNullException.ThrowIfNull(actor);

		AlertStatus? before = await store.AcknowledgeAsync(alertId, actor, cancellationToken).ConfigureAwait(false);

		if (before is AlertStatus.Open or AlertStatus.Unacknowledged)
		{
			await TellRunAsync(alertId, actor, AlertEventKind.Acknowledged, AlertActionKindV1.Acknowledged, cancellationToken).ConfigureAwait(false);
		}

		return before;
	}

	/// <inheritdoc/>
	public async Task<AlertStatus?> ResolveAsync(Guid alertId, AlertActor actor, CancellationToken cancellationToken = default)
	{
		ArgumentNullException.ThrowIfNull(actor);

		AlertStatus? before = await store.ResolveAsync(alertId, actor, cancellationToken).ConfigureAwait(false);

		if (before is not null and not AlertStatus.Resolved)
		{
			await TellRunAsync(alertId, actor, AlertEventKind.Resolved, AlertActionKindV1.Resolved, cancellationToken).ConfigureAwait(false);
		}

		return before;
	}

	/// <inheritdoc/>
	public async Task<bool> ReassignAsync(Guid alertId, Guid assignmentGroupId, AlertActor actor, CancellationToken cancellationToken = default)
	{
		ArgumentNullException.ThrowIfNull(actor);

		// The store compares the run number, so a run that started meanwhile only makes this read again.
		while (true)
		{
			Alert? alert = await store.GetAsync(alertId, cancellationToken).ConfigureAwait(false);

			if (alert is null || alert.Status == AlertStatus.Resolved)
			{
				return false;
			}

			int? runNumber = await store.ReassignAsync(alertId, assignmentGroupId, alert.RunNumber, cancellationToken).ConfigureAwait(false);

			if (runNumber is int next)
			{
				await RecordAsync(alertId, next, AlertEventKind.Reassigned, actor, $"Group {assignmentGroupId}", cancellationToken).ConfigureAwait(false);
				await StartRunAsync(alert with { AssignmentGroupId = assignmentGroupId }, next, cancellationToken).ConfigureAwait(false);
				await StopRunAsync(alertId, alert.RunNumber, cancellationToken).ConfigureAwait(false);
				return true;
			}

			cancellationToken.ThrowIfCancellationRequested();
		}
	}

	/// <inheritdoc/>
	public async Task<bool> LinkTicketAsync(Guid alertId, string ticketReference, AlertActor actor, CancellationToken cancellationToken = default)
	{
		ArgumentException.ThrowIfNullOrWhiteSpace(ticketReference);
		ArgumentNullException.ThrowIfNull(actor);

		if (!await store.SetTicketReferenceAsync(alertId, ticketReference, cancellationToken).ConfigureAwait(false))
		{
			return false;
		}

		if (await store.GetAsync(alertId, cancellationToken).ConfigureAwait(false) is { } alert)
		{
			await RecordAsync(alertId, alert.RunNumber, AlertEventKind.TicketLinked, actor, null, cancellationToken).ConfigureAwait(false);
		}

		return true;
	}

	/// <inheritdoc/>
	public async Task<bool> RefreshDeadlineAsync(Guid alertId, CancellationToken cancellationToken = default)
	{
		// Deadlines are not watched yet, so there is nothing to tell a run.
		Alert? alert = await store.GetAsync(alertId, cancellationToken).ConfigureAwait(false);
		return alert is not null && alert.Status != AlertStatus.Resolved;
	}

	// A report of an alert that is already known: start the run it lacks.
	private async Task ResumeAsync(Alert alert, CancellationToken cancellationToken)
	{
		if (alert.Status == AlertStatus.Open)
		{
			WorkflowSnapshot? run = await client
				.GetStateAsync(EscalationNames.InstanceId(alert.Id, alert.RunNumber), executionId: null, cancellationToken)
				.ConfigureAwait(false);

			if (run is null)
			{
				await StartRunAsync(alert, alert.RunNumber, cancellationToken).ConfigureAwait(false);
				return;
			}

			if (run.Status is not (WorkflowStatus.Completed or WorkflowStatus.Failed or WorkflowStatus.Canceled or WorkflowStatus.Terminated))
			{
				return;
			}
		}
		else if (alert.Status != AlertStatus.Unacknowledged)
		{
			return;
		}

		if (await store.StartNewRunAsync(alert.Id, alert.RunNumber, cancellationToken).ConfigureAwait(false) is int next)
		{
			await StartRunAsync(alert, next, cancellationToken).ConfigureAwait(false);
		}
	}

	private async Task StartRunAsync(Alert alert, int runNumber, CancellationToken cancellationToken)
	{
		OpsRotaPlusStepsOptions current = options.Value;
		EscalationInputV1 input = new(
			alert.Id,
			runNumber,
			FIRST_PLAN,
			alert.AssignmentGroupId,
			current.MaxRepeats,
			EscalationModeV1.Escalate,
			current.MaxReassignments,
			current.DeliveryCheckAfter);

		try
		{
			await client
				.StartWorkflowAsync(EscalationNames.InstanceId(alert.Id, runNumber), EscalationNames.WORKFLOW, EscalationNames.VERSION, input, cancellationToken)
				.ConfigureAwait(false);
		}
		catch (WorkflowInstanceAlreadyExistsException)
		{
			// Another caller started this run.
		}
	}

	private async Task TellRunAsync(Guid alertId, AlertActor actor, AlertEventKind kind, AlertActionKindV1 action, CancellationToken cancellationToken)
	{
		if (await store.GetAsync(alertId, cancellationToken).ConfigureAwait(false) is not { } alert)
		{
			return;
		}

		await RecordAsync(alertId, alert.RunNumber, kind, actor, null, cancellationToken).ConfigureAwait(false);
		await BestEffortAsync(
			() => client.RaiseEventAsync(EscalationNames.InstanceId(alertId, alert.RunNumber), EscalationNames.ALERT_ACTION_EVENT, new AlertActionV1(action), cancellationToken),
			alertId,
			alert.RunNumber).ConfigureAwait(false);
	}

	private Task StopRunAsync(Guid alertId, int runNumber, CancellationToken cancellationToken)
		=> BestEffortAsync(
			() => client.TerminateAsync(EscalationNames.InstanceId(alertId, runNumber), "The alert was reassigned.", cancellationToken),
			alertId,
			runNumber);

	private Task RecordAsync(Guid alertId, int runNumber, AlertEventKind kind, AlertActor? actor, string? detail, CancellationToken cancellationToken)
		=> BestEffortAsync(
			() => store.AppendEventAsync(
				new AlertEvent { AlertId = alertId, RunNumber = runNumber, Kind = kind, ActorUserId = actor?.UserId, Detail = detail },
				cancellationToken),
			alertId,
			runNumber);

	// For what must not undo or hide a change that is already stored: a history entry, or telling a run that reads the
	// alert anyway.
	private async Task BestEffortAsync(Func<Task> call, Guid alertId, int runNumber)
	{
		try
		{
			await call().ConfigureAwait(false);
		}
#pragma warning disable CA1031 // The alert is stored; whatever failed here is only logged.
		catch (Exception failure) when (failure is not OperationCanceledException)
#pragma warning restore CA1031
		{
			LogNotPassedOn(failure, alertId, runNumber);
		}
	}

	[LoggerMessage(Level = LogLevel.Warning, Message = "Alert {AlertId} is stored, but its history or run {RunNumber} could not be told.")]
	private partial void LogNotPassedOn(Exception failure, Guid alertId, int runNumber);
}
