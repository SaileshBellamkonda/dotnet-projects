// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Threading.Channels;

namespace GoldBull.Workflow.Api;

/// <summary>
/// A <see cref="FakeWorkflowStore"/> that also has a change feed a test drives by hand: every watch starts with
/// <see cref="WorkflowChangeKind.ResyncRequired"/>, as a provider's does, and then yields what <see cref="Emit"/> is given.
/// </summary>
/// <remarks>A type of its own so that the plain fake stays a store that cannot be followed.</remarks>
[SuppressMessage("Maintainability", "CA1515:Consider making public types internal",
	Justification = "Instantiated directly by test classes in this assembly; public for consistency with the other Fake* fixtures.")]
public sealed class FakeChangeFeedWorkflowStore : FakeWorkflowStore, IWorkflowChangeFeed
{
	private readonly Lock _lock = new();
	private readonly List<Watch> _watches = [];
	private Exception? _watchFailure;

	/// <summary>
	/// Gets or sets what every watch begun from now on fails with, as a feed whose connection is lost does, or
	/// <see langword="null"/> for a feed that works.
	/// </summary>
	public Exception? WatchFailure
	{
		get
		{
			lock (_lock)
			{
				return _watchFailure;
			}
		}

		set
		{
			lock (_lock)
			{
				_watchFailure = value;
			}
		}
	}

	/// <summary>Gets the filter of every watch begun, in order.</summary>
	public IReadOnlyList<WorkflowChangeFilter> Filters
	{
		get
		{
			lock (_lock)
			{
				return [.. _watches.Select(static watch => watch.Filter)];
			}
		}
	}

	/// <summary>Gets how many watches are enumerated and not yet disposed.</summary>
	public int ActiveWatches
	{
		get
		{
			lock (_lock)
			{
				return _watches.Count(static watch => watch.Started && !watch.Disposed.IsCompleted);
			}
		}
	}

	/// <summary>Gets a task that completes when the first watch's enumerator has been disposed.</summary>
	/// <remarks>Completes only if a watch was begun: ask once the stream is open.</remarks>
	public Task FirstWatchDisposed
	{
		get
		{
			lock (_lock)
			{
				return _watches[0].Disposed;
			}
		}
	}

	/// <summary>Hands a signal to every watch that is running.</summary>
	/// <param name="change">The signal.</param>
	public void Emit(WorkflowChange change)
	{
		ArgumentNullException.ThrowIfNull(change);

		lock (_lock)
		{
			foreach (Watch watch in _watches)
			{
				_ = watch.Signals.Writer.TryWrite(change);
			}
		}
	}

	/// <summary>Ends every watch that is running, as a store that stops does.</summary>
	public void End()
	{
		lock (_lock)
		{
			foreach (Watch watch in _watches)
			{
				_ = watch.Signals.Writer.TryComplete();
			}
		}
	}

	/// <inheritdoc/>
	public IAsyncEnumerable<WorkflowChange> WatchAsync(WorkflowChangeFilter filter, CancellationToken cancellationToken = default)
	{
		ArgumentNullException.ThrowIfNull(filter);

		Watch watch = new(filter, WatchFailure);
		lock (_lock)
		{
			_watches.Add(watch);
		}

		return watch.RunAsync(cancellationToken);
	}

	private sealed class Watch(WorkflowChangeFilter filter, Exception? failure)
	{
		public WorkflowChangeFilter Filter { get; } = filter;

		public Channel<WorkflowChange> Signals { get; } = Channel.CreateUnbounded<WorkflowChange>();

		public bool Started { get; private set; }

		public TaskCompletionSource DisposedSource { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);

		public Task Disposed => DisposedSource.Task;

		public async IAsyncEnumerable<WorkflowChange> RunAsync([EnumeratorCancellation] CancellationToken cancellationToken)
		{
			try
			{
				Started = true;

				if (failure is not null)
				{
					throw failure;
				}

				yield return WorkflowChange.Resync;

				await foreach (WorkflowChange change in Signals.Reader.ReadAllAsync(cancellationToken).ConfigureAwait(false))
				{
					if (Filter.Matches(change))
					{
						yield return change;
					}
				}
			}
			finally
			{
				_ = DisposedSource.TrySetResult();
			}
		}
	}
}
