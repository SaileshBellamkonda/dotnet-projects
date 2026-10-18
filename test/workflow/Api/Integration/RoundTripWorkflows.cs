// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Workflow.Api.Integration;

/// <summary>An empty step/workflow input - none of the workflows in this folder need any.</summary>
[SuppressMessage("Performance", "CA1812", Justification = "Instantiated via JSON deserialization when the engine dispatches a workflow declaring this as its input type.")]
internal sealed record EmptyInput : BaseInput;

/// <summary>
/// Sits on a durable timer long enough for a test to observe it <c>Running</c>, raise an event into it, and
/// terminate it - the only two-window a REST-level round-trip test needs, without the workflow having to react
/// to anything itself.
/// </summary>
[SuppressMessage("Performance", "CA1812", Justification = "Instantiated by the workflow dispatcher via reflection.")]
[Workflow(Name = nameof(LongRunningWorkflow), Version = "V1")]
internal sealed class LongRunningWorkflow : WorkflowBase<EmptyInput, EmptyResult>
{
	/// <inheritdoc/>
	protected override async Task<EmptyResult> ExecuteAsync(WorkflowRunContext context, EmptyInput input)
	{
		ArgumentNullException.ThrowIfNull(context);

		await context.CreateTimer(context.CurrentUtcDateTime.AddSeconds(60), true).ConfigureAwait(true);
		return new();
	}
}

/// <summary>
/// Fails on its very first turn, every time - including after a rewind, which is the point: a round-trip test
/// needs a real <c>Failed</c> execution to rewind, and confirms rewind actually started a new execution attempt
/// (a new execution id) rather than merely accepting the request.
/// </summary>
[SuppressMessage("Performance", "CA1812", Justification = "Instantiated by the workflow dispatcher via reflection.")]
[Workflow(Name = nameof(AlwaysFailsWorkflow), Version = "V1")]
internal sealed class AlwaysFailsWorkflow : WorkflowBase<EmptyInput, EmptyResult>
{
	/// <inheritdoc/>
	protected override Task<EmptyResult> ExecuteAsync(WorkflowRunContext context, EmptyInput input)
		=> throw new InvalidOperationException("Deliberate failure - exists to give the rewind round trip something real to rewind.");
}

/// <summary>
/// Parks on <see cref="WorkflowRunContext.ReceiveEvent{T}"/> with no timeout, so a round-trip test can prove the
/// live-delivery path end to end: the instance genuinely waits (observable as <c>Running</c>, not yet complete)
/// until a REST-raised event actually reaches it, as opposed to the buffered-before-await path the unit-level
/// <c>ReceiveEventTests</c> already covers.
/// </summary>
[SuppressMessage("Performance", "CA1812", Justification = "Instantiated by the workflow dispatcher via reflection.")]
[Workflow(Name = nameof(ReceiveBeforeRaiseWorkflow), Version = "V1")]
internal sealed class ReceiveBeforeRaiseWorkflow : WorkflowBase<EmptyInput, EmptyResult>
{
	/// <inheritdoc/>
	protected override async Task<EmptyResult> ExecuteAsync(WorkflowRunContext context, EmptyInput input)
	{
		ArgumentNullException.ThrowIfNull(context);

		await context.ReceiveEvent<string>("go").ConfigureAwait(true);
		return new();
	}
}

/// <summary>
/// Waits on <see cref="WorkflowRunContext.ReceiveEvent{T}"/> for an event nothing ever raises, so its timeout
/// always elapses - proving <see cref="Exceptions.EventReceiveTimeoutException"/> actually fails the instance
/// against a real store and a real durable timer, not just the unit-level replay executor.
/// </summary>
[SuppressMessage("Performance", "CA1812", Justification = "Instantiated by the workflow dispatcher via reflection.")]
[Workflow(Name = nameof(ReceiveTimeoutWorkflow), Version = "V1")]
internal sealed class ReceiveTimeoutWorkflow : WorkflowBase<EmptyInput, EmptyResult>
{
	/// <inheritdoc/>
	protected override async Task<EmptyResult> ExecuteAsync(WorkflowRunContext context, EmptyInput input)
	{
		ArgumentNullException.ThrowIfNull(context);

		await context.ReceiveEvent<string>("neverComes", TimeSpan.FromSeconds(3)).ConfigureAwait(true);
		return new();
	}
}

