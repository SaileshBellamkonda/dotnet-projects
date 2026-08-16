// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Threading.Channels;

namespace GoldBull.Workflow.Store.Conformance;

/// <summary>
/// Exercises <see cref="IWorkflowChangeFeed"/>: every watch starts with <see cref="WorkflowChangeKind.ResyncRequired"/>,
/// and after that signals the creation of an instance, a checkpoint, a step claim, a step completion, a step given
/// back and an accepted approval decision, for the right instance and no other; a filter hides every other instance;
/// several watches each see a change; cancellation and a store that stops end the enumeration; and a source of signals
/// that was dropped is made good with another <see cref="WorkflowChangeKind.ResyncRequired"/>. Skipped for a store
/// without the facet.
/// </summary>
/// <remarks>
/// Nothing here sleeps to wait for a watch to become live: the first item of a watch is the point from which every
/// change is signalled, so each test waits for that and then changes the store. A signal that must not arrive is proven
/// by following it with one that must, and checking which comes first.
/// </remarks>
public abstract partial class WorkflowStoreConformanceTests
{
	private static readonly TimeSpan _changeWait = TimeSpan.FromSeconds(30);
	private static readonly TimeSpan _noChangeWait = TimeSpan.FromMilliseconds(300);
	private static readonly TimeSpan _reconnectWait = TimeSpan.FromSeconds(90);

	/// <summary>
	/// Drops whatever the store's change feed listens with, so that it has to listen again, which a test of the resync
	/// after a lost connection needs and no provider-neutral code can do.
	/// </summary>
	/// <param name="cancellationToken">A token to observe while dropping it.</param>
	/// <returns>
	/// A task completing with <see langword="true"/> once the feed's source of signals has been dropped, or
	/// <see langword="false"/> when this provider cannot do so, which skips the test.
	/// </returns>
	/// <remarks>The default drops nothing. A provider's test project overrides it, for example by ending the connection from the server.</remarks>
	protected virtual Task<bool> TryDropChangeListenerAsync(CancellationToken cancellationToken) => Task.FromResult(false);

	/// <summary>A watch begins with the instruction to read, and says nothing more until something changes.</summary>
	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task WatchAsync_BeginsWithResyncRequired_AndThenWaitsForAChange()
	{
		IWorkflowChangeFeed feed = RequireChangeFeed();

		ChangeWatch watch = await ChangeWatch.StartAsync(feed, new WorkflowChangeFilter()).ConfigureAwait(false);
		await using (watch.ConfigureAwait(false))
		{
			Assert.Null(await watch.NextOrNullAsync(_noChangeWait).ConfigureAwait(false));
		}
	}

	/// <summary>Creating an instance is signalled, with the execution it was created under.</summary>
	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task WatchAsync_AfterACreate_SignalsTheInstanceCreated()
	{
		IWorkflowChangeFeed feed = RequireChangeFeed();
		string instanceId = NewInstanceId();

		ChangeWatch watch = await ChangeWatch.StartAsync(feed, new WorkflowChangeFilter { InstanceId = instanceId }).ConfigureAwait(false);
		await using (watch.ConfigureAwait(false))
		{
			(_, string executionId, _) = await CreateInstanceAsync(instanceId).ConfigureAwait(false);

			AssertChange(await watch.NextAsync().ConfigureAwait(false), instanceId, executionId, WorkflowChangeKind.Created);
		}
	}

