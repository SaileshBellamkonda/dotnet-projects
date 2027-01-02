// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Workflow.Engine;

/// <summary>
/// The abstract base of the context a workflow executes against — its window onto replay state and the
/// surface it schedules work through.
/// </summary>
/// <remarks>
/// <see cref="ReplayWorkflowRunContext"/> is the sole concrete implementation. Deliberately minimal: no
/// <c>ScheduleTaskOptions</c>/retry-interceptor overload (the hosting layer owns
/// retry via its own client proxies, layered on top of <see cref="ScheduleStep{TResult}(string, string?, object?[])"/>), no
/// <c>CreateClient*</c> helpers. The custom-status hook is
/// a <c>WorkflowDefinition</c> member the dispatcher asks for rather than a member of this context.
/// </remarks>
public abstract class WorkflowRunContext
{
	/// <summary>Gets the identity of the workflow instance and execution currently running.</summary>
	public abstract WorkflowInstanceId Instance { get; }

	/// <summary>Gets whether the workflow is currently replaying previously-persisted history rather than processing newly-arrived events.</summary>
	public abstract bool IsReplaying { get; }

	/// <summary>Gets the current UTC time, as of the most recent workflow turn.</summary>
	/// <remarks>Sourced only from the batch's <c>TurnStartedRecord</c>'s <see cref="WorkflowEvent.Timestamp"/> — never <see cref="DateTime.UtcNow"/> — so replaying the same history always yields the same value.</remarks>
	public abstract DateTime CurrentUtcDateTime { get; }

	/// <summary>Gets the fairness key of this instance, or <see langword="null"/> when it has none.</summary>
	/// <value>The tenant id that the host gave the start of the instance.</value>
	/// <remarks>Virtual with a default so that a context deriving from this class keeps compiling and has no key.</remarks>
	public virtual string? FairnessKey => null;

	/// <summary>Gets the name this run was started under, or <see langword="null"/> when the context does not know it.</summary>
	/// <value>The scheduled name, which for a workflow registered by a prefix is the whole name and not the prefix.</value>
	/// <remarks>Virtual with a default so that a context deriving from this class keeps compiling and has no name.</remarks>
	public virtual string? Name => null;

	/// <summary>Gets the version this run was started under, or <see langword="null"/> when it has none or the context does not know it.</summary>
	/// <value>The scheduled version.</value>
	/// <remarks>Virtual with a default so that a context deriving from this class keeps compiling and has no version.</remarks>
	[SuppressMessage("Naming", "CA1721:Property names should not match get methods", Justification = "GetVersion asks for the version of one change in the code; this is the version of the run.")]
	public virtual string? Version => null;

	/// <summary>Gets the serializer this run uses for user payloads: step and sub-workflow inputs, event data, and the workflow's own input, output and custom status.</summary>
	/// <remarks>
	/// The engine's configured <see cref="IPayloadSerializer"/> (the one registered in dependency injection, else
	/// <see cref="JsonPayloadSerializer.Default"/>). <c>WorkflowBase</c> reads it when the derived class did not pass a
	/// serializer to its constructor, so authored code follows the host's choice without touching the container.
	/// Virtual with a default so a test double deriving from this class keeps compiling and behaves as the default
	/// deployment does. The engine's history events and message envelopes never use it.
	/// </remarks>
	public virtual IPayloadSerializer PayloadSerializer => JsonPayloadSerializer.Default;

	/// <summary>Schedules a step task and returns its result once it completes.</summary>
	/// <typeparam name="TResult">The step's result type.</typeparam>
	/// <param name="name">The step's registered name.</param>
	/// <param name="version">The step's registered version, or <see langword="null"/>.</param>
	/// <param name="parameters">The step's call parameters.</param>
	/// <returns>A task that completes with the step's result.</returns>
	/// <exception cref="Exceptions.StepFailedException">The step failed.</exception>
	public abstract Task<TResult> ScheduleStep<TResult>(string name, string? version, params object?[] parameters);

