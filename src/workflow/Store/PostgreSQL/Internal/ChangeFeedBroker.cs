// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Workflow.Store.Internal;

/// <summary>
/// Shares one <see cref="IChangeListener"/> among every watcher of a hub: starts it with the first watch, hands each
/// notification to every watcher whose filter wants it, and tells them when the listener's connection came back.
/// </summary>
/// <remarks>
/// <para>
/// <strong>One connection, however many watchers.</strong> The listener is started by the first watch, and runs until the
/// broker is stopped, so that a host that never watches never holds the connection, and one that watches does not open a
/// connection per browser tab.
/// </para>
/// <para>
/// <strong>Nothing a watcher does can hold the listener up.</strong> A notification is offered to each watcher's own
/// bounded buffer (<see cref="ChangeFeedSubscription"/>), which never waits: a slow watcher is told to read again, and
/// the others and the connection never notice.
/// </para>
/// <para>
/// <strong>The first item of a watch.</strong> Every watch starts with <see cref="WorkflowChange.Resync"/>, put in its
/// buffer once the listener is connected, which is the moment from which every change is delivered. A watcher that reads
/// the instance when it arrives and applies what follows therefore has no gap, and a test can wait for it instead of for
/// a clock. A watch begun while the listener is not connected gets it when it connects.
/// </para>
/// <para>
/// <strong>After a lost connection.</strong> <see cref="ChangeListenerEventKind.Lost"/> only notes that notifications may
/// be missing. Every watcher is sent <see cref="WorkflowChange.Resync"/> when the listener connects again, which is the
/// first moment it is useful: sent when the connection dropped, a watcher would read at once and see nothing new.
/// </para>
/// </remarks>
/// <param name="listener">The source of notifications.</param>
/// <param name="bufferSize">How many signals each watcher's buffer holds, and at least two.</param>
internal sealed class ChangeFeedBroker(IChangeListener listener, int bufferSize = ChangeFeedBroker.DEFAULT_BUFFER_SIZE) : IAsyncDisposable
{
	/// <summary>How many signals a watcher's buffer holds when the host does not say.</summary>
	internal const int DEFAULT_BUFFER_SIZE = 256;

	private readonly Lock _gate = new();
	private readonly List<ChangeFeedSubscription> _subscriptions = [];
	private CancellationTokenSource? _listenCancellation;
	private Task? _listenTask;
	private bool _isListening;

	// Set once, by the disposal that stops the broker, and read outside the gate as well, hence the volatile reads
	private int _disposed;

	/// <summary>Gets the number of watchers that are registered.</summary>
	internal int WatcherCount
	{
		get
		{
			lock (_gate)
			{
				return _subscriptions.Count;
			}
		}
	}

	/// <summary>Watches the changes a filter selects.</summary>
	/// <param name="filter">Which changes to be told about.</param>
	/// <param name="cancellationToken">A token to observe while the watch runs.</param>
	/// <returns>A sequence that starts with <see cref="WorkflowChange.Resync"/> and then yields the changes as they are signalled.</returns>
	/// <exception cref="ArgumentNullException"><paramref name="filter"/> is <see langword="null"/>.</exception>
	/// <exception cref="ObjectDisposedException">The broker was disposed.</exception>
	/// <remarks>
	/// The watch is registered when enumeration starts, and released when it ends or is canceled. The sequence ends
	/// normally when the broker stops, and with the listener's exception if the listener fails.
	/// </remarks>
	internal IAsyncEnumerable<WorkflowChange> Watch(WorkflowChangeFilter filter, CancellationToken cancellationToken = default)
	{
		ArgumentNullException.ThrowIfNull(filter);
		ObjectDisposedException.ThrowIf(Volatile.Read(ref _disposed) != 0, this);

		return WatchCoreAsync(filter, cancellationToken);
	}

	/// <summary>Stops the listener and ends every watch normally. A later watch starts it again.</summary>
	/// <returns>A task that completes once the listener has stopped.</returns>
	internal async Task StopAsync()
	{
		CancellationTokenSource? cancellation;
		Task? task;
		ChangeFeedSubscription[] subscriptions;
		lock (_gate)
		{
			cancellation = _listenCancellation;
			task = _listenTask;
			_listenCancellation = null;
			_listenTask = null;
			_isListening = false;
			subscriptions = [.. _subscriptions];
			_subscriptions.Clear();
		}

		if (cancellation is not null)
		{
			await cancellation.CancelAsync().ConfigureAwait(false);
		}

		if (task is not null)
		{
			await task.ConfigureAwait(false);
		}

		cancellation?.Dispose();

		foreach (ChangeFeedSubscription subscription in subscriptions)
		{
			subscription.Complete();
		}
	}