	/// <summary>A checkpoint is signalled, with the execution it applied to.</summary>
	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task WatchAsync_AfterACheckpoint_SignalsTheInstanceCheckpointed()
	{
		IWorkflowChangeFeed feed = RequireChangeFeed();
		(string instanceId, string executionId, DateTime executionCreatedAt) = await CreateInstanceAsync().ConfigureAwait(false);
		WorkflowClaim claim = await ClaimInstanceAsync(instanceId).ConfigureAwait(false);

		ChangeWatch watch = await ChangeWatch.StartAsync(feed, new WorkflowChangeFilter { InstanceId = instanceId }).ConfigureAwait(false);
		await using (watch.ConfigureAwait(false))
		{
			await Store.CheckpointWorkflowAsync(
				BuildCheckpoint(instanceId, executionId, executionCreatedAt, claim.LockToken, consumedMessageIds: [.. claim.Messages.Select(message => message.MessageId)]),
				TestContext.Current.CancellationToken).ConfigureAwait(false);

			AssertChange(await watch.NextAsync().ConfigureAwait(false), instanceId, executionId, WorkflowChangeKind.Checkpointed);
		}
	}

	/// <summary>A worker claiming a step is signalled, so that the step reads as running.</summary>
	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task WatchAsync_AfterAStepClaim_SignalsStepClaimed()
	{
		IWorkflowChangeFeed feed = RequireChangeFeed();
		(string instanceId, string executionId) = await ScheduleAStepAsync().ConfigureAwait(false);

		ChangeWatch watch = await ChangeWatch.StartAsync(feed, new WorkflowChangeFilter { InstanceId = instanceId }).ConfigureAwait(false);
		await using (watch.ConfigureAwait(false))
		{
			Assert.NotNull(await Store.TryClaimStepAsync(TimeSpan.FromSeconds(5), TestContext.Current.CancellationToken).ConfigureAwait(false));

			AssertChange(await watch.NextAsync().ConfigureAwait(false), instanceId, executionId, WorkflowChangeKind.StepClaimed);
		}
	}

	/// <summary>Completing a step is signalled, named by the instance and execution that scheduled it.</summary>
	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task WatchAsync_AfterAStepCompletion_SignalsStepCompleted()
	{
		IWorkflowChangeFeed feed = RequireChangeFeed();
		(string instanceId, string executionId) = await ScheduleAStepAsync().ConfigureAwait(false);
		StepClaim claim = (await Store.TryClaimStepAsync(TimeSpan.FromSeconds(5), TestContext.Current.CancellationToken).ConfigureAwait(false))!;

		ChangeWatch watch = await ChangeWatch.StartAsync(feed, new WorkflowChangeFilter { InstanceId = instanceId }).ConfigureAwait(false);
		await using (watch.ConfigureAwait(false))
		{
			await Store.CompleteStepAsync(
				new StepCompletion
				{
					MessageId = claim.MessageId,
					LockToken = claim.LockToken,
					Response = new WorkflowOutboundMessage { TargetInstanceId = instanceId, Payload = """{"eventType":"StepCompleted"}""" },
				},
				TestContext.Current.CancellationToken).ConfigureAwait(false);

			AssertChange(await watch.NextAsync().ConfigureAwait(false), instanceId, executionId, WorkflowChangeKind.StepCompleted);
		}
	}

	/// <summary>A step given back is signalled, so that it reads as queued again.</summary>
	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task WatchAsync_AfterAStepIsAbandoned_SignalsStepAbandoned()
	{
		IWorkflowChangeFeed feed = RequireChangeFeed();
		(string instanceId, string executionId) = await ScheduleAStepAsync().ConfigureAwait(false);
		StepClaim claim = (await Store.TryClaimStepAsync(TimeSpan.FromSeconds(5), TestContext.Current.CancellationToken).ConfigureAwait(false))!;

		ChangeWatch watch = await ChangeWatch.StartAsync(feed, new WorkflowChangeFilter { InstanceId = instanceId }).ConfigureAwait(false);
		await using (watch.ConfigureAwait(false))
		{
			await Store.AbandonStepAsync(claim.MessageId, claim.LockToken, TestContext.Current.CancellationToken).ConfigureAwait(false);

			AssertChange(await watch.NextAsync().ConfigureAwait(false), instanceId, executionId, WorkflowChangeKind.StepAbandoned);
		}
	}

