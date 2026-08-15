// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Workflow.Engine;

/// <summary>
/// Holds what a dispatched batch's workflow turns logged until the batch is checkpointed.
/// </summary>
/// <remarks>
/// A turn that is not checkpointed runs again and logs the same lines again, and a refused run again from a task never
/// happened at all; keeping the lines back until the checkpoint is what makes each one stored once, if at all.
/// </remarks>
/// <param name="maxEntriesPerExecution">The most entries the store keeps per execution; no more than that, and one to have the limit marked, are held.</param>
internal sealed class WorkflowTurnLogBuffer(int maxEntriesPerExecution)
{
	private readonly Lock _gate = new();
	private readonly List<(bool IsNewExecution, WorkflowLogEntry Entry)> _entries = [];

	/// <summary>Gets the sink for the entries of one turn.</summary>
	/// <param name="isNewExecution">Whether the turn runs in the execution the checkpoint creates, rather than in the one the batch was claimed for.</param>
	/// <returns>A thread-safe sink.</returns>
	public Action<WorkflowLogEntry> SinkFor(bool isNewExecution) => entry =>
	{
		lock (_gate)
		{
			if (_entries.Count <= maxEntriesPerExecution)
			{
				_entries.Add((isNewExecution, entry));
			}
		}
	};

	/// <summary>Hands everything held to the writer, once the checkpoint is durable.</summary>
	/// <param name="writer">The writer.</param>
	/// <param name="instanceId">The instance the batch was for.</param>
	/// <param name="executionId">The execution the batch was claimed for.</param>
	/// <param name="newExecutionId">The execution the checkpoint created, or <see langword="null"/> when it created none.</param>
	/// <remarks>
	/// A batch that continued as new more than once persists only the last generation it reached, so the lines of every
	/// generation after the first are recorded against that one.
	/// </remarks>
	public void Flush(WorkflowLogWriter writer, string instanceId, string executionId, string? newExecutionId)
	{
		ArgumentNullException.ThrowIfNull(writer);

		lock (_gate)
		{
			foreach ((bool isNewExecution, WorkflowLogEntry entry) in _entries)
			{
				writer.Write(instanceId, isNewExecution && newExecutionId is not null ? newExecutionId : executionId, entry);
			}

			_entries.Clear();
		}
	}
}
