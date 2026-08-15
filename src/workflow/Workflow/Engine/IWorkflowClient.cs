// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Workflow.Engine;

/// <summary>
/// Starts, controls, and reads workflow instances from outside the engine.
/// </summary>
/// <remarks>
/// <strong>Extracted so callers can be tested without a store.</strong> <see cref="WorkflowClient"/> is sealed, so
/// anything routed through it — a REST handler, a scheduler, a CLI command — had no seam at all and could only be
/// covered against a real database. That is a testing gap rather than a design one, which is why this interface
/// mirrors the existing class exactly instead of reshaping it.
/// <para>
/// Every control operation here is <strong>asynchronous in the durable sense</strong>: the message is queued and
/// applied when the instance is next dispatched. A completed task means the request was accepted, never that the
/// workflow has acted on it.
/// </para>
/// </remarks>
public interface IWorkflowClient
{
	/// <summary>Starts a workflow under a generated instance id.</summary>
	/// <param name="name">The registered workflow name.</param>
	/// <param name="version">The workflow version, or <see langword="null"/> for the unversioned registration.</param>
	/// <param name="input">The workflow's input.</param>
	/// <param name="cancellationToken">A token to observe while starting.</param>
	/// <returns>A task completing with the new instance and execution ids.</returns>
	Task<WorkflowInstanceId> StartWorkflowAsync(string name, string? version, object? input, CancellationToken cancellationToken = default);

	/// <summary>Starts a workflow under a caller-chosen instance id.</summary>
	/// <param name="instanceId">The instance id to create.</param>
	/// <param name="name">The registered workflow name.</param>
	/// <param name="version">The workflow version, or <see langword="null"/> for the unversioned registration.</param>
	/// <param name="input">The workflow's input.</param>
	/// <param name="cancellationToken">A token to observe while starting.</param>
	/// <returns>A task completing with the instance and execution ids.</returns>
	/// <exception cref="ArgumentException"><paramref name="instanceId"/> is blank or breaks <see cref="InstanceIdRule"/>; nothing is queued.</exception>
	Task<WorkflowInstanceId> StartWorkflowAsync(string instanceId, string name, string? version, object? input, CancellationToken cancellationToken = default);

	/// <summary>Starts a workflow under a caller-chosen instance id, with tags, a deferred start, or replace-if-terminal semantics.</summary>
	/// <param name="instanceId">The instance id to create.</param>
	/// <param name="name">The registered workflow name.</param>
	/// <param name="version">The workflow version, or <see langword="null"/> for the unversioned registration.</param>
	/// <param name="input">The workflow's input.</param>
	/// <param name="options">Tags, a deferred start time, and/or replace-if-terminal semantics, or <see langword="null"/> for today's defaults.</param>
	/// <param name="cancellationToken">A token to observe while starting.</param>
	/// <returns>A task completing with the instance and execution ids.</returns>
	/// <exception cref="ArgumentException"><paramref name="instanceId"/> is blank or breaks <see cref="InstanceIdRule"/>, or <paramref name="options"/> is invalid; nothing is queued.</exception>
	Task<WorkflowInstanceId> StartWorkflowAsync(string instanceId, string name, string? version, object? input, StartWorkflowOptions? options, CancellationToken cancellationToken = default);

	/// <summary>Requests termination of an instance.</summary>
	/// <param name="instanceId">The instance to terminate.</param>
	/// <param name="reason">Why it is being terminated, recorded in history.</param>
	/// <param name="cancellationToken">A token to observe while sending.</param>
	/// <returns>A task that completes once the request is durably queued.</returns>
	Task TerminateAsync(string instanceId, string reason, CancellationToken cancellationToken = default);

	/// <summary>Suspends a running instance, holding its messages until it is resumed.</summary>
	/// <param name="instanceId">The instance to suspend.</param>
	/// <param name="reason">Why it is being suspended, recorded in history.</param>
	/// <param name="cancellationToken">A token to observe while sending.</param>
	/// <returns>A task that completes once the request is durably queued.</returns>
	Task SuspendAsync(string instanceId, string reason, CancellationToken cancellationToken = default);