	/// <summary>Schedules a step task with per-call tuning and returns its result once it completes.</summary>
	/// <typeparam name="TResult">The step's result type.</typeparam>
	/// <param name="name">The step's registered name.</param>
	/// <param name="version">The step's registered version, or <see langword="null"/>.</param>
	/// <param name="options">This call's tuning — an attempt timeout, a local-wait abandon token, or both.</param>
	/// <param name="parameters">The step's call parameters.</param>
	/// <returns>A task that completes with the step's result.</returns>
	/// <exception cref="ArgumentNullException"><paramref name="options"/> is <see langword="null"/>.</exception>
	/// <exception cref="ArgumentException"><see cref="StepScheduleOptions.FairnessKey"/> is over 200 characters, or <see cref="StepScheduleOptions.Limit"/> has a blank or over-long name or key.</exception>
	/// <exception cref="ArgumentOutOfRangeException"><see cref="StepScheduleOptions.Priority"/> is not one of the levels.</exception>
	/// <exception cref="Exceptions.StepFailedException">The step failed, including timing out under <see cref="StepScheduleOptions.AttemptTimeout"/>.</exception>
	/// <remarks>A separate overload rather than optional parameters on <see cref="ScheduleStep{TResult}(string, string?, object?[])"/>, so an existing call with no options keeps resolving to the simpler overload unambiguously.</remarks>
	public abstract Task<TResult> ScheduleStep<TResult>(string name, string? version, StepScheduleOptions options, params object?[] parameters);

	/// <summary>Creates a sub-workflow instance and returns its result once it completes.</summary>
	/// <typeparam name="TResult">The sub-workflow's result type.</typeparam>
	/// <param name="name">The sub-workflow's registered name.</param>
	/// <param name="version">The sub-workflow's registered version, or <see langword="null"/>.</param>
	/// <param name="instanceId">The new instance's identifier, or <see langword="null"/> to auto-generate one.</param>
	/// <param name="input">The sub-workflow's input.</param>
	/// <returns>A task that completes with the sub-workflow's result.</returns>
	/// <exception cref="ArgumentException"><paramref name="instanceId"/> breaks the instance id rule (<see cref="InstanceIdRule"/>), or <paramref name="name"/> is empty or whitespace. Nothing is recorded and every replay throws again.</exception>
	/// <exception cref="Exceptions.SubWorkflowFailedException">The sub-workflow failed.</exception>
	/// <remarks>
	/// The engine creates the instance hidden. Use
	/// <see cref="CreateSubWorkflow{TResult}(string, string?, string?, object?, SubWorkflowOptions)"/> to create a visible one.
	/// </remarks>
	public abstract Task<TResult> CreateSubWorkflow<TResult>(string name, string? version, string? instanceId, object? input);

	/// <summary>Creates a sub-workflow instance with per-call tuning and returns its result once it completes.</summary>
	/// <typeparam name="TResult">The sub-workflow's result type.</typeparam>
	/// <param name="name">The sub-workflow's registered name.</param>
	/// <param name="version">The sub-workflow's registered version, or <see langword="null"/>.</param>
	/// <param name="instanceId">The new instance's identifier, or <see langword="null"/> to auto-generate one.</param>
	/// <param name="input">The sub-workflow's input.</param>
	/// <param name="options">This call's tuning, such as whether the instance is hidden.</param>
	/// <returns>A task that completes with the sub-workflow's result.</returns>
	/// <exception cref="ArgumentNullException"><paramref name="options"/> is <see langword="null"/>.</exception>
	/// <exception cref="Exceptions.SubWorkflowFailedException">The sub-workflow failed.</exception>
	/// <remarks>
	/// Virtual so that a context deriving from this class keeps compiling. This base implementation cannot honor
	/// <paramref name="options"/>: it calls <see cref="CreateSubWorkflow{TResult}(string, string?, string?, object?)"/>,
	/// so a context that is to honor them overrides this member. The engine's own context does.
	/// </remarks>
	public virtual Task<TResult> CreateSubWorkflow<TResult>(string name, string? version, string? instanceId, object? input, SubWorkflowOptions options)
	{
		ArgumentNullException.ThrowIfNull(options);

		return CreateSubWorkflow<TResult>(name, version, instanceId, input);
	}

