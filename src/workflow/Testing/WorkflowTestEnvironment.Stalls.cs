// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Globalization;
using System.Text;

namespace GoldBull.Workflow.Testing;

/// <content>Saying why a wait cannot finish. Every message holds names, ids and states only, never payloads.</content>
public sealed partial class WorkflowTestEnvironment
{
	private const int MAX_DESCRIBED_INSTANCES = 10;

	private static readonly WorkflowStatus[] _unfinished = [.. Enum.GetValues<WorkflowStatus>().Where(static status => !status.IsTerminal())];

	// What a wait for one instance, or with no instance for the whole environment, is held up by.
	private async Task<WorkflowTestException> StalledAsync(string what, string? instanceId, CancellationToken cancellationToken)
	{
		StringBuilder message = new();
		message.Append(CultureInfo.InvariantCulture, $"{what} within {_realTimeout.TotalSeconds:0.###} seconds.");

		HashSet<string> described = [];
		if (instanceId is null)
		{
			WorkflowQueryResult unfinished = await _store.QueryAsync(
				new WorkflowQuery { RuntimeStatus = _unfinished, ExcludeEntities = true, IncludeHidden = true, PageSize = MAX_DESCRIBED_INSTANCES },
				cancellationToken).ConfigureAwait(false);
			foreach (WorkflowSnapshot state in unfinished.Instances)
			{
				await DescribeAsync(message, state, described, cancellationToken).ConfigureAwait(false);
			}

			return new WorkflowTestException(message.ToString());
		}

		WorkflowSnapshot? waited = await Client.GetStateAsync(instanceId, cancellationToken: cancellationToken).ConfigureAwait(false);
		if (waited is null)
		{
			message.Append(CultureInfo.InvariantCulture, $" No instance '{instanceId}' exists.");
		}
		else
		{
			await DescribeAsync(message, waited, described, cancellationToken).ConfigureAwait(false);
		}

		if (!_autoSkip && ReadActivity(includeSchedules: false).NextDueAt is { } dueAt)
		{
			message.Append(CultureInfo.InvariantCulture, $" Something is due at {dueAt:u} and AutoSkip is off: move the clock with {nameof(AdvanceAsync)}.");
		}

		return new WorkflowTestException(message.ToString());
	}

	// One instance and, through it, the sub-workflows it waits for.
	private async Task DescribeAsync(StringBuilder message, WorkflowSnapshot state, HashSet<string> described, CancellationToken cancellationToken)
	{
		if (!described.Add(state.Instance.InstanceId))
		{
			return;
		}

		message.Append(CultureInfo.InvariantCulture, $" Instance '{state.Instance.InstanceId}' of workflow '{state.Name}' is {state.Status}.");
		if (!Worker.RunsWorkflow(state.Name, state.Version))
		{
			message.Append(CultureInfo.InvariantCulture, $" No workflow '{state.Name}' (version '{state.Version}') is registered.");
		}

		if (state.PendingEvents is { Count: > 0 } events)
		{
			message.Append(CultureInfo.InvariantCulture, $" It waits for the events: {string.Join(", ", events)}.");
		}

		WorkflowApprovalQueryResult approvals = await Client.QueryApprovalsAsync(
			new WorkflowApprovalQuery { InstanceId = state.Instance.InstanceId, Statuses = [WorkflowApprovalStatus.Pending] },
			cancellationToken).ConfigureAwait(false);
		foreach (WorkflowApproval approval in approvals.Approvals)
		{
			message.Append(CultureInfo.InvariantCulture, $" It waits for an approval of group '{approval.Request.GroupName}' (approval '{approval.Request.ApprovalId}').");
		}

		await DescribeCallsAsync(message, state.Instance, described, cancellationToken).ConfigureAwait(false);
	}

	// The calls of an instance that have a record of being made and none of an answer.
	private async Task DescribeCallsAsync(StringBuilder message, WorkflowInstanceId instance, HashSet<string> described, CancellationToken cancellationToken)
	{
		IReadOnlyList<WorkflowHistoryEnvelope> history = await _store.GetHistoryEventsAsync(instance.InstanceId, instance.ExecutionId!, cancellationToken).ConfigureAwait(false);
		WorkflowEvent[] events = [.. history.Select(static envelope => (WorkflowEvent)JsonPayloadSerializer.Default.Deserialize(envelope.Payload, typeof(WorkflowEvent))!)];
		HashSet<int> answered = [.. events.Select(AnsweredCall).OfType<int>()];
		WorkflowEvent[] open = [.. events.Where(made => !answered.Contains(made.EventId))];

		string[] steps = [.. open.OfType<StepScheduledRecord>().Select(static step => step.Name).Distinct(StringComparer.Ordinal)];
		if (steps.Length > 0)
		{
			message.Append(CultureInfo.InvariantCulture, $" It waits for the steps: {string.Join(", ", steps)}.");
		}

		foreach (EntityCallScheduledRecord call in open.OfType<EntityCallScheduledRecord>())
		{
			message.Append(CultureInfo.InvariantCulture, $" It waits for entity '{call.InstanceId}'.");
			if (EntityInstanceId.TryParse(call.InstanceId, out string? entity, out _)
				&& !Worker.RegisteredEntityNames.Contains(entity, StringComparer.OrdinalIgnoreCase))
			{
				message.Append(CultureInfo.InvariantCulture, $" No entity '{entity}' is registered.");
			}
		}

		foreach (SubWorkflowCreatedRecord child in open.OfType<SubWorkflowCreatedRecord>())
		{
			WorkflowSnapshot? state = await Client.GetStateAsync(child.InstanceId!, cancellationToken: cancellationToken).ConfigureAwait(false);
			if (state is not null)
			{
				await DescribeAsync(message, state, described, cancellationToken).ConfigureAwait(false);
			}
		}
	}

	private static int? AnsweredCall(WorkflowEvent answer) => answer switch
	{
		StepCompletedRecord step => step.TaskScheduledId,
		StepFailedRecord step => step.TaskScheduledId,
		SubWorkflowCompletedRecord child => child.TaskScheduledId,
		SubWorkflowFailedRecord child => child.TaskScheduledId,
		EntityCallCompletedRecord entity => entity.TaskScheduledId,
		EntityCallFailedRecord entity => entity.TaskScheduledId,
		_ => null,
	};
}
