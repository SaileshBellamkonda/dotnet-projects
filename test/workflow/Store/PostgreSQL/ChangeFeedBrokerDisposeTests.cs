// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using GoldBull.Workflow.Store.Internal;

namespace GoldBull.Workflow.Store;

/// <summary>
/// Proves disposing the change feed broker from several callers at once stops its listener once and ends the broker.
/// </summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class ChangeFeedBrokerDisposeTests
{
	private static readonly TimeSpan _wait = TimeSpan.FromSeconds(10);

	/// <summary>Verifies that concurrent disposals cancel the listener once and that no watch can begin afterwards.</summary>
	[Fact]
	public async Task DisposeAsync_FromTwoCallersAtOnce_StopsOnceAndRefusesLaterWatches()
	{
		CancellationToken cancellationToken = TestContext.Current.CancellationToken;
		CountingChangeListener listener = new();
		ChangeFeedBroker broker = new(listener);
		await using (broker.ConfigureAwait(true))
		{
			await using IAsyncEnumerator<WorkflowChange> watch = broker.Watch(new WorkflowChangeFilter(), cancellationToken).GetAsyncEnumerator(cancellationToken);
			Task<bool> pending = watch.MoveNextAsync().AsTask();
			await listener.Started.WaitAsync(_wait, cancellationToken).ConfigureAwait(true);

			using Barrier barrier = new(2);
			await Task.WhenAll(
				Task.Run(DisposeTogetherAsync, cancellationToken),
				Task.Run(DisposeTogetherAsync, cancellationToken)).WaitAsync(_wait, cancellationToken).ConfigureAwait(true);

			Assert.Equal(1, listener.Cancellations);
			Assert.False(await pending.WaitAsync(_wait, cancellationToken).ConfigureAwait(true));
			Assert.Throws<ObjectDisposedException>(() => broker.Watch(new WorkflowChangeFilter(), cancellationToken));

			async Task DisposeTogetherAsync()
			{
				barrier.SignalAndWait(_wait, cancellationToken);
				await broker.DisposeAsync().ConfigureAwait(false);
			}
		}
	}

	private sealed class CountingChangeListener : IChangeListener
	{
		private readonly TaskCompletionSource _started = new(TaskCreationOptions.RunContinuationsAsynchronously);
		private int _cancellations;

		internal Task Started => _started.Task;

		internal int Cancellations => Volatile.Read(ref _cancellations);

		public async Task ListenAsync(Action<ChangeListenerEvent> onEvent, CancellationToken cancellationToken)
		{
			_started.TrySetResult();
			try
			{
				await Task.Delay(Timeout.InfiniteTimeSpan, cancellationToken).ConfigureAwait(false);
			}
			finally
			{
				_ = Interlocked.Increment(ref _cancellations);
			}
		}
	}
}