	/// <summary>Creates a durable timer and returns <paramref name="state"/> once it fires.</summary>
	/// <typeparam name="T">The type of the value to return once the timer fires.</typeparam>
	/// <param name="fireAt">The UTC instant the timer should fire.</param>
	/// <param name="state">The value to return once the timer fires.</param>
	/// <param name="cancellationToken">A token that, when canceled, cancels the pending timer.</param>
	/// <returns>A task that completes with <paramref name="state"/> once the timer fires.</returns>
	public abstract Task<T> CreateTimer<T>(DateTime fireAt, T state, CancellationToken cancellationToken = default);

	/// <summary>Asks a group to approve something, and waits until someone decides or the approval expires.</summary>
	/// <param name="groupName">The group asked to decide. What a group is, and who belongs to it, is up to whatever serves approvals.</param>
	/// <param name="description">Everything an approver needs to decide, as whatever serves approvals presents it.</param>
	/// <param name="timeout">How long the approval stays open, counted from the turn that opens it.</param>
	/// <param name="cancellationToken">A token that, when canceled, withdraws the approval.</param>
	/// <returns>A task that completes with the decision, which is <see cref="ApprovalDecision.TimeOut"/> if nobody decided in time.</returns>
	/// <exception cref="NotSupportedException">This context does not support approvals; this base implementation always throws it.</exception>
	/// <remarks>
	/// <strong>Behaves like a timer.</strong> An open approval holds this execution's completion — returning, failing
	/// from the body, or continuing as new — until it is decided or <paramref name="cancellationToken"/> is canceled,
	/// so cancel the token of an approval the workflow stops caring about. Cancel it with
	/// <see cref="CancellationTokenSource.Cancel()"/>: <c>CancelAsync</c> runs the callback off the workflow thread.
	/// <para>
	/// Termination, an execution deadline, any other failure the engine imposes, and a purge close an open approval.
	/// A suspended instance keeps it open. Rewinding the instance asks again, with a new approval id and expiry, for
	/// an approval nobody had decided, and for one that timed out. A timeout the workflow recorded further work after,
	/// such as a step it ran in response and that succeeded, stands instead: the rewind keeps that work, so it keeps the
	/// timeout behind it. An approval granted or denied is never asked again by a rewind, which keeps the decision and
	/// its reason. A decision can still be discarded if the workflow withdraws the approval, or is terminated, before it
	/// applies it.
	/// </para>
	/// <para>
	/// The workflow store must keep approvals (<see cref="IWorkflowApprovalStore"/>). On one that does not, the turn that
	/// would open the approval fails the workflow, which no <see langword="catch"/> in the body sees.
	/// </para>
	/// <para>
	/// The description, and any reason or decider recorded with a decision, are kept in the instance's history, which
	/// anyone allowed to read the instance can see: put no secret in them.
	/// </para>
	/// </remarks>
	public virtual Task<ApprovalResult> RequestApproval(string groupName, string description, TimeSpan timeout, CancellationToken cancellationToken = default)
		=> throw new NotSupportedException($"This {nameof(WorkflowRunContext)} does not support approvals.");