/// <summary>
/// Sets a near-immediate execution deadline, then waits on <see cref="WorkflowRunContext.ReceiveEvent{T}"/> for an
/// event nothing ever raises and no timeout of its own - the only pending action in flight is the deadline timer,
/// so a round-trip test observing this instance fail proves <see cref="WorkflowRunContext.SetDeadline"/> actually
/// drives progress against a real store and a real durable timer, not just the unit-level replay executor.
/// </summary>
[SuppressMessage("Performance", "CA1812", Justification = "Instantiated by the workflow dispatcher via reflection.")]
[Workflow(Name = nameof(DeadlineWorkflow), Version = "V1")]
internal sealed class DeadlineWorkflow : WorkflowBase<EmptyInput, EmptyResult>
{
	/// <inheritdoc/>
	protected override async Task<EmptyResult> ExecuteAsync(WorkflowRunContext context, EmptyInput input)
	{
		ArgumentNullException.ThrowIfNull(context);

		context.SetDeadline(context.CurrentUtcDateTime.AddSeconds(3));
		await context.ReceiveEvent<string>("neverComes").ConfigureAwait(true);
		return new();
	}
}

/// <summary>
/// Fails its very first attempt at a given base instance id, then succeeds on every later attempt at that same
/// base id - the sub-workflow a <see cref="SubWorkflowRetryParentWorkflow"/> retries, so a round-trip test can
/// prove <c>CreateRetryableSubWorkflowAsync</c>'s <c>{id}:attempt-{k}</c> instance-id mangling against a real
/// store and a real worker.
/// </summary>
/// <remarks>
/// The static, process-wide dictionary is safe here only because each attempt is a distinct instance id that
/// this workflow's own body runs through exactly once (mirroring <see cref="AlwaysFailsWorkflow"/>'s own
/// always-throw-on-first-sight tolerance) - it is a round-trip test fixture, not a replay-safe production pattern.
/// </remarks>
[SuppressMessage("Performance", "CA1812", Justification = "Instantiated by the workflow dispatcher via reflection.")]
[Workflow(Name = nameof(FailsOnceSubWorkflow), Version = "V1")]
internal sealed class FailsOnceSubWorkflow : WorkflowBase<EmptyInput, EmptyResult>
{
	private static readonly ConcurrentDictionary<string, byte> _attemptedBaseInstanceIds = new(StringComparer.Ordinal);

	/// <inheritdoc/>
	protected override Task<EmptyResult> ExecuteAsync(WorkflowRunContext context, EmptyInput input)
	{
		ArgumentNullException.ThrowIfNull(context);

		string instanceId = context.Instance.InstanceId;
		int suffixIndex = instanceId.IndexOf(":attempt-", StringComparison.Ordinal);
		string baseInstanceId = suffixIndex < 0 ? instanceId : instanceId[..suffixIndex];

		if (_attemptedBaseInstanceIds.TryAdd(baseInstanceId, 0))
		{
			throw new InvalidOperationException("Deliberate first-attempt failure for the sub-workflow retry round trip.");
		}

		return Task.FromResult(new EmptyResult());
	}
}

/// <summary>
/// Retries a single <see cref="FailsOnceSubWorkflow"/> sub-workflow, addressed by an explicit, deterministic
/// child instance id derived from this parent's own instance id.
/// </summary>
[SuppressMessage("Performance", "CA1812", Justification = "Instantiated by the workflow dispatcher via reflection.")]
[Workflow(Name = nameof(SubWorkflowRetryParentWorkflow), Version = "V1")]
internal sealed class SubWorkflowRetryParentWorkflow : WorkflowBase<EmptyInput, EmptyResult>
{
	private static readonly StepRetryPolicy _retryPolicy = new(TimeSpan.FromMilliseconds(500), maxAttempts: 2);

	/// <inheritdoc/>
	protected override async Task<EmptyResult> ExecuteAsync(WorkflowRunContext context, EmptyInput input)
	{
		ArgumentNullException.ThrowIfNull(context);

		string childInstanceId = $"{context.Instance.InstanceId}-child";
		await context.CreateRetryableSubWorkflowAsync<EmptyResult>(nameof(FailsOnceSubWorkflow), "V1", childInstanceId, new EmptyInput(), _retryPolicy).ConfigureAwait(true);
		return new();
	}
}
