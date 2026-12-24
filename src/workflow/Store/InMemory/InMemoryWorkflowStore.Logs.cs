// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using GoldBull.Workflow.Store.Internal;

namespace GoldBull.Workflow.Store;

/// <content>The run logs.</content>
internal sealed partial class InMemoryWorkflowStore : IWorkflowLogStore
{
	/// <inheritdoc />
	public async Task AppendLogsAsync(WorkflowLogAppendRequest request, CancellationToken cancellationToken = default)
	{
		ArgumentNullException.ThrowIfNull(request);
		ArgumentException.ThrowIfNullOrWhiteSpace(request.InstanceId, nameof(request));
		ArgumentException.ThrowIfNullOrWhiteSpace(request.ExecutionId, nameof(request));
		ArgumentNullException.ThrowIfNull(request.Entries, nameof(request));
		ArgumentOutOfRangeException.ThrowIfNegativeOrZero(request.MaxEntryBytes, nameof(request));
		ArgumentOutOfRangeException.ThrowIfNegativeOrZero(request.MaxEntriesPerExecution, nameof(request));

		if (request.Entries.Count == 0)
		{
			return;
		}

		// Fitted before the lock is taken. One entry beyond the limit is enough to have the marker written.
		int sent = (int)Math.Min(request.Entries.Count, request.MaxEntriesPerExecution + 1L);
		WorkflowLogEntry[] entries = [.. request.Entries
			.Take(sent)
			.Select(entry => WorkflowLogLimits.Fit(entry, request.MaxEntryBytes) with { Timestamp = AsUtc(entry.Timestamp) })];

		await ExecuteAsync((hub, now) =>
		{
			(string, string) key = (request.InstanceId, request.ExecutionId);
			if (!hub.Instances.ContainsKey(request.InstanceId) || hub.FindExecution(request.InstanceId, request.ExecutionId) is null)
			{
				return false;
			}

			if (!hub.Logs.TryGetValue(key, out InMemoryLogStream? log))
			{
				log = new InMemoryLogStream();
				hub.Logs.Add(key, log);
			}

			Append(log, entries, request.MaxEntriesPerExecution, now);
			return true;
		}, cancellationToken).ConfigureAwait(false);
	}

	/// <inheritdoc />
	public async Task<IReadOnlyList<WorkflowLogEntry>?> GetLogsAsync(WorkflowLogQuery query, CancellationToken cancellationToken = default)
	{
		ArgumentNullException.ThrowIfNull(query);
		ArgumentException.ThrowIfNullOrWhiteSpace(query.InstanceId, nameof(query));
		ArgumentException.ThrowIfNullOrWhiteSpace(query.ExecutionId, nameof(query));
		ArgumentOutOfRangeException.ThrowIfNegativeOrZero(query.PageSize, nameof(query));

		return await ExecuteAsync<IReadOnlyList<WorkflowLogEntry>>((hub, _) =>
			hub.Logs.TryGetValue((query.InstanceId, query.ExecutionId), out InMemoryLogStream? log)
				? [.. log.Entries
					.Where(entry => (query.AfterSequence is not { } after || entry.SequenceNumber > after)
						&& (query.TaskId is not { } taskId || entry.TaskId == taskId)
						&& entry.Level >= query.MinimumLevel)
					.Take(Math.Min(query.PageSize, MAX_PAGE_SIZE))]
				: [], cancellationToken).ConfigureAwait(false);
	}

	/// <summary>Adds entries up to the limit of the execution, and the marker in place of the first one beyond it.</summary>
	private static void Append(InMemoryLogStream log, WorkflowLogEntry[] entries, int maxEntries, DateTime now)
	{
		foreach (WorkflowLogEntry entry in entries)
		{
			if (log.IsCapped)
			{
				return;
			}

			log.IsCapped = log.Entries.Count >= maxEntries;
			WorkflowLogEntry kept = log.IsCapped ? WorkflowLogLimits.LimitReached(maxEntries, now) : entry;
			log.Entries.Add(kept with { SequenceNumber = log.Entries.Count + 1 });
		}
	}
}