	/// <summary>Waits for an external event of the given name, or times out.</summary>
	/// <typeparam name="T">The event payload's type.</typeparam>
	/// <param name="name">The event name to wait for, matched case-insensitively.</param>
	/// <param name="timeout">The most this call waits before timing out, or <see langword="null"/> to wait indefinitely.</param>
	/// <param name="cancellationToken">A token that, when canceled, cancels the pending wait.</param>
	/// <returns>A task that completes with the event's deserialized payload once one arrives.</returns>
	/// <exception cref="Exceptions.EventReceiveTimeoutException">No matching event arrived within <paramref name="timeout"/>.</exception>
	/// <remarks>
	/// <strong>Independent of <see cref="WorkflowDefinition.HandleExternalEvent"/>.</strong> Every event raised
	/// against this instance is delivered to <c>OnEvent</c>/<see cref="WorkflowDefinition.HandleExternalEvent"/>
	/// first, regardless of whether anything is waiting on it here — this method is a second, separate delivery
	/// path, not a replacement. The oldest outstanding <see cref="ReceiveEvent{T}"/> call for a given name consumes
	/// the next matching event; if none is waiting, the event is buffered until one calls this method for that name.
	/// <para>
	/// A zero <paramref name="timeout"/> checks the buffer and returns or throws immediately, without creating a
	/// durable timer. Any other finite value creates one, exactly like <see cref="CreateTimer{T}"/> — so, like a
	/// timer, a very long timeout that outlives many worker restarts still fires correctly, and a timeout an
	/// author stops awaiting (the losing side of a <see cref="Task.WhenAny(Task[])"/>) does not itself hold this
	/// execution open once its body has otherwise finished.
	/// </para>
	/// </remarks>
	public abstract Task<T> ReceiveEvent<T>(string name, TimeSpan? timeout = null, CancellationToken cancellationToken = default);

	/// <summary>Sends an external event to another workflow instance.</summary>
	/// <param name="instanceId">The identifier of the workflow instance to receive the event.</param>
	/// <param name="eventName">The event's name.</param>
	/// <param name="eventData">The event's payload.</param>
	/// <param name="deliverAt">The UTC instant before which the event must not be delivered, or <see langword="null"/> to deliver it as soon as possible.</param>
	/// <exception cref="ArgumentException"><paramref name="instanceId"/> is <see langword="null"/>, empty, whitespace or breaks the instance id rule (<see cref="InstanceIdRule"/>). Nothing is recorded and every replay throws again.</exception>
	/// <remarks>
	/// A delivery time makes this a durable delayed send, not a timer the sender waits on: the message is enqueued
	/// invisible until that instant, so the sending workflow may finish long before it lands. Compute it from
	/// <see cref="CurrentUtcDateTime"/> rather than the wall clock, or it differs on every replay.
	/// </remarks>
	public abstract void SendEvent(string instanceId, string eventName, object? eventData, DateTime? deliverAt = null);

	/// <summary>Returns a version value for <paramref name="versionKey"/>, pinned on first evaluation and replayed unchanged forever after.</summary>
	/// <param name="versionKey">The version key to look up. Independent keys are tracked independently.</param>
	/// <param name="currentVersion">The value to pin and return, if this is the first time this execution has ever evaluated <paramref name="versionKey"/>.</param>
	/// <returns><paramref name="currentVersion"/> on a genuine first evaluation; otherwise the value this key was already pinned to, even if that differs from <paramref name="currentVersion"/>.</returns>
	/// <exception cref="ArgumentException"><paramref name="versionKey"/> or <paramref name="currentVersion"/> is <see langword="null"/>, empty, or whitespace.</exception>
	/// <remarks>
	/// <strong>Returns synchronously, unlike every other primitive here that can observe history.</strong> A
	/// workflow branches on this value immediately — it cannot suspend to "catch up" with a future history event —
	/// so the value must already be known before the body runs. Call this once per decision point, right where the
	/// body branches on it; calling it with a different <paramref name="currentVersion"/> later in the same key's
	/// lifetime has no effect once a value is pinned.
	/// <para>
	/// <strong>The intended use is safely changing a running workflow's code.</strong> A deployment that changes
	/// what an in-flight instance's body does at a given point would otherwise replay non-deterministically —
	/// this lets the body ask "which version am I" and branch, so an instance started before the change keeps
	/// taking its original branch for the rest of its life, while a newly started instance takes the new one from
	/// the start.
	/// </para>
	/// <para>
	/// Pinned values do not carry across a <see cref="ContinueAsNew"/> by default — the next generation
	/// re-evaluates every key fresh, exactly as if it were a new instance — unless the call opts in via
	/// <c>carryVersions</c>.
	/// </para>
	/// </remarks>
	public abstract string GetVersion(string versionKey, string currentVersion);

