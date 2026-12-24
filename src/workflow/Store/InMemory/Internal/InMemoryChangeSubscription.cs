// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Diagnostics.CodeAnalysis;

namespace GoldBull.Workflow.Store.Internal;

/// <summary>
/// The buffer of one watch of the change feed. Writers fill it without ever waiting and one reader empties it. It
/// behaves as the buffer of a watch of the PostgreSQL store does.
/// </summary>
/// <remarks>
/// A signal the filter does not want is left out as it arrives, so it takes no room. A signal equal to one that still
/// waits is dropped, because the reader reads the instance after it takes the waiting one. A signal that finds the
/// buffer full empties it and puts <see cref="WorkflowChange.Resync"/> in front of itself, which tells a reader that
/// fell behind to read everything again. <see cref="WaitToReadAsync"/> and <see cref="TryRead"/> are for one reader.
/// </remarks>
/// <param name="filter">Which signals the watch wants.</param>
/// <param name="capacity">The most signals the buffer holds, and at least two.</param>
internal sealed class InMemoryChangeSubscription(WorkflowChangeFilter filter, int capacity)
{
	private readonly Lock _gate = new();
	private readonly Queue<WorkflowChange> _queue = new();
	private readonly HashSet<WorkflowChange> _queued = [];
	private TaskCompletionSource? _wake;
	private bool _completed;

	/// <summary>Puts a signal in the buffer if the watch wants it.</summary>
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

			if (_queue.Count >= capacity)
			{
				_queue.Clear();
				_queued.Clear();
				Enqueue(WorkflowChange.Resync);
			}

			Enqueue(change);
			wake = _wake;
			_wake = null;
		}

		wake?.TrySetResult();
	}

	/// <summary>Ends the watch. What the buffer holds can still be read.</summary>
	internal void Complete()
	{
		TaskCompletionSource? wake;
		lock (_gate)
		{
			_completed = true;
			wake = _wake;
			_wake = null;
		}

		wake?.TrySetResult();
	}

	/// <summary>Waits until a signal can be read.</summary>
	/// <param name="cancellationToken">A token to observe while waiting.</param>
	/// <returns><see langword="true"/> when a signal can be read; <see langword="false"/> when the buffer is empty and the watch has ended.</returns>
	/// <exception cref="OperationCanceledException"><paramref name="cancellationToken"/> was canceled.</exception>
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
					return false;
				}

				// A waiter must not resume on the thread that offers, which holds the lock of the database.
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
				_queued.Remove(change);
				return true;
			}
		}

		return false;
	}

	private void Enqueue(WorkflowChange change)
	{
		_queue.Enqueue(change);
		_queued.Add(change);
	}
}
