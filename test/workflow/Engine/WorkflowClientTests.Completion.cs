// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Workflow.Engine;

public sealed partial class WorkflowClientTests
{
	[Theory]
	[InlineData(WorkflowStatus.Completed)]
	[InlineData(WorkflowStatus.Failed)]
	[InlineData(WorkflowStatus.Terminated)]
	[InlineData(WorkflowStatus.Canceled)]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task WaitForCompletionAsync_ReturnsOnEveryTerminalStatus(WorkflowStatus terminal)
	{
		CancellationToken ct = TestContext.Current.CancellationToken;
		FakeStore store = new();
		store.States.Enqueue(Snapshot("inst-1", "exec-1", terminal));
		WorkflowClient client = new(store);

		WorkflowSnapshot? result = await client.WaitForCompletionAsync("inst-1", "exec-1", TimeSpan.FromSeconds(5), ct).ConfigureAwait(true);

		Assert.NotNull(result);
		Assert.Equal(terminal, result.Status);
	}

	[Theory]
	[InlineData(WorkflowStatus.Running)]
	[InlineData(WorkflowStatus.Pending)]
	[InlineData(WorkflowStatus.Suspended)]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task WaitForCompletionAsync_KeepsWaitingOnEveryNonTerminalStatus(WorkflowStatus nonTerminal)
	{
		// Suspended in particular is easy to mistake for terminal — it is a pause, and the workflow resumes.
		CancellationToken ct = TestContext.Current.CancellationToken;
		FakeStore store = new();
		store.States.Enqueue(Snapshot("inst-1", "exec-1", nonTerminal));
		store.States.Enqueue(Snapshot("inst-1", "exec-1", WorkflowStatus.Completed));
		WorkflowClient client = new(store) { WaitPollInterval = TimeSpan.Zero };

		WorkflowSnapshot? result = await client.WaitForCompletionAsync("inst-1", "exec-1", TimeSpan.FromSeconds(5), ct).ConfigureAwait(true);

		Assert.Equal(WorkflowStatus.Completed, result?.Status);
		Assert.Equal(2, store.StateReads.Count);
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task WaitForCompletionAsync_FollowsAContinueAsNewChain_ByDroppingTheExecutionIdPermanently()
	{
		// The subtlety a rewrite loses. A superseded execution stays ContinuedAsNew forever, so re-reading the
		// caller's original execution id each iteration spins until timeout. Once a generation reports
		// ContinuedAsNew the client must follow the instance, not that generation — and must keep following it,
		// because a chained workflow continues as new more than once.
		CancellationToken ct = TestContext.Current.CancellationToken;
		FakeStore store = new();
		store.States.Enqueue(Snapshot("inst-1", "exec-1", WorkflowStatus.ContinuedAsNew));
		store.States.Enqueue(Snapshot("inst-1", "exec-2", WorkflowStatus.ContinuedAsNew));
		store.States.Enqueue(Snapshot("inst-1", "exec-3", WorkflowStatus.Completed));
		WorkflowClient client = new(store) { WaitPollInterval = TimeSpan.Zero };

		WorkflowSnapshot? result = await client.WaitForCompletionAsync("inst-1", "exec-1", TimeSpan.FromSeconds(5), ct).ConfigureAwait(true);

		Assert.Equal(WorkflowStatus.Completed, result?.Status);
		Assert.Equal("exec-3", result?.Instance.ExecutionId);

		// First read uses the caller's execution id; every read after the first ContinuedAsNew uses none.
		Assert.Equal(["exec-1", null, null], store.StateReads);
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task WaitForCompletionAsync_ReadsAtLeastOnce_EvenWithAZeroTimeout()
	{
		// The deadline is checked after the read, so a workflow that is already finished is reported rather than
		// timing out on a technicality.
		CancellationToken ct = TestContext.Current.CancellationToken;
		FakeStore store = new();
		store.States.Enqueue(Snapshot("inst-1", "exec-1", WorkflowStatus.Completed));
		WorkflowClient client = new(store);

		WorkflowSnapshot? result = await client.WaitForCompletionAsync("inst-1", "exec-1", TimeSpan.Zero, ct).ConfigureAwait(true);

		Assert.NotNull(result);
		Assert.Single(store.StateReads);
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task WaitForCompletionAsync_TimingOut_ReturnsNullRatherThanThrowing()
	{
		CancellationToken ct = TestContext.Current.CancellationToken;
		FakeStore store = new();
		store.States.Enqueue(Snapshot("inst-1", "exec-1", WorkflowStatus.Running));
		WorkflowClient client = new(store) { WaitPollInterval = TimeSpan.Zero };

		WorkflowSnapshot? result = await client.WaitForCompletionAsync("inst-1", "exec-1", TimeSpan.Zero, ct).ConfigureAwait(true);

		Assert.Null(result);
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task WaitForCompletionAsync_AnUnknownInstance_KeepsWaitingRatherThanReturningNullImmediately()
	{
		// A start message that has not been claimed yet reads as no state at all. Treating that as "finished"
		// would make a wait immediately after a start return nothing.
		CancellationToken ct = TestContext.Current.CancellationToken;
		FakeStore store = new();
		store.States.Enqueue(null);
		store.States.Enqueue(Snapshot("inst-1", "exec-1", WorkflowStatus.Completed));
		WorkflowClient client = new(store) { WaitPollInterval = TimeSpan.Zero };

		WorkflowSnapshot? result = await client.WaitForCompletionAsync("inst-1", "exec-1", TimeSpan.FromSeconds(5), ct).ConfigureAwait(true);

		Assert.Equal(WorkflowStatus.Completed, result?.Status);
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task GetStateAsync_AndPurgeAsync_PassStraightThroughToTheStore()
	{
		CancellationToken ct = TestContext.Current.CancellationToken;
		FakeStore store = new();
		store.States.Enqueue(Snapshot("inst-1", "exec-1", WorkflowStatus.Running));
		WorkflowClient client = new(store);

		WorkflowSnapshot? state = await client.GetStateAsync("inst-1", "exec-1", ct).ConfigureAwait(true);
		Assert.NotNull(state);

		WorkflowPurgeFilter filter = new()
		{
			CreatedTimeFrom = DateTime.UnixEpoch,
			RuntimeStatus = [WorkflowStatus.Completed],
			Limit = 10,
		};
		WorkflowPurgeResult purged = await client.PurgeAsync(filter, ct).ConfigureAwait(true);

		Assert.Same(filter, store.PurgeFilters.Single());
		Assert.Equal(7, purged.DeletedInstanceCount);
	}
}
