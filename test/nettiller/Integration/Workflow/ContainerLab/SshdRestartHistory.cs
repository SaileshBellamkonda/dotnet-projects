// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using GoldBull.Integration.NetTiller.ContainerLab.Fixtures;

namespace GoldBull.Integration.NetTiller.ContainerLab;

/// <summary>
/// Reads, from a workflow history, what <see cref="SshdRestartContainerLabTests"/> waits for and asserts: which attempts of a step failed and with which NetTiller error code, and what a completed step returned.
/// </summary>
/// <remarks>
/// A step that fails raises a failure whose reason starts with <c>[NT:Code]</c> (see <c>NetTillerFailure</c>); the history records it as a <c>TaskFailed</c> event that points back at its <c>TaskScheduled</c> event. A
/// failure that the workflow catches and turns into a value (the probe of <c>Device/WaitUntilReachable</c>) is not a <c>TaskFailed</c> event at all: the step completed, and its result carries the code.
/// </remarks>
internal static class SshdRestartHistory
{
	/// <summary>The step every single probe of <c>Device/WaitUntilReachable</c> goes through.</summary>
	public const string CONNECTION_TEST_STEP = "NetTiller/Connection/Test";

	/// <summary>The step that applies (and rolls back) a configuration change.</summary>
	public const string CONFIG_SEND_STEP = "NetTiller/Config/Send";

	/// <summary>The step of a verification attempt.</summary>
	public const string SEND_BATCH_STEP = "NetTiller/Command/SendBatch";

	/// <summary>The workflow the fleet push starts for each device.</summary>
	public const string CONFIG_PUSH_WORKFLOW = "NetTiller/Config/Push";

	/// <summary>Counts the attempts of an operation that failed with a NetTiller error code.</summary>
	/// <param name="history">The history.</param>
	/// <param name="operation">The operation name without the domain, for example <see cref="SEND_BATCH_STEP"/>.</param>
	/// <param name="code">The error code (<c>DeviceErrorCodes</c>), or <see langword="null"/> for a failure of any code.</param>
	/// <returns>The number of <c>TaskFailed</c> events of scheduled steps of the operation whose reason starts with <c>[NT:code]</c>.</returns>
	public static int FailedAttempts(WorkflowHistory history, string operation, string? code = null)
	{
		ArgumentNullException.ThrowIfNull(history);
		ArgumentException.ThrowIfNullOrWhiteSpace(operation);

		HashSet<int> scheduled = ScheduledIds(history, operation);
		string prefix = code is null ? "[NT:" : $"[NT:{code}]";
		return history.Entries.Count(entry => entry.Type == WorkflowHistory.TASK_FAILED && scheduled.Contains(entry.TaskScheduledId) && entry.Reason?.StartsWith(prefix, StringComparison.Ordinal) == true);
	}

	/// <summary>Lists the serialized results of the completed steps of an operation, in the order they completed.</summary>
	/// <param name="history">The history.</param>
	/// <param name="operation">The operation name without the domain.</param>
	/// <returns>The results.</returns>
	public static IReadOnlyList<string> CompletedResults(WorkflowHistory history, string operation)
	{
		ArgumentNullException.ThrowIfNull(history);
		ArgumentException.ThrowIfNullOrWhiteSpace(operation);

		HashSet<int> scheduled = ScheduledIds(history, operation);
		return [.. history.Entries.Where(entry => entry.Type == WorkflowHistory.TASK_COMPLETED && scheduled.Contains(entry.TaskScheduledId)).Select(static entry => entry.Result ?? string.Empty)];
	}

	/// <summary>Counts the completed steps of an operation that completed AFTER its last failed attempt (all of them when none failed).</summary>
	/// <param name="history">The history.</param>
	/// <param name="operation">The operation name without the domain.</param>
	/// <returns>The number of <c>TaskCompleted</c> events of scheduled steps of the operation that follow its last <c>TaskFailed</c> event.</returns>
	public static int CompletedAfterLastFailure(WorkflowHistory history, string operation)
	{
		ArgumentNullException.ThrowIfNull(history);
		ArgumentException.ThrowIfNullOrWhiteSpace(operation);

		HashSet<int> scheduled = ScheduledIds(history, operation);
		int lastFailure = -1;
		for (int index = 0; index < history.Entries.Count; index++)
		{
			WorkflowHistory.Entry entry = history.Entries[index];
			if (entry.Type == WorkflowHistory.TASK_FAILED && scheduled.Contains(entry.TaskScheduledId))
			{
				lastFailure = index;
			}
		}

		int completed = 0;
		for (int index = lastFailure + 1; index < history.Entries.Count; index++)
		{
			WorkflowHistory.Entry entry = history.Entries[index];
			if (entry.Type == WorkflowHistory.TASK_COMPLETED && scheduled.Contains(entry.TaskScheduledId))
			{
				completed++;
			}
		}

		return completed;
	}

	private static HashSet<int> ScheduledIds(WorkflowHistory history, string operation) =>
		[.. history.Entries
			.Where(entry => entry.Type == WorkflowHistory.TASK_SCHEDULED && entry.Name is { } name && (name == operation || name.EndsWith("/" + operation, StringComparison.Ordinal)))
			.Select(static entry => entry.EventId)];
}