	/// <summary>An accepted decision on an approval is signalled, for the instance that asked.</summary>
	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task WatchAsync_AfterAnApprovalDecision_SignalsApprovalResolved()
	{
		IWorkflowChangeFeed feed = RequireChangeFeed();
		IWorkflowApprovalStore approvals = RequireApprovalStore();
		OpenedApproval opened = await OpenApprovalAsync().ConfigureAwait(false);

		ChangeWatch watch = await ChangeWatch.StartAsync(feed, new WorkflowChangeFilter { InstanceId = opened.InstanceId }).ConfigureAwait(false);
		await using (watch.ConfigureAwait(false))
		{
			await ResolveAcceptedAsync(approvals, opened.Request, ApprovalDecision.Approve).ConfigureAwait(false);

			AssertChange(await watch.NextAsync().ConfigureAwait(false), opened.InstanceId, opened.ExecutionId, WorkflowChangeKind.ApprovalResolved);
		}
	}

	/// <summary>An instance a checkpoint starts is signalled as created, beside the checkpoint itself.</summary>
	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task WatchAsync_AfterACheckpointThatStartsAnInstance_SignalsTheCheckpointAndTheCreation()
	{
		IWorkflowChangeFeed feed = RequireChangeFeed();
		(string instanceId, string executionId, DateTime executionCreatedAt) = await CreateInstanceAsync().ConfigureAwait(false);
		WorkflowClaim claim = await ClaimInstanceAsync(instanceId).ConfigureAwait(false);
		string childInstanceId = NewInstanceId();
		string childExecutionId = Guid.NewGuid().ToString("N");

		ChangeWatch watch = await ChangeWatch.StartAsync(feed, new WorkflowChangeFilter()).ConfigureAwait(false);
		await using (watch.ConfigureAwait(false))
		{
			await Store.CheckpointWorkflowAsync(
				BuildCheckpoint(
					instanceId, executionId, executionCreatedAt, claim.LockToken,
					consumedMessageIds: [.. claim.Messages.Select(message => message.MessageId)],
					workflowMessages:
					[
						new WorkflowOutboundMessage
						{
							TargetInstanceId = childInstanceId,
							Payload = """{"eventType":"ExecutionStarted"}""",
							TargetInstanceBootstrap = new WorkflowInstanceBootstrap
							{
								ExecutionId = childExecutionId,
								ExecutionCreatedAt = DateTime.UtcNow,
								Name = "ConformanceTestWorkflow",
								Version = "1.0",
							},
						},
					]),
				TestContext.Current.CancellationToken).ConfigureAwait(false);

			// Two signals, in no promised order.
			WorkflowChange[] changes = [await watch.NextAsync().ConfigureAwait(false), await watch.NextAsync().ConfigureAwait(false)];
			Assert.Contains(new WorkflowChange { InstanceId = instanceId, ExecutionId = executionId, Kind = WorkflowChangeKind.Checkpointed }, changes);
			Assert.Contains(new WorkflowChange { InstanceId = childInstanceId, ExecutionId = childExecutionId, Kind = WorkflowChangeKind.Created }, changes);
		}
	}

	/// <summary>A message that starts an instance is signalled as a creation; the same message to one that exists is not.</summary>
	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task WatchAsync_AfterASendThatStartsAnInstance_SignalsItCreatedOnlyTheFirstTime()
	{
		IWorkflowChangeFeed feed = RequireChangeFeed();
		string targetInstanceId = NewInstanceId();
		string targetExecutionId = Guid.NewGuid().ToString("N");

		ChangeWatch watch = await ChangeWatch.StartAsync(feed, new WorkflowChangeFilter()).ConfigureAwait(false);
		await using (watch.ConfigureAwait(false))
		{
			await SendBootstrappingMessageAsync(targetInstanceId, targetExecutionId).ConfigureAwait(false);
			AssertChange(await watch.NextAsync().ConfigureAwait(false), targetInstanceId, targetExecutionId, WorkflowChangeKind.Created);

			// The target exists now, so this creates nothing. The creation of another instance after it proves nothing
			// was signalled in between: it would have arrived first.
			await SendBootstrappingMessageAsync(targetInstanceId, Guid.NewGuid().ToString("N")).ConfigureAwait(false);
			string otherInstanceId = NewInstanceId();
			(_, string otherExecutionId, _) = await CreateInstanceAsync(otherInstanceId).ConfigureAwait(false);

			AssertChange(await watch.NextAsync().ConfigureAwait(false), otherInstanceId, otherExecutionId, WorkflowChangeKind.Created);
		}
	}

