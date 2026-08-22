// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Workflow.Store.Internal;

/// <summary>
/// One watcher's side of the change feed: a bounded buffer that the feed fills without ever waiting and one reader
/// empties.
/// </summary>
/// <remarks>
/// <para>
/// <strong>Filtered when offered, not when read</strong>, so that a busy hub does not fill the buffer of a watcher that
/// wants one instance with signals it will never see.
/// </para>
/// <para>
/// <strong>Coalescing.</strong> A signal equal to one still waiting is dropped: the reader takes the waiting one and
/// reads the instance afterwards, which covers a change committed before that read. When the buffer is full, it is
/// emptied and <see cref="WorkflowChange.Resync"/> is put in front of the newest signal, so a slow reader is told to read
/// everything again instead of being told each change late.
/// </para>
/// <para>
/// One reader only: <see cref="WaitToReadAsync"/> and <see cref="TryRead"/> are not safe to call from two threads at once.
/// </para>
/// </remarks>
/// <param name="filter">Which signals this watcher wants.</param>
/// <param name="capacity">The most signals the buffer holds, and at least two.</param>
internal sealed class ChangeFeedSubscription(WorkflowChangeFilter filter, int capacity)
{
	private readonly Lock _gate = new();
	private readonly Queue<WorkflowChange> _queue = new();
	private readonly HashSet<WorkflowChange> _queued = [];
	private readonly int _capacity = capacity >= 2 ? capacity : throw new ArgumentOutOfRangeException(nameof(capacity), capacity, "A buffer holds at least two signals: a resync and the newest change.");
	private TaskCompletionSource? _wake;
	private Exception? _error;
	private bool _completed;

	/// <summary>Gets the number of signals waiting to be read.</summary>
	internal int Pending
	{
		get
		{
			lock (_gate)
			{
				return _queue.Count;
			}
		}
	}

	/// <summary>Puts a signal in the buffer if the watcher wants it. Never waits, never throws.</summary>
	/// <param name="change">The signal.</param>
	internal void Offer(WorkflowChange change)
	{
		if (!filter.Matches(change))
		{
			return;
		}

		TaskCompletionSource? wake;
		lock (_gate)
		{
			if (_completed || _queued.Contains(change))
			{
				return;
			}

			if (_queue.Count >= _capacity)
			{
				_queue.Clear();
				_queued.Clear();
				Enqueue(WorkflowChange.Resync);
				if (change.Kind != WorkflowChangeKind.ResyncRequired)
				{
					Enqueue(change);
				}
			}
			else
			{
				Enqueue(change);
			}

			wake = _wake;
			_wake = null;
		}

		wake?.TrySetResult();
	}

	/// <summary>Ends the buffer: what it holds can still be read, and then the reader is told it is over.</summary>
	/// <param name="error">Why it ended, rethrown to the reader once the buffer is empty, or <see langword="null"/> for a normal end.</param>
	internal void Complete(Exception? error = null)
	{
		TaskCompletionSource? wake;
		lock (_gate)
		{
			if (_completed)
			{
				return;
			}

			_completed = true;
			_error = error;
			wake = _wake;
			_wake = null;
		}

		wake?.TrySetResult();
	}

	/// <summary>Waits until a signal can be read.</summary>
	/// <param name="cancellationToken">A token to observe while waiting.</param>
	/// <returns><see langword="true"/> when a signal can be read; <see langword="false"/> when the buffer is empty and has ended normally.</returns>
	/// <exception cref="OperationCanceledException"><paramref name="cancellationToken"/> was canceled.</exception>
	/// <remarks>Rethrows the error the buffer ended with, once it is empty.</remarks>
	internal async ValueTask<bool> WaitToReadAsync(CancellationToken cancellationToken)
	{
		while (true)
		{
			Task wait;
			lock (_gate)
			{
				if (_queue.Count > 0)
				{
					return true;
				}

				if (_completed)
				{
					if (_error is not null)
					{
						ExceptionDispatchInfo.Throw(_error);
					}

					return false;
				}

				_wake = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
				wait = _wake.Task;
			}

			await wait.WaitAsync(cancellationToken).ConfigureAwait(false);
		}
	}

	/// <summary>Takes the oldest signal, if there is one.</summary>
	/// <param name="change">The signal.</param>
	/// <returns><see langword="true"/> when a signal was taken.</returns>
	internal bool TryRead([NotNullWhen(true)] out WorkflowChange? change)
	{
		lock (_gate)
		{
			if (_queue.TryDequeue(out change))
			{
				_ = _queued.Remove(change);
				return true;
			}
		}

		return false;
	}

	private void Enqueue(WorkflowChange change)
	{
		_queue.Enqueue(change);
		_ = _queued.Add(change);
	}
}
