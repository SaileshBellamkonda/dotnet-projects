// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Workflow.Engine;

public sealed partial class WorkflowClient
{
	/// <summary>Rewinds a failed instance so it can run again from before its failures.</summary>
	/// <param name="instanceId">The instance to rewind.</param>
	/// <param name="reason">Why it is being rewound, recorded in the new execution's history.</param>
	/// <param name="cancellationToken">A token to observe while sending.</param>
	/// <returns>A task that completes once the rewind message is durably queued.</returns>
	/// <exception cref="ArgumentException"><paramref name="instanceId"/> is <see langword="null"/>, empty, or white space.</exception>
	/// <remarks>
	/// Takes effect only on an instance that is <em>not</em> running; a rewind aimed at a running instance is
	/// consumed and does nothing. It mints a new execution seeded with the old history minus the failed steps
	/// and sub-workflows that stopped the run, so the workflow resumes from what went wrong rather than from the start.
	/// A failure the workflow handled, with something recorded coming of it, stays in that history so that replay takes
	/// the same path; where such a failure was compensated and rethrown, the new execution fails as the old one did.
	/// Telling the two apart replays the registered workflow. Attempts
	/// a retry already followed up stay in that history too; the retried call then has its whole budget again, the attempt
	/// run again counting as the first. A history recorded before retry delays carried their attempt number runs only
	/// the last attempt again. A task still outstanding is not issued again; its result reaches the new execution when it arrives. A suspended
	/// instance stays suspended until it is resumed. Approvals nobody decided are asked again, and so are those that
	/// timed out, unless the workflow recorded further work after the timeout (see
	/// <see cref="WorkflowRunContext.RequestApproval"/>). An approval granted or denied keeps its decision.
	/// <para>
	/// Whatever reached a failed instance after it failed is claimed with the rewind. A task result or external event
	/// is carried into the new execution, a timer that came due is queued again for it, and a terminate, suspend or
	/// resume aimed at the failed execution is discarded. What is claimed with the rewind of a suspended instance is
	/// all carried into the new execution, except that a terminate wins: it ends the instance and nothing is rewound.
	/// Two rewinds racing each other, or a rewind racing another signal into the same claim window, is inherently
	/// unordered.
	/// </para>
	/// <para>
	/// <strong>Experimental</strong> — the clean-path storage-side transition (rewind's message actually reaching
	/// a real, failed instance's inbox) is proven by <c>RealStoreWorkerRoundTripTests</c>.
	/// </para>
	/// </remarks>
	public async Task RewindAsync(string instanceId, string reason, CancellationToken cancellationToken = default)
	{
		ArgumentException.ThrowIfNullOrWhiteSpace(instanceId);

		// Unsuffixed span name: a rewind targets an instance, and an instance id in a span name is the archetypal
		// excessive-cardinality mistake. It goes in an attribute instead.
		using Activity? activity = ActivitySource.StartActivity(EngineTracing.REWIND_WORKFLOW_SPAN, ActivityKind.Producer);
		activity?.SetTag(EngineTracing.INSTANCE_ID_ATTRIBUTE, instanceId);

		(string? traceParent, string? traceState) = EngineTracing.CaptureCurrent();
		await SendToInstanceAsync(
			instanceId,
			new ExecutionRewoundRecord { EventId = -1, Reason = reason, TraceParent = traceParent, TraceState = traceState },
			cancellationToken).ConfigureAwait(false);
	}

