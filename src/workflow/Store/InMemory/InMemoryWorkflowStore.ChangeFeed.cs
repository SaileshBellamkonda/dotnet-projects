// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Runtime.CompilerServices;

using GoldBull.Workflow.Store.Internal;

namespace GoldBull.Workflow.Store;

/// <content>The change feed.</content>
internal sealed partial class InMemoryWorkflowStore : IWorkflowChangeFeed, IAsyncDisposable
{
	/// <summary>The most signals the buffer of one watch holds, as for a watch of the PostgreSQL store.</summary>
	private const int WATCH_BUFFER_SIZE = 256;

	// The watches this store serves, which end when it stops. Guarded by the lock of the database.
	private readonly HashSet<InMemoryChangeSubscription> _watches = [];
	private bool _disposed;

	/// <inheritdoc />
	/// <remarks>A watch is told of the changes that every store on the same data and hub makes.</remarks>
	/// <exception cref="ArgumentNullException"><paramref name="filter"/> is <see langword="null"/>.</exception>
	/// <exception cref="ArgumentException">The instance id of <paramref name="filter"/> is empty, or white space.</exception>
	/// <exception cref="ObjectDisposedException">The store was disposed.</exception>
	public IAsyncEnumerable<WorkflowChange> WatchAsync(WorkflowChangeFilter filter, CancellationToken cancellationToken = default)
	{
		ArgumentNullException.ThrowIfNull(filter);
		if (filter.InstanceId is not null)
		{
			ArgumentException.ThrowIfNullOrWhiteSpace(filter.InstanceId, nameof(filter));
		}

		ObjectDisposedException.ThrowIf(_disposed, this);

		return WatchCoreAsync(filter, cancellationToken);
	}

	/// <summary>Ends every watch of the store. The data stays with its database.</summary>
	/// <returns>A completed task.</returns>
	public ValueTask DisposeAsync()
	{
		lock (_database.Gate)
		{
			_disposed = true;
			EndWatches();
		}

		return ValueTask.CompletedTask;
	}

	private async IAsyncEnumerable<WorkflowChange> WatchCoreAsync(WorkflowChangeFilter filter, [EnumeratorCancellation] CancellationToken cancellationToken)
	{
		InMemoryChangeSubscription watch = new(filter, WATCH_BUFFER_SIZE);
		lock (_database.Gate)
		{
			ObjectDisposedException.ThrowIf(_disposed, this);
			_watches.Add(watch);
			_database.GetWatches(HubName).Add(watch);

			// Writes signal under this lock, so every change after this first item is signalled.
			watch.Offer(WorkflowChange.Resync);
		}

		try
		{
			while (await watch.WaitToReadAsync(cancellationToken).ConfigureAwait(false))
			{
				while (watch.TryRead(out WorkflowChange? change))
				{
					cancellationToken.ThrowIfCancellationRequested();
					yield return change;
				}
			}
		}
		finally
		{
			lock (_database.Gate)
			{
				_watches.Remove(watch);
				_database.GetWatches(HubName).Remove(watch);
			}
		}
	}

	/// <summary>Ends the watches this store serves. The caller holds the lock of the database.</summary>
	private void EndWatches()
	{
		List<InMemoryChangeSubscription> hubWatches = _database.GetWatches(HubName);
		foreach (InMemoryChangeSubscription watch in _watches)
		{
			hubWatches.Remove(watch);
			watch.Complete();
		}

		_watches.Clear();
	}

	/// <summary>Signals a change to every watch of the hub. The caller holds the lock of the database and has applied the change.</summary>
	private void Publish(WorkflowChange change)
	{
		foreach (InMemoryChangeSubscription watch in _database.GetWatches(HubName))
		{
			watch.Offer(change);
		}
	}

	/// <inheritdoc cref="Publish(WorkflowChange)" />
	private void Publish(WorkflowChangeKind kind, string instanceId, string executionId)
		=> Publish(new WorkflowChange { InstanceId = instanceId, ExecutionId = executionId, Kind = kind });
}
