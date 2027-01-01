// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using GoldBull.Workflow.Api.Security;

using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Http.HttpResults;
using Microsoft.AspNetCore.Routing;

namespace GoldBull.Workflow.Api.Endpoints;

/// <content>What an instance is waiting for, and which of its steps are queued or running.</content>
internal static partial class WorkflowEndpoints
{
	/// <summary>Maps the pending read: the current execution's awaited events, and its timers that have not fired.</summary>
	/// <remarks>
	/// Only the current execution is read: timers do not carry over a continue-as-new, and a rewind copies the ones it
	/// keeps into the new execution's history. A history records no cancellation, so the timer behind a receive whose
	/// event arrived, or behind a step that finished within its time limit, is listed until it fires. The awaited events
	/// are not in the history: they are what the last turn published (<see cref="WorkflowSnapshot.PendingEvents"/>).
	/// </remarks>
	private static void MapWorkflowPending(this RouteGroupBuilder group)
		=> group.MapGet("/workflows/{instanceId}/pending", static async Task<Results<Ok<WorkflowPendingResponse>, NotFound>> (
				HttpContext context,
				string taskHub,
				string instanceId,
				CancellationToken cancellationToken) =>
			{
				if (context.ResolveState(taskHub) is not { } store)
				{
					return TypedResults.NotFound();
				}

				WorkflowSnapshot? snapshot = await store
					.GetWorkflowStateAsync(instanceId, executionId: null, cancellationToken)
					.ConfigureAwait(false);

				if (snapshot is null
					|| (await context.GetRestrictedPatternsAsync(taskHub, cancellationToken).ConfigureAwait(false) is { } patterns
						&& !WorkflowNamePatterns.IsExecutionAllowed(patterns, snapshot.Name, snapshot.Instance.InstanceId)))
				{
					return TypedResults.NotFound();
				}

				// A finished instance waits for nothing, whatever timers it left behind, and whoever finished it.
				bool finished = snapshot.Status.IsTerminal();
				List<WorkflowPendingTimerResponse> timers = finished || snapshot.Instance.ExecutionId is not { } executionId
					? []
					: DescribePendingTimers(await store.GetHistoryEventsAsync(instanceId, executionId, cancellationToken).ConfigureAwait(false));

				// Otherwise as published, where null says that the store does not know rather than that there are none.
				return TypedResults.Ok(new WorkflowPendingResponse { Events = finished ? [] : snapshot.PendingEvents, Timers = timers });
			})
			.WithName("GetWorkflowPending")
			.WithNameTreatment(WorkflowNameTreatment.EnforcedByHandler)
			.WithSummary("Reads what a workflow instance's current execution is waiting for.")
			.RequireAuthorization(WorkflowApiPolicies.WORKFLOWS_READ);

	/// <summary>Maps the read of which scheduled steps are queued and which are running.</summary>
	/// <remarks>
	/// History records that a step was scheduled, not whether a worker has it: that is in the step queue, which only a
	/// store implementing <see cref="IWorkflowStepQueueStore"/> can read. Without one the steps are reported unknown, not
	/// as an error.
	/// </remarks>
	private static void MapWorkflowPendingSteps(this RouteGroupBuilder group)
		=> group.MapGet("/workflows/{instanceId}/pending/steps", static async Task<Results<Ok<WorkflowPendingStepsResponse>, NotFound>> (
				HttpContext context,
				string taskHub,
				string instanceId,
				CancellationToken cancellationToken) =>
			{
				if (context.ResolveState(taskHub) is not { } store)
				{
					return TypedResults.NotFound();
				}

				WorkflowSnapshot? snapshot = await store
					.GetWorkflowStateAsync(instanceId, executionId: null, cancellationToken)
					.ConfigureAwait(false);

				if (snapshot is null
					|| (await context.GetRestrictedPatternsAsync(taskHub, cancellationToken).ConfigureAwait(false) is { } patterns
						&& !WorkflowNamePatterns.IsExecutionAllowed(patterns, snapshot.Name, snapshot.Instance.InstanceId)))
				{
					return TypedResults.NotFound();
				}

				IReadOnlyList<WorkflowStepQueueEntry>? entries = store is IWorkflowStepQueueStore stepQueue
					? await stepQueue.GetStepQueueAsync(instanceId, cancellationToken).ConfigureAwait(false)
					: null;

				return TypedResults.Ok(new WorkflowPendingStepsResponse
				{
					Steps = entries is null
						? null
						: await DescribePendingStepsAsync(store, instanceId, snapshot.Instance.ExecutionId, entries, cancellationToken).ConfigureAwait(false),
				});
			})
			.WithName("GetWorkflowPendingSteps")
			.WithNameTreatment(WorkflowNameTreatment.EnforcedByHandler)
			.WithSummary("Reads which of a workflow instance's scheduled steps are queued and which are running.")
			.RequireAuthorization(WorkflowApiPolicies.WORKFLOWS_READ);

