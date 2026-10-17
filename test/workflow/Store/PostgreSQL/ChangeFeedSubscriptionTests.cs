// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using GoldBull.Workflow.Store.Internal;

namespace GoldBull.Workflow.Store;

/// <summary>
/// Proves one watcher's buffer of the change feed: filtering when offered, combining equal signals, never waiting, and
/// answering a buffer that overflowed with a resync in front of the newest signal.
/// </summary>
[SuppressMessage("Maintainability", "CA1515:Consider making public types internal",
	Justification = "xUnit test class; must be public for test discovery.")]
public sealed class ChangeFeedSubscriptionTests
{
	private static readonly TimeSpan _wait = TimeSpan.FromSeconds(10);

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public void Offer_ForAnInstanceTheFilterNames_IsReadInOrder()
	{
		ChangeFeedSubscription subscription = new(new WorkflowChangeFilter { InstanceId = "a" }, capacity: 8);

		subscription.Offer(Change("a", WorkflowChangeKind.Created));
		subscription.Offer(Change("a", WorkflowChangeKind.Checkpointed));

		Assert.Equal([Change("a", WorkflowChangeKind.Created), Change("a", WorkflowChangeKind.Checkpointed)], Drain(subscription));
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public void Offer_ForAnotherInstance_IsNotBuffered()
	{
		ChangeFeedSubscription subscription = new(new WorkflowChangeFilter { InstanceId = "a" }, capacity: 2);

		// More than the buffer holds: if the filter were applied when reading, this would overflow into a resync.
		for (int i = 0; i < 10; i++)
		{
			subscription.Offer(Change($"other-{i}", WorkflowChangeKind.Checkpointed));
		}

		Assert.Equal(0, subscription.Pending);
		Assert.False(subscription.TryRead(out _));
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public void Offer_AResync_IsNeverHiddenByTheFilter()
	{
		ChangeFeedSubscription subscription = new(new WorkflowChangeFilter { InstanceId = "a" }, capacity: 4);

		subscription.Offer(WorkflowChange.Resync);

		Assert.Equal([WorkflowChange.Resync], Drain(subscription));
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public void Offer_ASignalEqualToOneWaiting_IsCombinedWithIt()
	{
		ChangeFeedSubscription subscription = new(new WorkflowChangeFilter(), capacity: 4);

		subscription.Offer(Change("a", WorkflowChangeKind.Checkpointed));
		subscription.Offer(Change("a", WorkflowChangeKind.Checkpointed));
		subscription.Offer(Change("a", WorkflowChangeKind.StepClaimed));

		Assert.Equal([Change("a", WorkflowChangeKind.Checkpointed), Change("a", WorkflowChangeKind.StepClaimed)], Drain(subscription));
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public void Offer_ASignalEqualToOneAlreadyRead_IsDeliveredAgain()
	{
		ChangeFeedSubscription subscription = new(new WorkflowChangeFilter(), capacity: 4);
		subscription.Offer(Change("a", WorkflowChangeKind.Checkpointed));
		Assert.True(subscription.TryRead(out _));

		subscription.Offer(Change("a", WorkflowChangeKind.Checkpointed));

		Assert.Equal([Change("a", WorkflowChangeKind.Checkpointed)], Drain(subscription));
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public void Offer_WhenTheBufferIsFull_KeepsTheNewestSignalBehindAResync()
	{
		ChangeFeedSubscription subscription = new(new WorkflowChangeFilter(), capacity: 3);
		for (int i = 0; i < 3; i++)
		{
			subscription.Offer(Change($"i{i}", WorkflowChangeKind.Created));
		}

		subscription.Offer(Change("newest", WorkflowChangeKind.Created));

		Assert.Equal([WorkflowChange.Resync, Change("newest", WorkflowChangeKind.Created)], Drain(subscription));
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public void Offer_ManyMoreThanTheBufferHolds_NeverGrowsItAndEndsOnTheNewest()
	{
		ChangeFeedSubscription subscription = new(new WorkflowChangeFilter(), capacity: 4);

		for (int i = 0; i < 1000; i++)
		{
			subscription.Offer(Change($"i{i}", WorkflowChangeKind.Checkpointed));
			Assert.True(subscription.Pending <= 4);
		}

		List<WorkflowChange> read = Drain(subscription);
		Assert.Contains(WorkflowChange.Resync, read);
		Assert.Equal(Change("i999", WorkflowChangeKind.Checkpointed), read[^1]);
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public void Offer_AResyncWhileOneWaits_IsNotQueuedTwice()
	{
		ChangeFeedSubscription subscription = new(new WorkflowChangeFilter(), capacity: 4);

		subscription.Offer(WorkflowChange.Resync);
		subscription.Offer(WorkflowChange.Resync);

		Assert.Equal([WorkflowChange.Resync], Drain(subscription));
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task WaitToReadAsync_WhenASignalIsOffered_Completes()
	{
		ChangeFeedSubscription subscription = new(new WorkflowChangeFilter(), capacity: 4);
		ValueTask<bool> waiting = subscription.WaitToReadAsync(TestContext.Current.CancellationToken);
		Assert.False(waiting.IsCompleted);

		subscription.Offer(Change("a", WorkflowChangeKind.Created));

		Assert.True(await waiting.AsTask().WaitAsync(_wait, TestContext.Current.CancellationToken));
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task WaitToReadAsync_WhenCanceled_Throws()
	{
		ChangeFeedSubscription subscription = new(new WorkflowChangeFilter(), capacity: 4);
		using CancellationTokenSource cancellation = new();
		Task<bool> waiting = subscription.WaitToReadAsync(cancellation.Token).AsTask();

		await cancellation.CancelAsync();

		await Assert.ThrowsAnyAsync<OperationCanceledException>(() => waiting.WaitAsync(_wait, TestContext.Current.CancellationToken));
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task Complete_LetsTheReaderTakeWhatWaitsAndThenEnds()
	{
		ChangeFeedSubscription subscription = new(new WorkflowChangeFilter(), capacity: 4);
		subscription.Offer(Change("a", WorkflowChangeKind.Created));

		subscription.Complete();
		subscription.Offer(Change("b", WorkflowChangeKind.Created));

		Assert.True(await subscription.WaitToReadAsync(TestContext.Current.CancellationToken));
		Assert.True(subscription.TryRead(out WorkflowChange? change));
		Assert.Equal("a", change.InstanceId);
		Assert.False(await subscription.WaitToReadAsync(TestContext.Current.CancellationToken));
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task Complete_WithAnError_RethrowsItOnceTheBufferIsEmpty()
	{
		ChangeFeedSubscription subscription = new(new WorkflowChangeFilter(), capacity: 4);
		subscription.Offer(Change("a", WorkflowChangeKind.Created));
		InvalidOperationException error = new("listener failed");

		subscription.Complete(error);

		Assert.True(await subscription.WaitToReadAsync(TestContext.Current.CancellationToken));
		Assert.True(subscription.TryRead(out _));
		InvalidOperationException thrown = await Assert.ThrowsAsync<InvalidOperationException>(() => subscription.WaitToReadAsync(TestContext.Current.CancellationToken).AsTask());
		Assert.Same(error, thrown);
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task Complete_WhileTheReaderWaits_WakesIt()
	{
		ChangeFeedSubscription subscription = new(new WorkflowChangeFilter(), capacity: 4);
		Task<bool> waiting = subscription.WaitToReadAsync(TestContext.Current.CancellationToken).AsTask();

		subscription.Complete();

		Assert.False(await waiting.WaitAsync(_wait, TestContext.Current.CancellationToken));
	}

	[Theory]
	[InlineData(0)]
	[InlineData(1)]
	[InlineData(-5)]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public void Constructor_WithABufferTooSmallForAResyncAndANewestSignal_Throws(int capacity)
	{
		Assert.Throws<ArgumentOutOfRangeException>(() => new ChangeFeedSubscription(new WorkflowChangeFilter(), capacity));
	}

	private static WorkflowChange Change(string instanceId, WorkflowChangeKind kind)
		=> new() { InstanceId = instanceId, ExecutionId = $"{instanceId}-execution", Kind = kind };

	private static List<WorkflowChange> Drain(ChangeFeedSubscription subscription)
	{
		List<WorkflowChange> read = [];
		while (subscription.TryRead(out WorkflowChange? change))
		{
			read.Add(change);
		}

		return read;
	}
}
