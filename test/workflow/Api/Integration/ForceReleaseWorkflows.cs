// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Workflow.Api.Integration;

/// <summary>The workflow input both force-release workflows share: which <see cref="CounterEntity"/> key to lock.</summary>
[SuppressMessage("Performance", "CA1812", Justification = "Instantiated via JSON deserialization when the engine dispatches this workflow.")]
internal sealed record LockEntityKeyInput : BaseInput
{
	/// <summary>Gets the key of the <see cref="CounterEntity"/> instance to lock.</summary>
	public required string EntityKey { get; init; }
}

/// <summary>
/// Acquires a critical section on a <see cref="CounterEntity"/> and holds it for far longer than any test's own
/// poll timeout, so the only way a second, waiting caller (<see cref="LockWaiterWorkflow"/>) proceeds within that
/// timeout is a force-release actually taking effect — not this workflow's own timer happening to elapse first.
/// </summary>
/// <remarks>
/// Calls <c>add</c> once before locking, purely so the entity has state: <c>FN_GET_ENTITY</c> requires the
/// entity-exists token regardless of lock state, so a locked-but-never-touched entity is invisible to
/// <c>GetEntityAsync</c> — a test polling for "locked" would time out against a real, correctly-locked entity for
/// a reason that has nothing to do with locking. Found by this test's own first run, not assumed.
/// </remarks>
[SuppressMessage("Performance", "CA1812", Justification = "Instantiated by the workflow dispatcher via reflection.")]
[Workflow(Name = nameof(LockHolderWorkflow), Version = "V1")]
internal sealed class LockHolderWorkflow : WorkflowBase<LockEntityKeyInput, EmptyResult>
{
	/// <inheritdoc/>
	protected override async Task<EmptyResult> ExecuteAsync(WorkflowRunContext context, LockEntityKeyInput input)
	{
		ArgumentNullException.ThrowIfNull(context);
		ArgumentNullException.ThrowIfNull(input);

		await context.CallEntityAsync<int>("counter", input.EntityKey, "add", 1).ConfigureAwait(true);

		await using (ConfiguredAsyncDisposable @lock = (await context.LockEntitiesAsync(("counter", input.EntityKey)).ConfigureAwait(true)).ConfigureAwait(true))
		{
			await context.CreateTimer(context.CurrentUtcDateTime.AddSeconds(90), true).ConfigureAwait(true);
		}

		return new EmptyResult();
	}
}

/// <summary>
/// Waits to acquire the same critical section a <see cref="LockHolderWorkflow"/> is holding, then proves it
/// actually got in by calling an operation on the entity — the only way this workflow ever completes within a
/// test's timeout, since the entity dispatcher only re-checks a deferred lock request every
/// <c>DeferredMessageRetryInterval</c> (five seconds), not on release itself.
/// </summary>
[SuppressMessage("Performance", "CA1812", Justification = "Instantiated by the workflow dispatcher via reflection.")]
[Workflow(Name = nameof(LockWaiterWorkflow), Version = "V1")]
internal sealed class LockWaiterWorkflow : WorkflowBase<LockEntityKeyInput, EmptyResult>
{
	/// <inheritdoc/>
	protected override async Task<EmptyResult> ExecuteAsync(WorkflowRunContext context, LockEntityKeyInput input)
	{
		ArgumentNullException.ThrowIfNull(context);
		ArgumentNullException.ThrowIfNull(input);

		await using (ConfiguredAsyncDisposable @lock = (await context.LockEntitiesAsync(("counter", input.EntityKey)).ConfigureAwait(true)).ConfigureAwait(true))
		{
			await context.CallEntityAsync<int>("counter", input.EntityKey, "add", 100).ConfigureAwait(true);
		}

		return new EmptyResult();
	}
}