	/// <summary>Describes the queued steps that belong to an instance's current execution.</summary>
	/// <returns>The steps, in the order they were scheduled.</returns>
	/// <remarks>
	/// The queue holds what every execution of the instance scheduled. A rewound execution still takes the results of
	/// steps scheduled before the rewind, which stay queued under the execution that scheduled them; what a continue-as-new
	/// or a run again leaves behind answers nothing and is left out. The history names the executions rewound from, so it
	/// is read only when the queue holds a step of another execution.
	/// </remarks>
	private static async Task<IReadOnlyList<WorkflowPendingStepResponse>> DescribePendingStepsAsync(
		IWorkflowStateStore store,
		string instanceId,
		string? executionId,
		IReadOnlyList<WorkflowStepQueueEntry> entries,
		CancellationToken cancellationToken)
	{
		if (executionId is null)
		{
			return [];
		}

		HashSet<string> executions = new(StringComparer.Ordinal) { executionId };
		if (entries.Any(entry => !executions.Contains(entry.ExecutionId)))
		{
			IReadOnlyList<WorkflowHistoryEnvelope> history = await store.GetHistoryEventsAsync(instanceId, executionId, cancellationToken).ConfigureAwait(false);
			executions.UnionWith(ReadRewoundFrom(history));
		}

		return
		[
			.. entries
				.Where(entry => executions.Contains(entry.ExecutionId))
				.Select(DescribePendingStep)
				.OfType<WorkflowPendingStepResponse>()
				.OrderBy(static step => step.TaskId),
		];
	}

	/// <summary>Reads the ids of the executions a history's execution was rewound from.</summary>
	/// <returns>The ids, empty for an execution that was never rewound.</returns>
	private static IReadOnlyList<string> ReadRewoundFrom(IReadOnlyList<WorkflowHistoryEnvelope> history)
	{
		WorkflowHistoryEnvelope? started = history.FirstOrDefault(static envelope => string.Equals(Describe(envelope).EventType, nameof(WorkflowEventType.ExecutionStarted), StringComparison.Ordinal));

		return started is not null && JsonPayloadSerializer.Default.Deserialize(started.Payload, typeof(ExecutionStartedRecord)) is ExecutionStartedRecord execution
			? execution.RewoundFromExecutionIds ?? []
			: [];
	}

	/// <summary>Reads the step a queued message asks a worker to run.</summary>
	/// <returns>The step, or <see langword="null"/> for a message that cannot be read as one, which no worker can run either.</returns>
	private static WorkflowPendingStepResponse? DescribePendingStep(WorkflowStepQueueEntry entry)
	{
		try
		{
			return JsonPayloadSerializer.Default.Deserialize(entry.Payload, typeof(WorkflowMessage)) is WorkflowMessage { Event: StepScheduledRecord step }
				? new WorkflowPendingStepResponse { TaskId = step.EventId, Name = step.Name, State = entry.IsRunning ? "Running" : entry.IsWaiting ? "Waiting" : "Queued" }
				: null;
		}
		catch (Exception exception) when (exception is JsonException or NotSupportedException or InvalidOperationException or ArgumentException or FormatException)
		{
			return null;
		}
	}

	/// <summary>Reads the timers a history leaves open: created and not fired.</summary>
	/// <returns>The open timers, in the order they were created.</returns>
	/// <remarks>
	/// Of the execution deadlines only the last one set can still be open: setting another replaces it, and a replaced
	/// deadline does nothing when it fires.
	/// </remarks>
	private static List<WorkflowPendingTimerResponse> DescribePendingTimers(IReadOnlyList<WorkflowHistoryEnvelope> history)
	{
		Dictionary<int, TimerCreatedRecord> open = [];
		int? deadlineTimerId = null;

		foreach (WorkflowHistoryEnvelope envelope in history)
		{
			switch (ReadTimerEvent(envelope))
			{
				case TimerCreatedRecord created:
					open[created.EventId] = created;
					if (created.IsExecutionDeadline)
					{
						deadlineTimerId = created.EventId;
					}

					break;

				case TimerFiredRecord fired:
					_ = open.Remove(fired.TimerId);
					break;
			}
		}

		return
		[
			.. open.Values
				.Where(timer => !timer.IsExecutionDeadline || timer.EventId == deadlineTimerId)
				.OrderBy(static timer => timer.EventId)
				.Select(static timer => new WorkflowPendingTimerResponse
				{
					TimerId = timer.EventId,
					FireAt = timer.FireAt,
					EventName = timer.EventName,
					IsExecutionDeadline = timer.IsExecutionDeadline,
				}),
		];
	}

	/// <summary>Reads a history entry that records a timer.</summary>
	/// <returns>The timer record, or <see langword="null"/> for any other entry.</returns>
	private static WorkflowEvent? ReadTimerEvent(WorkflowHistoryEnvelope envelope)
	{
		Type? recordType = Describe(envelope).EventType switch
		{
			nameof(WorkflowEventType.TimerCreated) => typeof(TimerCreatedRecord),
			nameof(WorkflowEventType.TimerFired) => typeof(TimerFiredRecord),
			_ => null,
		};

		return recordType is null
			? null
			: (WorkflowEvent?)JsonPayloadSerializer.Default.Deserialize(envelope.Payload, recordType);
	}
}