	/// <summary>Sets, or replaces, the UTC instant by which this execution must finish.</summary>
	/// <param name="deadline">The UTC instant this execution must finish by.</param>
	/// <remarks>
	/// <strong>Returns synchronously and is fire-and-forget, like <see cref="SendEvent"/>.</strong> There is
	/// nothing to await — the deadline fires independently of whatever the body is doing, or blocked on, when it
	/// does, and fails the execution with <see cref="Exceptions.ExecutionDeadlineExceededException"/> the moment
	/// it does. Firing after the body has already finished in the same batch is a safe no-op.
	/// <para>
	/// Calling this again before the deadline fires simply replaces it — the superseded timer becomes inert.
	/// <see cref="StartWorkflowOptions.Deadline"/> sets an initial deadline for an execution's first generation
	/// before its body ever runs; call this directly to set one later or change it. A deadline does not carry
	/// across <see cref="ContinueAsNew"/> — the next generation has none until it calls this again.
	/// </para>
	/// </remarks>
	public abstract void SetDeadline(DateTime deadline);

	/// <summary>Calls a durable-entity operation and returns its reply once the entity has applied it.</summary>
	/// <typeparam name="TResult">The reply's type.</typeparam>
	/// <param name="instanceId">The target entity's instance id, in <c>@name@key</c> form.</param>
	/// <param name="operationName">The operation to invoke.</param>
	/// <param name="input">The operation's input, or <see langword="null"/> for none.</param>
	/// <returns>A task that completes with the operation's reply.</returns>
	/// <exception cref="ArgumentException"><paramref name="instanceId"/> is <see langword="null"/>, empty, whitespace or breaks the instance id rule (<see cref="InstanceIdRule"/>). Nothing is recorded and every replay throws again.</exception>
	/// <exception cref="Exceptions.EntityCallFailedException">The operation failed, or could not be applied at all.</exception>
	/// <remarks>
	/// <strong>Blocking, unlike a signal, and that difference is the whole reason it is a separate member.</strong>
	/// A signal returns nothing and cannot deadlock; a call parks this workflow until the entity answers. Every
	/// path through the entity dispatcher answers — a failing operation, an unregistered entity name, an
	/// unparseable id — because the alternative is a workflow that stays running forever.
	/// <para>
	/// <strong>An entity operation must not call back into the workflow that is calling it.</strong> One claim
	/// covers an entity's whole batch, so an operation that waited on its caller would hold the entity's lease
	/// until it lapsed and then start again.
	/// </para>
	/// </remarks>
	public abstract Task<TResult> CallEntity<TResult>(string instanceId, string operationName, object? input);

	/// <summary>Calls a durable-entity operation with input that is already serialized, and returns the reply as stored.</summary>
	/// <param name="instanceId">The target entity's instance id, in <c>@name@key</c> form.</param>
	/// <param name="operationName">The operation to invoke.</param>
	/// <param name="input">The operation's serialized input, or <see langword="null"/> for none.</param>
	/// <returns>A task that completes with the operation's serialized reply.</returns>
	/// <remarks>Neither side goes through the payload serializer, for a caller that only passes payloads on.</remarks>
	internal virtual Task<string?> CallEntitySerialized(string instanceId, string operationName, string? input)
		=> throw new NotSupportedException("This run context cannot call an entity with a serialized payload.");

