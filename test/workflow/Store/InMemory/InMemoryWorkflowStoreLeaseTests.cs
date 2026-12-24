// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Workflow.Store;

/// <summary>
/// Tests leases and retry delays against a clock the test moves. The conformance kit waits in real time, so it can
/// only tell that a lease or a delay ends somewhere; these tests check where it ends, as the routines
/// <c>sp_renew_workflow_lock</c>, <c>sp_abandon_workflow</c> and their step counterparts set it.
/// </summary>
/// <remarks>Every claim waits for no time: the clock stands still, so a wait would never end.</remarks>
[SuppressMessage("Maintainability", "CA1515:Consider making public types internal",
	Justification = "xUnit test class; must be public for test discovery.")]
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class InMemoryWorkflowStoreLeaseTests
{
	private static readonly TimeSpan _lease = TimeSpan.FromMinutes(1);
	private static readonly TimeSpan _delay = TimeSpan.FromMinutes(10);
	private static readonly TimeSpan _tick = TimeSpan.FromTicks(1);

	private readonly ManualTimeProvider _clock = new();
	private readonly IWorkflowStore _store;

	public InMemoryWorkflowStoreLeaseTests()
		=> _store = new InMemoryWorkflowStore(new InMemoryWorkflowStoreOptions { HubName = "leases", LeaseDuration = _lease }, timeProvider: _clock);

	[Fact]
	public async Task RenewWorkflowLockAsync_StartsAFullLeaseFromNow()
	{
		await CreateAsync();
		WorkflowClaim claim = await ClaimAsync();
		_clock.Advance(TimeSpan.FromSeconds(40));

		DateTime renewedUntil = await _store.RenewWorkflowLockAsync("one", claim.LockToken, TestContext.Current.CancellationToken);

		Assert.Equal(_clock.Now + _lease, renewedUntil);
		_clock.Advance(_lease - _tick);
		Assert.Null(await TryClaimAsync());
		_clock.Advance(_tick);
		Assert.NotNull(await TryClaimAsync());
	}

	[Fact]
	public async Task RenewStepLockAsync_StartsAFullLeaseFromNow()
	{
		StepClaim claim = await ClaimAStepAsync();
		_clock.Advance(TimeSpan.FromSeconds(40));

		DateTime renewedUntil = await _store.RenewStepLockAsync(claim.MessageId, claim.LockToken, TestContext.Current.CancellationToken);

		Assert.Equal(_clock.Now + _lease, renewedUntil);
		_clock.Advance(_lease - _tick);
		Assert.Null(await TryClaimStepAsync());
		_clock.Advance(_tick);
		Assert.NotNull(await TryClaimStepAsync());
	}

	[Fact]
	public async Task AbandonWorkflowAsync_WithARetryDelay_HoldsTheInstanceForExactlyTheDelay()
	{
		await CreateAsync();
		WorkflowClaim claim = await ClaimAsync();

		await _store.AbandonWorkflowAsync("one", claim.LockToken, _delay, TestContext.Current.CancellationToken);
		await _store.SendMessagesAsync([new WorkflowOutboundMessage { TargetInstanceId = "one", Payload = "{}" }], TestContext.Current.CancellationToken);

		_clock.Advance(_delay - _tick);
		Assert.Null(await TryClaimAsync());
		_clock.Advance(_tick);
		WorkflowClaim again = await ClaimAsync();
		Assert.Equal(2, again.DequeueCount);
		Assert.Equal(2, again.Messages.Count);
	}

	[Fact]
	public async Task AbandonStepAsync_WithARetryDelay_HoldsTheStepForExactlyTheDelay()
	{
		StepClaim claim = await ClaimAStepAsync();

		await _store.AbandonStepAsync(claim.MessageId, claim.LockToken, _delay, TestContext.Current.CancellationToken);

		_clock.Advance(_delay - _tick);
		Assert.Null(await TryClaimStepAsync());
		_clock.Advance(_tick);
		Assert.NotNull(await TryClaimStepAsync());
	}

	[Fact]
	public async Task AbandonWorkflowAsync_WithADelayThatIsNotPositive_LeavesTheInstanceClaimable()
	{
		await CreateAsync();
		WorkflowClaim claim = await ClaimAsync();

		await _store.AbandonWorkflowAsync("one", claim.LockToken, TimeSpan.FromSeconds(-1), TestContext.Current.CancellationToken);

		Assert.NotNull(await TryClaimAsync());
	}

	private Task CreateAsync()
		=> _store.CreateWorkflowAsync(new CreateWorkflowRequest
		{
			InstanceId = "one",
			ExecutionId = "first",
			ExecutionCreatedAt = _clock.Now,
			Name = "Order",
			Version = "1.0",
			StartMessagePayload = "{}",
			DedupeStatuses = [],
		}, TestContext.Current.CancellationToken);

	private Task<WorkflowClaim?> TryClaimAsync()
		=> _store.TryClaimWorkflowAsync(WorkflowWorkItemKind.Workflow, TimeSpan.Zero, TestContext.Current.CancellationToken);

	private Task<StepClaim?> TryClaimStepAsync()
		=> _store.TryClaimStepAsync(TimeSpan.Zero, TestContext.Current.CancellationToken);

	private async Task<WorkflowClaim> ClaimAsync()
		=> Assert.IsType<WorkflowClaim>(await TryClaimAsync().ConfigureAwait(false));

	private async Task<StepClaim> ClaimAStepAsync()
	{
		await CreateAsync().ConfigureAwait(false);
		WorkflowClaim claim = await ClaimAsync().ConfigureAwait(false);
		await _store.CheckpointWorkflowAsync(new WorkflowStoreCheckpoint
		{
			InstanceId = "one",
			ExecutionId = claim.ExecutionId,
			ExecutionCreatedAt = claim.ExecutionCreatedAt,
			LockToken = claim.LockToken,
			NewHistoryEvents = [],
			ConsumedMessageIds = [.. claim.Messages.Select(message => message.MessageId)],
			WorkflowMessages = [],
			TimerMessages = [],
			StepMessages = [new WorkflowOutboundMessage { TargetInstanceId = "one", Payload = "{}" }],
		}, TestContext.Current.CancellationToken).ConfigureAwait(false);

		return Assert.IsType<StepClaim>(await TryClaimStepAsync().ConfigureAwait(false));
	}

	/// <summary>A clock that stands still until the test moves it.</summary>
	private sealed class ManualTimeProvider : TimeProvider
	{
		private DateTimeOffset _now = new(2026, 1, 1, 12, 0, 0, TimeSpan.Zero);

		internal DateTime Now => _now.UtcDateTime;

		internal void Advance(TimeSpan by) => _now += by;

		public override DateTimeOffset GetUtcNow() => _now;
	}
}