	/// <summary>Resumes a suspended instance.</summary>
	/// <param name="instanceId">The instance to resume.</param>
	/// <param name="reason">Why it is being resumed, recorded in history.</param>
	/// <param name="cancellationToken">A token to observe while sending.</param>
	/// <returns>A task that completes once the request is durably queued.</returns>
	Task ResumeAsync(string instanceId, string reason, CancellationToken cancellationToken = default);

	/// <summary>Raises an external event into an instance.</summary>
	/// <param name="instanceId">The instance to raise the event into.</param>
	/// <param name="eventName">The event name the workflow is waiting on.</param>
	/// <param name="input">The event payload.</param>
	/// <param name="cancellationToken">A token to observe while sending.</param>
	/// <returns>A task that completes once the event is durably queued.</returns>
	/// <exception cref="ArgumentException"><paramref name="instanceId"/> is blank or breaks <see cref="InstanceIdRule"/>; nothing is queued.</exception>
	/// <remarks>
	/// An id in <c>@name@key</c> form addresses a durable entity, which the event creates if it does not exist, as
	/// <see cref="SignalEntityAsync"/> does. An event creates nothing else: one raised at a workflow nobody has started
	/// is accepted, and is not delivered to an instance started under that id later if it was already due by then.
	/// </remarks>
	[SuppressMessage("Design", "CA1030:Use events where appropriate",
		Justification = "This raises a durable workflow event into a remote instance through the store; a CLR event is not a substitute for a queued message.")]
	Task RaiseEventAsync(string instanceId, string eventName, object? input, CancellationToken cancellationToken = default);

	/// <summary>Rewinds a failed instance so it can run again from before its failures.</summary>
	/// <param name="instanceId">The instance to rewind.</param>
	/// <param name="reason">Why it is being rewound, recorded in the new execution's history.</param>
	/// <param name="cancellationToken">A token to observe while sending.</param>
	/// <returns>A task that completes once the request is durably queued.</returns>
	Task RewindAsync(string instanceId, string reason, CancellationToken cancellationToken = default);

	/// <summary>Asks for a finished execution to be run again from one of its tasks, in a new execution.</summary>
	/// <param name="instanceId">The instance to run again.</param>
	/// <param name="expectedExecutionId">The execution the task was picked in; refused if the instance has moved on to another.</param>
	/// <param name="sequenceNumber">The sequence number, in that execution's history, of the record that scheduled the picked step, sub-workflow, entity call or approval.</param>
	/// <param name="reason">Why it is being run again, recorded in the new execution's history.</param>
	/// <param name="cancellationToken">A token to observe while reading and sending.</param>
	/// <returns>A task that completes once the request is durably queued.</returns>
	/// <remarks>
	/// The picked task and everything recorded in a later turn run again; side effects happen again. See
	/// <see cref="WorkflowRerunPlanner"/> for what is kept. The default implementation throws
	/// <see cref="NotSupportedException"/>, so an implementation written before this member existed keeps compiling.
	/// </remarks>
	Task RerunFromAsync(string instanceId, string expectedExecutionId, long sequenceNumber, string reason, CancellationToken cancellationToken = default)
		=> throw new NotSupportedException($"'{this.GetType().Name}' cannot run an execution again from a task.");

	/// <summary>Works out what <see cref="RerunFromAsync"/> would do with the same arguments, and sends nothing.</summary>
	/// <param name="instanceId">The instance to run again.</param>
	/// <param name="expectedExecutionId">The execution the task was picked in.</param>
	/// <param name="sequenceNumber">The sequence number, in that execution's history, of the record that scheduled the picked task.</param>
	/// <param name="cancellationToken">A token to observe while reading.</param>
	/// <returns>A task completing with the plan; its <see cref="WorkflowRerunPlan.Refusal"/> says why it cannot be done when it cannot.</returns>
	/// <remarks>
	/// The default implementation throws <see cref="NotSupportedException"/>, so an implementation written before this
	/// member existed keeps compiling.
	/// </remarks>
	Task<WorkflowRerunPlan> PlanRerunAsync(string instanceId, string expectedExecutionId, long sequenceNumber, CancellationToken cancellationToken = default)
		=> throw new NotSupportedException($"'{this.GetType().Name}' cannot run an execution again from a task.");

