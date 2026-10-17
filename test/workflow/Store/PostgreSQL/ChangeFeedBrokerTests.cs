// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using GoldBull.Workflow.Store.Internal;

namespace GoldBull.Workflow.Store;

/// <summary>
/// Proves the change feed's fan-out without a database: one listener shared by every watcher, a first item that marks the
/// moment a watch is live, filtering per watcher, a resync after the listener's connection comes back, and a slow
/// watcher that costs the others nothing.
/// </summary>
[SuppressMessage("Maintainability", "CA1515:Consider making public types internal",
	Justification = "xUnit test class; must be public for test discovery.")]
public sealed class ChangeFeedBrokerTests
{
	private static readonly TimeSpan _wait = TimeSpan.FromSeconds(10);

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task Watch_BeforeTheListenerConnects_StartsWithAResyncOnceItDoes()
	{
		FakeChangeListener listener = new();
		ChangeFeedBroker broker = new(listener);
		await using (broker)
		{
			await using IAsyncEnumerator<WorkflowChange> watch = broker.Watch(new WorkflowChangeFilter(), TestContext.Current.CancellationToken).GetAsyncEnumerator(TestContext.Current.CancellationToken);
			Task<bool> first = watch.MoveNextAsync().AsTask();
			await listener.WaitForStartAsync();
			Assert.False(first.IsCompleted);

			listener.Raise(Connected());

			Assert.True(await first.WaitAsync(_wait, TestContext.Current.CancellationToken));
			Assert.Equal(WorkflowChange.Resync, watch.Current);
		}
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task Watch_AfterTheListenerConnected_StartsWithAResyncAtOnce()
	{
		FakeChangeListener listener = new();
		ChangeFeedBroker broker = new(listener);
		await using (broker)
		{
			await using IAsyncEnumerator<WorkflowChange> early = broker.Watch(new WorkflowChangeFilter(), TestContext.Current.CancellationToken).GetAsyncEnumerator(TestContext.Current.CancellationToken);
			Task<bool> earlyFirst = early.MoveNextAsync().AsTask();
			await listener.WaitForStartAsync();
			listener.Raise(Connected());
			Assert.True(await earlyFirst.WaitAsync(_wait, TestContext.Current.CancellationToken));

			await using IAsyncEnumerator<WorkflowChange> late = broker.Watch(new WorkflowChangeFilter(), TestContext.Current.CancellationToken).GetAsyncEnumerator(TestContext.Current.CancellationToken);

			Assert.True(await late.MoveNextAsync().AsTask().WaitAsync(_wait, TestContext.Current.CancellationToken));
			Assert.Equal(WorkflowChange.Resync, late.Current);
		}
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task Watch_WithSeveralWatchers_StartsTheListenerOnce()
	{
		FakeChangeListener listener = new();
		ChangeFeedBroker broker = new(listener);
		await using (broker)
		{
			await using IAsyncEnumerator<WorkflowChange> first = Start(broker, new WorkflowChangeFilter());
			Task<bool> firstPending = first.MoveNextAsync().AsTask();
			await using IAsyncEnumerator<WorkflowChange> second = Start(broker, new WorkflowChangeFilter());
			Task<bool> secondPending = second.MoveNextAsync().AsTask();
			await listener.WaitForStartAsync();

			listener.Raise(Connected());
			await Task.WhenAll(firstPending, secondPending).WaitAsync(_wait, TestContext.Current.CancellationToken);

			Assert.Equal(1, listener.Starts);
			Assert.Equal(2, broker.WatcherCount);
		}
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task Watch_WithoutAWatcher_NeverStartsTheListener()
	{
		FakeChangeListener listener = new();
		ChangeFeedBroker broker = new(listener);
		await using (broker)
		{
			// Asking for a watch starts nothing until it is enumerated.
			_ = broker.Watch(new WorkflowChangeFilter(), TestContext.Current.CancellationToken);
			await Task.Delay(50, TestContext.Current.CancellationToken);

			Assert.Equal(0, listener.Starts);
		}
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task Notification_IsDeliveredToEveryWatcherWhoseFilterWantsIt()
	{
		FakeChangeListener listener = new();
		ChangeFeedBroker broker = new(listener);
		await using (broker)
		{
			IAsyncEnumerator<WorkflowChange> watchesA = await StartLiveAsync(broker, listener, new WorkflowChangeFilter { InstanceId = "a" }).ConfigureAwait(true);
			await using (watchesA.ConfigureAwait(false))
			{
				IAsyncEnumerator<WorkflowChange> watchesB = await StartLiveAsync(broker, listener, new WorkflowChangeFilter { InstanceId = "b" }).ConfigureAwait(true);
				await using (watchesB.ConfigureAwait(false))
				{
					IAsyncEnumerator<WorkflowChange> watchesAll = await StartLiveAsync(broker, listener, new WorkflowChangeFilter()).ConfigureAwait(true);
					await using (watchesAll.ConfigureAwait(false))
					{
						listener.Raise(Notification("a", "Checkpointed"));
						listener.Raise(Notification("b", "StepClaimed"));

						Assert.Equal(Change("a", WorkflowChangeKind.Checkpointed), await NextAsync(watchesA));
						Assert.Equal(Change("b", WorkflowChangeKind.StepClaimed), await NextAsync(watchesB));
						Assert.Equal(Change("a", WorkflowChangeKind.Checkpointed), await NextAsync(watchesAll));
						Assert.Equal(Change("b", WorkflowChangeKind.StepClaimed), await NextAsync(watchesAll));
					}
				}
			}
		}
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task Notification_ForAnotherInstance_IsNotSeenByAWatcherOfOne()
	{
		FakeChangeListener listener = new();
		ChangeFeedBroker broker = new(listener);
		await using (broker)
		{
			IAsyncEnumerator<WorkflowChange> watch = await StartLiveAsync(broker, listener, new WorkflowChangeFilter { InstanceId = "a" }).ConfigureAwait(true);
			await using (watch.ConfigureAwait(false))
			{
				listener.Raise(Notification("other", "Created"));
				listener.Raise(Notification("a", "Created"));

				// The other instance's signal would have come first.
				Assert.Equal(Change("a", WorkflowChangeKind.Created), await NextAsync(watch));
			}
		}
	}

	[Theory]
	[InlineData("not json")]
	[InlineData("""{"instanceId":"a","executionId":"e","kind":"SomethingNewer"}""")]
	[InlineData(null)]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task Notification_ThatCannotBeRead_BecomesAResyncForEveryWatcher(string? payload)
	{
		FakeChangeListener listener = new();
		ChangeFeedBroker broker = new(listener);
		await using (broker)
		{
			IAsyncEnumerator<WorkflowChange> watch = await StartLiveAsync(broker, listener, new WorkflowChangeFilter { InstanceId = "a" }).ConfigureAwait(true);
			await using (watch.ConfigureAwait(false))
			{
				listener.Raise(new ChangeListenerEvent(ChangeListenerEventKind.Notification, payload));

				Assert.Equal(WorkflowChange.Resync, await NextAsync(watch));
			}
		}
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task Lost_ThenConnected_SendsEveryWatcherAResync_ButLostAloneSendsNone()
	{
		FakeChangeListener listener = new();
		ChangeFeedBroker broker = new(listener);
		await using (broker)
		{
			IAsyncEnumerator<WorkflowChange> watch = await StartLiveAsync(broker, listener, new WorkflowChangeFilter { InstanceId = "a" }).ConfigureAwait(true);
			await using (watch.ConfigureAwait(false))
			{
				listener.Raise(new ChangeListenerEvent(ChangeListenerEventKind.Lost));
				listener.Raise(Notification("a", "Created"));
				Assert.Equal(Change("a", WorkflowChangeKind.Created), await NextAsync(watch));

				// Nothing was sent when the connection was lost: a read then would have found nothing new.
				Task<bool> pending = watch.MoveNextAsync().AsTask();
				await Task.Delay(50, TestContext.Current.CancellationToken);
				Assert.False(pending.IsCompleted);

				listener.Raise(Connected());

				Assert.True(await pending.WaitAsync(_wait, TestContext.Current.CancellationToken));
				Assert.Equal(WorkflowChange.Resync, watch.Current);
			}
		}
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task Watch_WhileTheConnectionIsDown_GetsItsResyncOnlyWhenItIsBack()
	{
		FakeChangeListener listener = new();
		ChangeFeedBroker broker = new(listener);
		await using (broker)
		{
			IAsyncEnumerator<WorkflowChange> first = await StartLiveAsync(broker, listener, new WorkflowChangeFilter()).ConfigureAwait(true);
			await using (first.ConfigureAwait(false))
			{
				listener.Raise(new ChangeListenerEvent(ChangeListenerEventKind.Lost));

				await using IAsyncEnumerator<WorkflowChange> second = Start(broker, new WorkflowChangeFilter());
				Task<bool> secondFirst = second.MoveNextAsync().AsTask();
				await Task.Delay(50, TestContext.Current.CancellationToken);
				Assert.False(secondFirst.IsCompleted);

				listener.Raise(Connected());

				Assert.True(await secondFirst.WaitAsync(_wait, TestContext.Current.CancellationToken));
				Assert.Equal(WorkflowChange.Resync, second.Current);
				Assert.Equal(WorkflowChange.Resync, await NextAsync(first));
			}
		}
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task SlowWatcher_IsToldToReadAgain_WithoutHoldingUpTheOthers()
	{
		FakeChangeListener listener = new();
		ChangeFeedBroker broker = new(listener, bufferSize: 4);
		await using (broker)
		{
			IAsyncEnumerator<WorkflowChange> slow = await StartLiveAsync(broker, listener, new WorkflowChangeFilter()).ConfigureAwait(true);
			await using (slow.ConfigureAwait(false))
			{
				IAsyncEnumerator<WorkflowChange> fast = await StartLiveAsync(broker, listener, new WorkflowChangeFilter()).ConfigureAwait(true);
				await using (fast.ConfigureAwait(false))
				{
					// The fast watcher takes each signal before the next arrives; the slow one takes none. The listener's callback
					// returns every time, which a watcher that held it up would prevent.
					for (int i = 0; i < 20; i++)
					{
						listener.Raise(Notification($"i{i}", "Checkpointed"));
						Assert.Equal(Change($"i{i}", WorkflowChangeKind.Checkpointed), await NextAsync(fast));
					}

					// Four fit, the fifth emptied the buffer behind a resync, and so on to the last, which is kept.
					List<WorkflowChange> read = [];
					while (read.Count == 0 || read[^1].InstanceId != "i19")
					{
						read.Add(await NextAsync(slow));
					}

					Assert.Equal(WorkflowChange.Resync, read[0]);
					Assert.Equal(Change("i19", WorkflowChangeKind.Checkpointed), read[^1]);
					Assert.True(read.Count <= 4);
				}
			}
		}
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task Cancel_EndsTheEnumerationWithACancellationAndReleasesTheWatcher()
	{
		FakeChangeListener listener = new();
		ChangeFeedBroker broker = new(listener);
		await using (broker)
		{
			using CancellationTokenSource cancellation = CancellationTokenSource.CreateLinkedTokenSource(TestContext.Current.CancellationToken);
			await using IAsyncEnumerator<WorkflowChange> watch = broker.Watch(new WorkflowChangeFilter(), cancellation.Token).GetAsyncEnumerator(cancellation.Token);
			Task<bool> first = watch.MoveNextAsync().AsTask();
			await listener.WaitForStartAsync();
			listener.Raise(Connected());
			Assert.True(await first.WaitAsync(_wait, TestContext.Current.CancellationToken));
			Assert.Equal(1, broker.WatcherCount);

			Task<bool> pending = watch.MoveNextAsync().AsTask();
			await cancellation.CancelAsync();

			await Assert.ThrowsAnyAsync<OperationCanceledException>(() => pending.WaitAsync(_wait, TestContext.Current.CancellationToken));
			Assert.Equal(0, broker.WatcherCount);
		}
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task Stop_EndsEveryWatchNormally_AndAWatchAfterwardsStartsTheListenerAgain()
	{
		FakeChangeListener listener = new();
		ChangeFeedBroker broker = new(listener);
		await using (broker)
		{
			IAsyncEnumerator<WorkflowChange> watch = await StartLiveAsync(broker, listener, new WorkflowChangeFilter()).ConfigureAwait(true);
			await using (watch.ConfigureAwait(false))
			{
				Task<bool> pending = watch.MoveNextAsync().AsTask();

				await broker.StopAsync();

				Assert.False(await pending.WaitAsync(_wait, TestContext.Current.CancellationToken));
				Assert.True(listener.WasCanceled);
				Assert.Equal(0, broker.WatcherCount);

				await using IAsyncEnumerator<WorkflowChange> again = Start(broker, new WorkflowChangeFilter());
				Task<bool> againFirst = again.MoveNextAsync().AsTask();
				await listener.WaitForStartAsync(expectedStarts: 2);
				listener.Raise(Connected());

				Assert.True(await againFirst.WaitAsync(_wait, TestContext.Current.CancellationToken));
				Assert.Equal(2, listener.Starts);
			}
		}
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task ListenerThatFails_EndsEveryWatchWithItsException()
	{
		FakeChangeListener listener = new();
		ChangeFeedBroker broker = new(listener);
		await using (broker)
		{
			IAsyncEnumerator<WorkflowChange> watch = await StartLiveAsync(broker, listener, new WorkflowChangeFilter()).ConfigureAwait(true);
			await using (watch.ConfigureAwait(false))
			{
				Task<bool> pending = watch.MoveNextAsync().AsTask();
				InvalidOperationException failure = new("the listener broke");

				listener.Fail(failure);

				InvalidOperationException thrown = await Assert.ThrowsAsync<InvalidOperationException>(() => pending.WaitAsync(_wait, TestContext.Current.CancellationToken));
				Assert.Same(failure, thrown);
			}
		}
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task ListenerThatReturns_EndsEveryWatchNormally()
	{
		FakeChangeListener listener = new();
		ChangeFeedBroker broker = new(listener);
		await using (broker)
		{
			IAsyncEnumerator<WorkflowChange> watch = await StartLiveAsync(broker, listener, new WorkflowChangeFilter()).ConfigureAwait(true);
			await using (watch.ConfigureAwait(false))
			{
				Task<bool> pending = watch.MoveNextAsync().AsTask();

				listener.Return();

				Assert.False(await pending.WaitAsync(_wait, TestContext.Current.CancellationToken));
			}
		}
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task Watch_AfterDisposal_Throws()
	{
		ChangeFeedBroker broker = new(new FakeChangeListener());
		await broker.DisposeAsync();

		Assert.Throws<ObjectDisposedException>(() => broker.Watch(new WorkflowChangeFilter(), TestContext.Current.CancellationToken));
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task Watch_WithoutAFilter_Throws()
	{
		ChangeFeedBroker broker = new(new FakeChangeListener());
		await using (broker)
		{
			Assert.Throws<ArgumentNullException>(() => broker.Watch(null!, TestContext.Current.CancellationToken));
		}
	}

	private static IAsyncEnumerator<WorkflowChange> Start(ChangeFeedBroker broker, WorkflowChangeFilter filter)
		=> broker.Watch(filter, TestContext.Current.CancellationToken).GetAsyncEnumerator(TestContext.Current.CancellationToken);

	/// <summary>Registers a watcher, connects the listener and takes the watcher's first item, so that it is live.</summary>
	private static async Task<IAsyncEnumerator<WorkflowChange>> StartLiveAsync(ChangeFeedBroker broker, FakeChangeListener listener, WorkflowChangeFilter filter)
	{
		IAsyncEnumerator<WorkflowChange> watch = Start(broker, filter);
		Task<bool> first = watch.MoveNextAsync().AsTask();
		await listener.WaitForStartAsync().ConfigureAwait(false);
		if (!listener.IsConnected)
		{
			listener.Raise(Connected());
		}

		Assert.True(await first.WaitAsync(_wait, TestContext.Current.CancellationToken).ConfigureAwait(false));
		Assert.Equal(WorkflowChange.Resync, watch.Current);
		return watch;
	}

	private static async Task<WorkflowChange> NextAsync(IAsyncEnumerator<WorkflowChange> watch)
	{
		Assert.True(await watch.MoveNextAsync().AsTask().WaitAsync(_wait, TestContext.Current.CancellationToken).ConfigureAwait(false));
		return watch.Current;
	}

	private static ChangeListenerEvent Connected() => new(ChangeListenerEventKind.Connected);

	private static ChangeListenerEvent Notification(string instanceId, string kind)
		=> new(ChangeListenerEventKind.Notification, $$"""{"instanceId":"{{instanceId}}","executionId":"{{instanceId}}-execution","kind":"{{kind}}"}""");

	private static WorkflowChange Change(string instanceId, WorkflowChangeKind kind)
		=> new() { InstanceId = instanceId, ExecutionId = $"{instanceId}-execution", Kind = kind };

	/// <summary>A listener that does what a test says, when it says it.</summary>
	private sealed class FakeChangeListener : IChangeListener
	{
		private readonly Lock _gate = new();
		private Action<ChangeListenerEvent>? _onEvent;
		private TaskCompletionSource _run = new(TaskCreationOptions.RunContinuationsAsynchronously);
		private TaskCompletionSource _started = new(TaskCreationOptions.RunContinuationsAsynchronously);
		private int _starts;

		internal int Starts => Volatile.Read(ref _starts);

		internal bool WasCanceled { get; private set; }

		internal bool IsConnected { get; private set; }

		public Task ListenAsync(Action<ChangeListenerEvent> onEvent, CancellationToken cancellationToken)
		{
			TaskCompletionSource run;
			lock (_gate)
			{
				_onEvent = onEvent;
				IsConnected = false;
				_run = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
				run = _run;
				_ = Interlocked.Increment(ref _starts);
				_started.TrySetResult();
			}

			_ = cancellationToken.Register(() =>
			{
				WasCanceled = true;
				_ = run.TrySetCanceled(cancellationToken);
			});

			return run.Task;
		}

		internal async Task WaitForStartAsync(int expectedStarts = 1)
		{
			while (Starts < expectedStarts)
			{
				TaskCompletionSource started;
				lock (_gate)
				{
					if (_starts >= expectedStarts)
					{
						return;
					}

					_started = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
					started = _started;
				}

				await started.Task.WaitAsync(_wait, TestContext.Current.CancellationToken).ConfigureAwait(false);
			}
		}

		internal void Raise(ChangeListenerEvent listenerEvent)
		{
			if (listenerEvent.Kind == ChangeListenerEventKind.Connected)
			{
				IsConnected = true;
			}
			else if (listenerEvent.Kind == ChangeListenerEventKind.Lost)
			{
				IsConnected = false;
			}

			_onEvent!(listenerEvent);
		}

		internal void Fail(Exception exception) => _run.TrySetException(exception);

		internal void Return() => _run.TrySetResult();
	}
}
