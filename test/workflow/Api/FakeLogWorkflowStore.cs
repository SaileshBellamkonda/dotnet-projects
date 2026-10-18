// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Workflow.Api;

/// <summary>
/// A <see cref="FakeWorkflowStore"/> that also keeps logs, filtered and paged as a provider would.
/// </summary>
/// <remarks>A type of its own so that the plain fake stays a store that cannot.</remarks>
[SuppressMessage("Maintainability", "CA1515:Consider making public types internal",
	Justification = "Instantiated directly by test classes in this assembly; public for consistency with the other Fake* fixtures.")]
public sealed class FakeLogWorkflowStore : FakeWorkflowStore, IWorkflowLogStore
{
	/// <summary>Gets or sets the entries of the one execution, or <see langword="null"/> to script a proxy whose store keeps none.</summary>
	public IReadOnlyList<WorkflowLogEntry>? Logs { get; set; } = [];

	/// <summary>Gets or sets the failure an append ends in, or <see langword="null"/> for one that succeeds.</summary>
	public Exception? AppendException { get; set; }

	/// <summary>Gets the query last asked for.</summary>
	public WorkflowLogQuery? LastLogQuery { get; private set; }

	/// <summary>Gets the append last received.</summary>
	public WorkflowLogAppendRequest? LastAppend { get; private set; }

	/// <inheritdoc/>
	public Task AppendLogsAsync(WorkflowLogAppendRequest request, CancellationToken cancellationToken = default)
	{
		LastAppend = request;
		return AppendException is not null ? Task.FromException(AppendException) : Task.CompletedTask;
	}

	/// <inheritdoc/>
	public Task<IReadOnlyList<WorkflowLogEntry>?> GetLogsAsync(WorkflowLogQuery query, CancellationToken cancellationToken = default)
	{
		ArgumentNullException.ThrowIfNull(query);

		LastLogQuery = query;
		return Task.FromResult<IReadOnlyList<WorkflowLogEntry>?>(Logs is null
			? null
			:
			[
				.. Logs
					.Where(entry => query.AfterSequence is not { } after || entry.SequenceNumber > after)
					.Where(entry => query.TaskId is not { } taskId || entry.TaskId == taskId)
					.Where(entry => entry.Level >= query.MinimumLevel)
					.Take(query.PageSize),
			]);
	}
}