	/// <summary>A watch of one instance is never told of another, and is told of its own.</summary>
	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task WatchAsync_ForOneInstance_NeverSignalsAnother()
	{
		IWorkflowChangeFeed feed = RequireChangeFeed();
		string watchedInstanceId = NewInstanceId();
		string otherInstanceId = NewInstanceId();

		ChangeWatch watch = await ChangeWatch.StartAsync(feed, new WorkflowChangeFilter { InstanceId = watchedInstanceId }).ConfigureAwait(false);
		await using (watch.ConfigureAwait(false))
		{
			// The other instance changes first. Its signal, had it been let through, would be the next item.
			await CreateInstanceAsync(otherInstanceId).ConfigureAwait(false);
			(_, string watchedExecutionId, _) = await CreateInstanceAsync(watchedInstanceId).ConfigureAwait(false);

			AssertChange(await watch.NextAsync().ConfigureAwait(false), watchedInstanceId, watchedExecutionId, WorkflowChangeKind.Created);
			Assert.Null(await watch.NextOrNullAsync(_noChangeWait).ConfigureAwait(false));
		}
	}

	/// <summary>A watch that names no instance is told of every instance of the hub.</summary>
	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task WatchAsync_WithoutAnInstance_SignalsEveryInstance()
	{
		IWorkflowChangeFeed feed = RequireChangeFeed();
		string firstInstanceId = NewInstanceId();
		string secondInstanceId = NewInstanceId();

		ChangeWatch watch = await ChangeWatch.StartAsync(feed, new WorkflowChangeFilter()).ConfigureAwait(false);
		await using (watch.ConfigureAwait(false))
		{
			(_, string firstExecutionId, _) = await CreateInstanceAsync(firstInstanceId).ConfigureAwait(false);
			(_, string secondExecutionId, _) = await CreateInstanceAsync(secondInstanceId).ConfigureAwait(false);

			AssertChange(await watch.NextAsync().ConfigureAwait(false), firstInstanceId, firstExecutionId, WorkflowChangeKind.Created);
			AssertChange(await watch.NextAsync().ConfigureAwait(false), secondInstanceId, secondExecutionId, WorkflowChangeKind.Created);
		}
	}

	/// <summary>Two watches of one instance are each told of its change.</summary>
	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task WatchAsync_WithTwoWatchers_SignalsBothOfThem()
	{
		IWorkflowChangeFeed feed = RequireChangeFeed();
		string instanceId = NewInstanceId();
		WorkflowChangeFilter filter = new() { InstanceId = instanceId };

		ChangeWatch first = await ChangeWatch.StartAsync(feed, filter).ConfigureAwait(false);
		await using (first.ConfigureAwait(false))
		{
			ChangeWatch second = await ChangeWatch.StartAsync(feed, filter).ConfigureAwait(false);
			await using (second.ConfigureAwait(false))
			{
				(_, string executionId, _) = await CreateInstanceAsync(instanceId).ConfigureAwait(false);

				AssertChange(await first.NextAsync().ConfigureAwait(false), instanceId, executionId, WorkflowChangeKind.Created);
				AssertChange(await second.NextAsync().ConfigureAwait(false), instanceId, executionId, WorkflowChangeKind.Created);
			}
		}
	}

