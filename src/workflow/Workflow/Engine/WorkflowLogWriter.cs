// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Threading.Channels;

namespace GoldBull.Workflow.Engine;

/// <summary>
/// Appends captured log entries to the log store in the background, so that logging never makes a turn or a step wait
/// for the store, and a store that fails or hangs never fails them.
/// </summary>
/// <remarks>
/// Best effort. Entries are held in a bounded queue, and what arrives while it is full is dropped; a batch the store
/// refuses is dropped too, since retrying it could hold back everything after it. Both are reported to the worker's
/// logger. One reader, so the entries of an execution are appended in the order they were written.
/// </remarks>
internal sealed class WorkflowLogWriter
{
	/// <summary>The most entries waiting to be appended.</summary>
	internal const int CAPACITY = 10_000;

	/// <summary>The most entries one pass takes off the queue.</summary>
	private const int BATCH_SIZE = 100;

	private static readonly TimeSpan _appendTimeout = TimeSpan.FromSeconds(30);

	private readonly Channel<Pending> _queue = Channel.CreateUnbounded<Pending>(new UnboundedChannelOptions { SingleReader = true });
	private readonly IWorkflowLogStore _store;
	private readonly ILogger _logger;
	private int _queued;
	private int _dropped;
	private bool _failing;

	/// <summary>Initializes a new instance of the <see cref="WorkflowLogWriter"/> class and starts appending.</summary>
	/// <param name="store">The store to append to.</param>
	/// <param name="maxEntryBytes">The size each entry is cut to.</param>
	/// <param name="maxEntriesPerExecution">The most entries the store keeps per execution.</param>
	/// <param name="logger">Where a failure to keep entries is reported.</param>
	public WorkflowLogWriter(IWorkflowLogStore store, int maxEntryBytes, int maxEntriesPerExecution, ILogger logger)
	{
		ArgumentNullException.ThrowIfNull(store);
		ArgumentOutOfRangeException.ThrowIfNegativeOrZero(maxEntryBytes);
		ArgumentOutOfRangeException.ThrowIfNegativeOrZero(maxEntriesPerExecution);
		ArgumentNullException.ThrowIfNull(logger);

		_store = store;
		_logger = logger;
		MaxEntryBytes = maxEntryBytes;
		MaxEntriesPerExecution = maxEntriesPerExecution;

		// Without the caller's ambient context: nothing the append itself logs may be captured and appended again.
		using (ExecutionContext.SuppressFlow())
		{
			_ = Task.Run(DrainAsync);
		}
	}

	/// <summary>Gets the size each entry is cut to.</summary>
	public int MaxEntryBytes { get; }

	/// <summary>Gets the most entries the store keeps per execution.</summary>
	public int MaxEntriesPerExecution { get; }

	/// <summary>Queues one entry. Returns at once, whatever the store is doing.</summary>
	/// <param name="instanceId">The instance the entry belongs to.</param>
	/// <param name="executionId">The execution the entry belongs to.</param>
	/// <param name="entry">The entry.</param>
	public void Write(string instanceId, string executionId, WorkflowLogEntry entry)
	{
		if (Interlocked.Increment(ref _queued) > CAPACITY || !_queue.Writer.TryWrite(new Pending(instanceId, executionId, entry, null)))
		{
			_ = Interlocked.Decrement(ref _queued);
			_ = Interlocked.Increment(ref _dropped);
		}
	}

	/// <summary>Waits until everything queued before this call has been appended or dropped.</summary>
	/// <param name="cancellationToken">A token that ends the wait; the entries stay queued.</param>
	/// <returns>A task that completes once the queue reaches this point.</returns>
	public async Task FlushAsync(CancellationToken cancellationToken = default)
	{
		TaskCompletionSource flushed = new(TaskCreationOptions.RunContinuationsAsynchronously);
		if (_queue.Writer.TryWrite(new Pending(string.Empty, string.Empty, null, flushed)))
		{
			await flushed.Task.WaitAsync(cancellationToken).ConfigureAwait(false);
		}
	}

	/// <summary>Takes no further entry. What is queued is still appended.</summary>
	public void Complete() => _ = _queue.Writer.TryComplete();

	private async Task DrainAsync()
	{
		ChannelReader<Pending> reader = _queue.Reader;
		List<Pending> batch = new(BATCH_SIZE);

		while (await reader.WaitToReadAsync().ConfigureAwait(false))
		{
			while (batch.Count < BATCH_SIZE && reader.TryRead(out Pending item))
			{
				batch.Add(item);
				if (item.Flushed is not null)
				{
					break;
				}
			}

			try
			{
				await AppendAsync(batch).ConfigureAwait(false);
			}
			catch (Exception exception) when (!exception.IsFatal())
			{
				// Only a failing report reaches this, and the loop has to outlive it.
			}
			finally
			{
				foreach (Pending item in batch)
				{
					item.Flushed?.TrySetResult();
				}

				batch.Clear();
			}
		}
	}

	private async Task AppendAsync(List<Pending> batch)
	{
		int taken = batch.Count(static item => item.Entry is not null);
		_ = Interlocked.Add(ref _queued, -taken);

		foreach (IGrouping<(string InstanceId, string ExecutionId), Pending> execution in batch
			.Where(static item => item.Entry is not null)
			.GroupBy(static item => (item.InstanceId, item.ExecutionId)))
		{
			WorkflowLogAppendRequest request = new()
			{
				InstanceId = execution.Key.InstanceId,
				ExecutionId = execution.Key.ExecutionId,
				Entries = [.. execution.Select(static item => item.Entry!)],
				MaxEntryBytes = MaxEntryBytes,
				MaxEntriesPerExecution = MaxEntriesPerExecution,
			};

			try
			{
				using CancellationTokenSource timeout = new(_appendTimeout);
				await _store.AppendLogsAsync(request, timeout.Token).ConfigureAwait(false);
				_failing = false;
			}
			catch (Exception exception) when (!exception.IsFatal())
			{
				// Reported once per outage rather than once per batch.
				if (!_failing)
				{
					_failing = true;
					EngineLog.LogAppendFailed(_logger, request.Entries.Count, request.InstanceId, exception);
				}
			}
		}

		int dropped = Interlocked.Exchange(ref _dropped, 0);
		if (dropped > 0)
		{
			EngineLog.LogEntriesDropped(_logger, dropped);
		}
	}

	/// <summary>One queued entry, or a point a flush waits for.</summary>
	private readonly record struct Pending(string InstanceId, string ExecutionId, WorkflowLogEntry? Entry, TaskCompletionSource? Flushed);
}