	/// <inheritdoc />
	public async ValueTask DisposeAsync()
	{
		if (Interlocked.Exchange(ref _disposed, 1) != 0)
		{
			return;
		}

		await StopAsync().ConfigureAwait(false);
	}

	private async IAsyncEnumerable<WorkflowChange> WatchCoreAsync(WorkflowChangeFilter filter, [EnumeratorCancellation] CancellationToken cancellationToken)
	{
		ChangeFeedSubscription subscription = new(filter, bufferSize);
		Register(subscription);
		try
		{
			while (await subscription.WaitToReadAsync(cancellationToken).ConfigureAwait(false))
			{
				while (subscription.TryRead(out WorkflowChange? change))
				{
					yield return change;
				}
			}
		}
		finally
		{
			Unregister(subscription);
		}
	}

	/// <summary>Adds a watcher, starting the listener if it is not running, and gives it its first item if the listener is connected.</summary>
	/// <param name="subscription">The watcher.</param>
	/// <exception cref="ObjectDisposedException">The broker was disposed.</exception>
	private void Register(ChangeFeedSubscription subscription)
	{
		lock (_gate)
		{
			ObjectDisposedException.ThrowIf(Volatile.Read(ref _disposed) != 0, this);

			_subscriptions.Add(subscription);
			if (_listenTask is null)
			{
				CancellationTokenSource cancellation = new();
				CancellationToken stoppingToken = cancellation.Token;
				_listenCancellation = cancellation;
				_listenTask = Task.Run(() => RunListenerAsync(stoppingToken), CancellationToken.None);
			}

			// Registered and connected under one lock: a connection that is made after this lock is released reaches this
			// watcher through the broadcast, and one made before it is seen here, so the first item arrives exactly once.
			if (_isListening)
			{
				subscription.Offer(WorkflowChange.Resync);
			}
		}
	}

	private void Unregister(ChangeFeedSubscription subscription)
	{
		lock (_gate)
		{
			_ = _subscriptions.Remove(subscription);
		}

		subscription.Complete();
	}

	[SuppressMessage("Design", "CA1031:Do not catch general exception types",
		Justification = "Whatever stops the listener must end every watch with that exception rather than leave it waiting forever; the exception is rethrown to each watcher, not discarded.")]
	private async Task RunListenerAsync(CancellationToken cancellationToken)
	{
		try
		{
			await listener.ListenAsync(HandleEvent, cancellationToken).ConfigureAwait(false);
			if (!cancellationToken.IsCancellationRequested)
			{
				EndAll(error: null);
			}
		}
		catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
		{
			// Expected: the broker was stopped.
		}
		catch (Exception ex)
		{
			EndAll(ex);
		}
	}

	/// <summary>Ends every watch because the listener ended by itself, so that the next watch starts it again.</summary>
	/// <param name="error">The listener's exception, or <see langword="null"/> when it returned.</param>
	private void EndAll(Exception? error)
	{
		ChangeFeedSubscription[] subscriptions;
		lock (_gate)
		{
			_listenCancellation?.Dispose();
			_listenCancellation = null;
			_listenTask = null;
			_isListening = false;
			subscriptions = [.. _subscriptions];
			_subscriptions.Clear();
		}

		foreach (ChangeFeedSubscription subscription in subscriptions)
		{
			subscription.Complete(error);
		}
	}

	/// <summary>Handles one report of the listener. Never throws and never waits.</summary>
	/// <param name="listenerEvent">The report.</param>
	private void HandleEvent(ChangeListenerEvent listenerEvent)
	{
		switch (listenerEvent.Kind)
		{
			case ChangeListenerEventKind.Connected:
				lock (_gate)
				{
					_isListening = true;
					Publish(WorkflowChange.Resync);
				}

				break;
			case ChangeListenerEventKind.Lost:
				lock (_gate)
				{
					_isListening = false;
				}

				break;
			case ChangeListenerEventKind.Notification:
				// A notification that cannot be read names no instance, so the only honest signal is to read again.
				WorkflowChange change = ChangeNotifications.TryParse(listenerEvent.Payload) ?? WorkflowChange.Resync;
				lock (_gate)
				{
					Publish(change);
				}

				break;
			default:
				break;
		}
	}

	/// <summary>Offers a signal to every watcher. The caller holds <see cref="_gate"/>.</summary>
	/// <param name="change">The signal.</param>
	private void Publish(WorkflowChange change)
	{
		foreach (ChangeFeedSubscription subscription in _subscriptions)
		{
			subscription.Offer(change);
		}
	}
}