	/// <summary>Canceling the token ends the enumeration with an <see cref="OperationCanceledException"/>.</summary>
	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task WatchAsync_WhenTheTokenIsCanceled_EndsTheEnumeration()
	{
		IWorkflowChangeFeed feed = RequireChangeFeed();
		using CancellationTokenSource cancellation = CancellationTokenSource.CreateLinkedTokenSource(TestContext.Current.CancellationToken);
		IAsyncEnumerator<WorkflowChange> enumerator = feed.WatchAsync(new WorkflowChangeFilter(), cancellation.Token).GetAsyncEnumerator(cancellation.Token);
		await using (enumerator.ConfigureAwait(false))
		{
			Assert.True(await enumerator.MoveNextAsync().ConfigureAwait(false));
			Assert.Equal(WorkflowChangeKind.ResyncRequired, enumerator.Current.Kind);

			Task<bool> waiting = enumerator.MoveNextAsync().AsTask();
			await cancellation.CancelAsync().ConfigureAwait(false);

			await Assert.ThrowsAnyAsync<OperationCanceledException>(() => waiting.WaitAsync(_changeWait)).ConfigureAwait(false);
		}
	}

	/// <summary>A store that stops ends the enumeration, without an error.</summary>
	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task WatchAsync_WhenTheStoreStops_EndsTheEnumeration()
	{
		IWorkflowChangeFeed feed = RequireChangeFeed();

		ChangeWatch watch = await ChangeWatch.StartAsync(feed, new WorkflowChangeFilter()).ConfigureAwait(false);
		await using (watch.ConfigureAwait(false))
		{
			await Store.StopAsync(isForced: true, TestContext.Current.CancellationToken).ConfigureAwait(false);

			await watch.WaitForEndAsync().ConfigureAwait(false);
		}
	}

	/// <summary>A feed whose source of signals was lost and came back says so, and signals again afterwards.</summary>
	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task WatchAsync_AfterTheSourceWasDropped_SignalsResyncRequired_AndThenSignalsAgain()
	{
		IWorkflowChangeFeed feed = RequireChangeFeed();
		string instanceId = NewInstanceId();

		ChangeWatch watch = await ChangeWatch.StartAsync(feed, new WorkflowChangeFilter { InstanceId = instanceId }).ConfigureAwait(false);
		await using (watch.ConfigureAwait(false))
		{
			bool dropped = await TryDropChangeListenerAsync(TestContext.Current.CancellationToken).ConfigureAwait(false);
			Assert.SkipUnless(dropped, "The provider's test project cannot drop the change feed's source of signals.");

			WorkflowChange resync = await watch.NextAsync(_reconnectWait).ConfigureAwait(false);
			Assert.Equal(WorkflowChangeKind.ResyncRequired, resync.Kind);

			// Once told, the watch listens again: a change after it is signalled.
			(_, string executionId, _) = await CreateInstanceAsync(instanceId).ConfigureAwait(false);
			AssertChange(await watch.NextAsync().ConfigureAwait(false), instanceId, executionId, WorkflowChangeKind.Created);
		}
	}

	/// <summary>Gets the store's change feed facet, or skips the test for a store without one.</summary>
	private IWorkflowChangeFeed RequireChangeFeed()
	{
		Assert.SkipWhen(Store is not IWorkflowChangeFeed, "The store does not implement IWorkflowChangeFeed.");
		return (IWorkflowChangeFeed)Store;
	}

	private static void AssertChange(WorkflowChange actual, string instanceId, string executionId, WorkflowChangeKind kind)
		=> Assert.Equal(new WorkflowChange { InstanceId = instanceId, ExecutionId = executionId, Kind = kind }, actual);