	/// <summary>Takes exclusive access to a set of durable entities, and holds it until the returned scope is disposed.</summary>
	/// <param name="instanceIds">The entity instance ids to lock, in <c>@name@key</c> form. Order and duplicates do not matter — they are normalized.</param>
	/// <returns>A task that completes, once every entity is held, with the scope that releases them.</returns>
	/// <exception cref="ArgumentException"><paramref name="instanceIds"/> is empty, or contains an id that is not entity-addressed or breaks the instance id rule (<see cref="InstanceIdRule"/>). Nothing is recorded and every replay throws again.</exception>
	/// <remarks>
	/// <strong>Deadlock-free because acquisition order is canonical.</strong> The set is sorted here, once, and
	/// every entity in the chain forwards it in that order, so two workflows locking overlapping sets acquire in the
	/// same order and neither can be holding what the other needs next. That property is why the ids are
	/// normalized rather than taken as given.
	/// <para>
	/// <strong>All or nothing.</strong> If an entity in the set cannot take the lock, the task fails with an
	/// <see cref="Exceptions.EntityCallFailedException"/> and there is no scope to dispose: what the request had
	/// already taken is released for the caller. A section the caller entered earlier stays as it was.
	/// </para>
	/// <para>
	/// <strong>Inside the section, call the entities — do not signal them.</strong> A signal carries no sender,
	/// so an entity cannot tell the holder's signal from anyone else's and defers them all; a call carries the
	/// caller's identity and is admitted. A signal sent to a locked entity is not lost, it simply waits for the
	/// section to end.
	/// </para>
	/// <para>
	/// Release by disposing the scope, and prefer <c>await using</c> so an exception inside the section does not
	/// strand the lock. A stranded lock is recoverable rather than permanent — the entity publishes its holder,
	/// and the store's cleanup surface lists sections whose holder is gone — but recovery is an operator action.
	/// </para>
	/// </remarks>
	public abstract Task<IAsyncDisposable> LockEntities(IReadOnlyList<string> instanceIds);

	/// <summary>Requests that, once this execution finishes, the workflow instance continue as a new execution.</summary>
	/// <param name="input">The new execution's input.</param>
	/// <param name="newVersion">The registered version the new execution should run under, or <see langword="null"/> to keep the current version.</param>
	/// <param name="carryUnreceivedEvents">
	/// Whether events this execution has buffered but never consumed via <see cref="ReceiveEvent{T}"/> — because
	/// no matching call was ever made, not because one is still waiting — should be replayed into the next
	/// execution generation's own history instead of being dropped. Defaults to <see langword="false"/>: an
	/// unreceived event is dropped, the same generation boundary that already applies to everything else about
	/// the previous execution.
	/// </param>
	/// <param name="carryVersions">
	/// Whether every version key this execution has pinned via <see cref="GetVersion"/> should carry into the
	/// next execution generation as if already pinned there too. Defaults to <see langword="false"/>: the next
	/// generation re-evaluates every key fresh, the same generation boundary <paramref name="carryUnreceivedEvents"/>
	/// draws for buffered events. Set this when a long-lived, frequently-continuing instance should keep making
	/// the same version decision for its whole life once it has made it once.
	/// </param>
	public abstract void ContinueAsNew(object? input, string? newVersion = null, bool carryUnreceivedEvents = false, bool carryVersions = false);

	/// <summary>Creates a GUID that is stable across replays of this execution.</summary>
	/// <returns>A deterministic GUID, unique within this execution.</returns>
	/// <remarks>
	/// <strong>Workflow code must never call <see cref="Guid.NewGuid"/>.</strong> A fresh random GUID differs on
	/// every replay, so any decision made from one — an idempotency key, a generated instance id, a record
	/// identifier — silently diverges from the history that recorded it, which is precisely the class of bug
	/// replay determinism exists to prevent.
	/// <para>
	/// Derived from the execution id and a per-execution call counter, so the Nth call within an execution always
	/// returns the same value however many times that execution is replayed. Two executions never collide, except that
	/// a rewind and a run again from a task deliberately repeat the values of the execution they replace.
	/// </para>
	/// </remarks>
	public abstract Guid NewGuid();
}