	/// <summary>Force-releases a durable entity's critical section from outside the workflow that acquired it.</summary>
	/// <param name="instanceId">The locked entity to release.</param>
	/// <param name="lockedBy">The instance id currently recorded as the lock's holder.</param>
	/// <param name="reason">Why the lock is being force-released, recorded in the entity's history.</param>
	/// <param name="cancellationToken">A token to observe while sending.</param>
	/// <returns>A task that completes once the force-release message is durably queued.</returns>
	Task ForceReleaseEntityLockAsync(string instanceId, string lockedBy, string reason, CancellationToken cancellationToken = default);

	/// <summary>Signals a durable entity from outside a workflow, creating the entity if it does not exist.</summary>
	/// <param name="instanceId">The target entity's id, in <c>@name@key</c> form. See <see cref="EntityInstanceId.Format"/>.</param>
	/// <param name="operationName">The operation to invoke.</param>
	/// <param name="input">The operation's input, or <see langword="null"/> for none.</param>
	/// <param name="deliverAt">The UTC instant before which the signal must not be delivered, or <see langword="null"/> to deliver it as soon as possible.</param>
	/// <param name="cancellationToken">A token to observe while sending.</param>
	/// <returns>A task that completes once the signal is durably queued.</returns>
	/// <exception cref="ArgumentException"><paramref name="instanceId"/> breaks <see cref="InstanceIdRule"/> or is not an entity id with a name; the parameter named is <c>instanceId</c> also when the fault is in the name or key inside it. Nothing is queued.</exception>
	/// <remarks>
	/// Fire-and-forget: there is no reply. The default implementation throws <see cref="NotSupportedException"/>, so an
	/// implementation written before this member existed keeps compiling.
	/// </remarks>
	Task SignalEntityAsync(string instanceId, string operationName, object? input, DateTime? deliverAt = null, CancellationToken cancellationToken = default)
		=> throw new NotSupportedException($"'{this.GetType().Name}' cannot signal entities.");

	/// <summary>Reads an instance's current state.</summary>
	/// <param name="instanceId">The instance to read.</param>
	/// <param name="executionId">The execution to read, or <see langword="null"/> for the current one.</param>
	/// <param name="cancellationToken">A token to observe while reading.</param>
	/// <returns>A task completing with the snapshot, or <see langword="null"/> when the instance is unknown.</returns>
	Task<WorkflowSnapshot?> GetStateAsync(string instanceId, string? executionId = null, CancellationToken cancellationToken = default);

	/// <summary>Waits until an instance reaches a terminal status.</summary>
	/// <param name="instanceId">The instance to wait on.</param>
	/// <param name="executionId">The execution to wait on, or <see langword="null"/> to follow continue-as-new.</param>
	/// <param name="timeout">How long to wait before giving up.</param>
	/// <param name="cancellationToken">A token to observe while waiting.</param>
	/// <returns>A task completing with the terminal snapshot, or <see langword="null"/> if the timeout elapsed first.</returns>
	Task<WorkflowSnapshot?> WaitForCompletionAsync(string instanceId, string? executionId, TimeSpan timeout, CancellationToken cancellationToken = default);

	/// <summary>Purges every instance matching a filter.</summary>
	/// <param name="filter">Which instances to purge.</param>
	/// <param name="cancellationToken">A token to observe while purging.</param>
	/// <returns>A task completing with how many instances were removed.</returns>
	Task<WorkflowPurgeResult> PurgeAsync(WorkflowPurgeFilter filter, CancellationToken cancellationToken = default);
}