	/// <summary>Sends one message to an instance, carrying the record that creates it if it does not exist.</summary>
	private Task SendBootstrappingMessageAsync(string targetInstanceId, string targetExecutionId)
		=> Store.SendMessagesAsync(
			[
				new WorkflowOutboundMessage
				{
					TargetInstanceId = targetInstanceId,
					Payload = """{"eventType":"ExecutionStarted"}""",
					TargetInstanceBootstrap = new WorkflowInstanceBootstrap
					{
						ExecutionId = targetExecutionId,
						ExecutionCreatedAt = DateTime.UtcNow,
						Name = "ConformanceTestWorkflow",
						Version = "1.0",
					},
				},
			],
			TestContext.Current.CancellationToken);

	/// <summary>
	/// One watch of the store's change feed, read into a buffer by a task of its own so that a test can wait for the next
	/// signal, or for none, with a time limit.
	/// </summary>
	private sealed class ChangeWatch : IAsyncDisposable
	{
		private readonly CancellationTokenSource _cancellation;
		private readonly Channel<WorkflowChange> _received = Channel.CreateUnbounded<WorkflowChange>();
		private readonly Task _pump;

		private ChangeWatch(IWorkflowChangeFeed feed, WorkflowChangeFilter filter)
		{
			_cancellation = CancellationTokenSource.CreateLinkedTokenSource(TestContext.Current.CancellationToken);
			_pump = PumpAsync(feed, filter, _cancellation.Token);
		}

		/// <summary>Starts a watch and waits until it is live, which is when its first item, <see cref="WorkflowChangeKind.ResyncRequired"/>, arrives.</summary>
		internal static async Task<ChangeWatch> StartAsync(IWorkflowChangeFeed feed, WorkflowChangeFilter filter)
		{
			ChangeWatch watch = new(feed, filter);
			WorkflowChange first = await watch.NextAsync().ConfigureAwait(false);
			Assert.Equal(WorkflowChangeKind.ResyncRequired, first.Kind);
			return watch;
		}

		/// <summary>Waits for the next signal and fails the test if none comes in time.</summary>
		internal async Task<WorkflowChange> NextAsync(TimeSpan? timeout = null)
		{
			WorkflowChange? change = await NextOrNullAsync(timeout ?? _changeWait).ConfigureAwait(false);
			Assert.NotNull(change);
			return change;
		}

		/// <summary>Waits for the next signal, or returns <see langword="null"/> when none comes in time.</summary>
		internal async Task<WorkflowChange?> NextOrNullAsync(TimeSpan timeout)
		{
			using CancellationTokenSource timeoutCancellation = CancellationTokenSource.CreateLinkedTokenSource(TestContext.Current.CancellationToken);
			timeoutCancellation.CancelAfter(timeout);
			try
			{
				return await _received.Reader.ReadAsync(timeoutCancellation.Token).ConfigureAwait(false);
			}
			catch (OperationCanceledException) when (!TestContext.Current.CancellationToken.IsCancellationRequested)
			{
				return null;
			}
		}

		/// <summary>Waits for the enumeration to end by itself, and fails the test if it ends with an error or does not end.</summary>
		internal async Task WaitForEndAsync() => await _pump.WaitAsync(_changeWait).ConfigureAwait(false);

		public async ValueTask DisposeAsync()
		{
			await _cancellation.CancelAsync().ConfigureAwait(false);
			await _pump.ConfigureAwait(false);
			_cancellation.Dispose();
		}

		private async Task PumpAsync(IWorkflowChangeFeed feed, WorkflowChangeFilter filter, CancellationToken cancellationToken)
		{
			try
			{
				await foreach (WorkflowChange change in feed.WatchAsync(filter, cancellationToken).ConfigureAwait(false))
				{
					await _received.Writer.WriteAsync(change, CancellationToken.None).ConfigureAwait(false);
				}

				_ = _received.Writer.TryComplete();
			}
			catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
			{
				_ = _received.Writer.TryComplete();
			}
		}
	}
}