	/// <summary>Asks for a finished execution to be run again from one of its tasks, in a new execution.</summary>
	/// <param name="instanceId">The instance to run again.</param>
	/// <param name="expectedExecutionId">The execution the task was picked in.</param>
	/// <param name="sequenceNumber">The sequence number, in that execution's history, of the record that scheduled the picked step, sub-workflow, entity call or approval.</param>
	/// <param name="reason">Why it is being run again, recorded in the new execution's history.</param>
	/// <param name="cancellationToken">A token to observe while reading and sending.</param>
	/// <returns>A task that completes once the request is durably queued.</returns>
	/// <exception cref="ArgumentException"><paramref name="instanceId"/> or <paramref name="expectedExecutionId"/> is <see langword="null"/>, empty, or white space.</exception>
	/// <exception cref="WorkflowRerunRefusedException">The instance or the task cannot be run again; <see cref="WorkflowRerunRefusedException.Refusal"/> says why.</exception>
	/// <remarks>
	/// Only a completed, failed or terminated execution can be run again, and neither a sub-workflow nor a durable
	/// entity. The new execution keeps the history up to the end of the turn that recorded the picked task, without
	/// that task, and runs it and everything recorded later again, side effects included; tasks recorded in the same
	/// turn or earlier keep their results. See <see cref="WorkflowRerunPlanner"/>. External events the execution
	/// received are delivered again. Approvals at or after the point are asked again.
	/// <para>
	/// The checks made here are repeated when the request is applied, together with a replay of the kept history by
	/// the registered workflow. A request refused then is only logged by the worker, and the execution keeps its state.
	/// </para>
	/// <para>
	/// The store must revive the finished instance for the request, so one whose
	/// <see cref="IWorkflowMessageTransport.CanReviveForRerun"/> is <see langword="false"/> is refused before anything is
	/// sent. A store that cannot know until it sends, such as the HTTP store against an earlier server, throws a
	/// <see cref="WorkflowStoreException"/> then, with nothing sent. A worker that predates this operation cannot read
	/// the request or the history it creates, so upgrade all workers first.
	/// </para>
	/// </remarks>
	public async Task RerunFromAsync(string instanceId, string expectedExecutionId, long sequenceNumber, string reason, CancellationToken cancellationToken = default)
	{
		ArgumentException.ThrowIfNullOrWhiteSpace(instanceId);
		ArgumentException.ThrowIfNullOrWhiteSpace(expectedExecutionId);

		using Activity? activity = ActivitySource.StartActivity(EngineTracing.RERUN_WORKFLOW_SPAN, ActivityKind.Producer);
		activity?.SetTag(EngineTracing.INSTANCE_ID_ATTRIBUTE, instanceId);

		WorkflowRerunPlan plan = await PlanRerunAsync(instanceId, expectedExecutionId, sequenceNumber, cancellationToken).ConfigureAwait(false);
		if (plan.Refusal is { } refusal)
		{
			throw new WorkflowRerunRefusedException(refusal, plan.RefusalReason!);
		}

		(string? traceParent, string? traceState) = EngineTracing.CaptureCurrent();
		await SendToInstanceAsync(
			instanceId,
			new ExecutionRerunRecord
			{
				EventId = -1,
				FromSequenceNumber = sequenceNumber,
				ExpectedExecutionId = expectedExecutionId,
				Reason = reason,
				TraceParent = traceParent,
				TraceState = traceState,
			},
			cancellationToken).ConfigureAwait(false);
	}

	/// <inheritdoc/>
	/// <exception cref="ArgumentException"><paramref name="instanceId"/> or <paramref name="expectedExecutionId"/> is <see langword="null"/>, empty, or white space.</exception>
	/// <remarks>
	/// <see cref="RerunFromAsync"/> asks this first and sends only a plan without a refusal. The plan is read from the
	/// persisted history: what reached the instance after it finished is not seen, and the worker, which also replays
	/// the history with the registered workflow, may still refuse.
	/// </remarks>
	public async Task<WorkflowRerunPlan> PlanRerunAsync(string instanceId, string expectedExecutionId, long sequenceNumber, CancellationToken cancellationToken = default)
	{
		ArgumentException.ThrowIfNullOrWhiteSpace(instanceId);
		ArgumentException.ThrowIfNullOrWhiteSpace(expectedExecutionId);

		if (EntityInstanceId.TryParse(instanceId, out _, out _))
		{
			return WorkflowRerunPlanner.Refuse(WorkflowRerunRefusal.EntityInstance, $"'{instanceId}' is a durable entity, which has no tasks to run again.");
		}

		if (!_store.CanReviveForRerun)
		{
			return WorkflowRerunPlanner.Refuse(WorkflowRerunRefusal.RerunUnsupported, $"The workflow store '{_store.GetType().Name}' cannot deliver a request to run a finished instance again: its {nameof(IWorkflowMessageTransport.CanReviveForRerun)} is false.");
		}

		WorkflowSnapshot? state = await _store.GetWorkflowStateAsync(instanceId, executionId: null, cancellationToken).ConfigureAwait(false);
		if (state is null)
		{
			return WorkflowRerunPlanner.Refuse(WorkflowRerunRefusal.InstanceNotFound, $"There is no instance '{instanceId}'.");
		}

		if (!string.Equals(state.Instance.ExecutionId, expectedExecutionId, StringComparison.Ordinal))
		{
			return WorkflowRerunPlanner.Refuse(WorkflowRerunRefusal.StaleExecution, $"Instance '{instanceId}' has moved on from execution '{expectedExecutionId}'.");
		}

		if (state.Status is not (WorkflowStatus.Completed or WorkflowStatus.Failed or WorkflowStatus.Terminated))
		{
			return WorkflowRerunPlanner.Refuse(WorkflowRerunRefusal.NotFinished, $"Only a completed, failed or terminated execution can be run again; this one is {state.Status}.");
		}

		IReadOnlyList<WorkflowHistoryEnvelope> envelopes = await _store.GetHistoryEventsAsync(instanceId, expectedExecutionId, cancellationToken).ConfigureAwait(false);
		List<WorkflowEvent> history =
		[
			.. envelopes
				.OrderBy(static envelope => envelope.SequenceNumber)
				.Select(static envelope => (WorkflowEvent)JsonPayloadSerializer.Default.Deserialize(envelope.Payload, typeof(WorkflowEvent))!),
		];

		return WorkflowRerunPlanner.Plan(history, sequenceNumber, TimeProvider.GetUtcNow().UtcDateTime);
	}
}
