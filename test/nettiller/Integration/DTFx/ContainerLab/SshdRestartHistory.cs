// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using GoldBull.Integration.NetTiller.ContainerLab.Fixtures;

namespace GoldBull.Integration.NetTiller.ContainerLab;

/// <summary>
/// Reads, from an orchestration history, what <see cref="SshdRestartContainerLabTests"/> waits for and asserts: which attempts of an activity failed and with which NetTiller error code, and what a completed activity returned.
/// </summary>
/// <remarks>
/// An activity that fails raises a failure whose reason starts with <c>[NT:Code]</c> (see <c>NetTillerFailure</c>); the history records it as a <c>TaskFailed</c> event that points back at its <c>TaskScheduled</c> event. A
/// failure that the orchestration catches and turns into a value (the probe of <c>Device/WaitUntilReachable</c>) is not a <c>TaskFailed</c> event at all: the activity completed, and its result carries the code.
/// </remarks>
internal static class SshdRestartHistory
{
	/// <summary>The activity every single probe of <c>Device/WaitUntilReachable</c> goes through.</summary>
	public const string CONNECTION_TEST_ACTIVITY = "NetTiller/Connection/Test";

	/// <summary>The activity that applies (and rolls back) a configuration change.</summary>
	public const string CONFIG_SEND_ACTIVITY = "NetTiller/Config/Send";

	/// <summary>The activity of a verification attempt.</summary>
	public const string SEND_BATCH_ACTIVITY = "NetTiller/Command/SendBatch";

	/// <summary>The orchestration the fleet push starts for each device.</summary>
	public const string CONFIG_PUSH_ORCHESTRATION = "NetTiller/Config/Push";

	/// <summary>Counts the attempts of an operation that failed with a NetTiller error code.</summary>
	/// <param name="history">The history.</param>
	/// <param name="operation">The operation name without the domain, for example <see cref="SEND_BATCH_ACTIVITY"/>.</param>
	/// <param name="code">The error code (<c>DeviceErrorCodes</c>), or <see langword="null"/> for a failure of any code.</param>
	/// <returns>The number of <c>TaskFailed</c> events of scheduled activities of the operation whose reason starts with <c>[NT:code]</c>.</returns>
	public static int FailedAttempts(ClabHistory history, string operation, string? code = null)
	{
		ArgumentNullException.ThrowIfNull(history);
		ArgumentException.ThrowIfNullOrWhiteSpace(operation);

		HashSet<int> scheduled = ScheduledIds(history, operation);
		string prefix = code is null ? "[NT:" : $"[NT:{code}]";
		return history.Events.Count(entry => entry.Type == ClabHistory.TASK_FAILED && scheduled.Contains(entry.TaskScheduledId) && entry.Reason?.StartsWith(prefix, StringComparison.Ordinal) == true);
	}

	/// <summary>Lists the serialized results of the completed activities of an operation, in the order they completed.</summary>
	/// <param name="history">The history.</param>
	/// <param name="operation">The operation name without the domain.</param>
	/// <returns>The results.</returns>
	public static IReadOnlyList<string> CompletedResults(ClabHistory history, string operation)
	{
		ArgumentNullException.ThrowIfNull(history);
		ArgumentException.ThrowIfNullOrWhiteSpace(operation);

		HashSet<int> scheduled = ScheduledIds(history, operation);
		return [.. history.Events.Where(entry => entry.Type == ClabHistory.TASK_COMPLETED && scheduled.Contains(entry.TaskScheduledId)).Select(static entry => entry.Result ?? string.Empty)];
	}

	/// <summary>Counts the completed activities of an operation that completed AFTER its last failed attempt (all of them when none failed).</summary>
	/// <param name="history">The history.</param>
	/// <param name="operation">The operation name without the domain.</param>
	/// <returns>The number of <c>TaskCompleted</c> events of scheduled activities of the operation that follow its last <c>TaskFailed</c> event.</returns>
	public static int CompletedAfterLastFailure(ClabHistory history, string operation)
	{
		ArgumentNullException.ThrowIfNull(history);
		ArgumentException.ThrowIfNullOrWhiteSpace(operation);

		HashSet<int> scheduled = ScheduledIds(history, operation);
		int lastFailure = -1;
		for (int index = 0; index < history.Events.Count; index++)
		{
			ClabHistory.Entry entry = history.Events[index];
			if (entry.Type == ClabHistory.TASK_FAILED && scheduled.Contains(entry.TaskScheduledId))
			{
				lastFailure = index;
			}
		}

		int completed = 0;
		for (int index = lastFailure + 1; index < history.Events.Count; index++)
		{
			ClabHistory.Entry entry = history.Events[index];
			if (entry.Type == ClabHistory.TASK_COMPLETED && scheduled.Contains(entry.TaskScheduledId))
			{
				completed++;
			}
		}

		return completed;
	}

	private static HashSet<int> ScheduledIds(ClabHistory history, string operation) =>
		[.. history.Events
			.Where(entry => entry.Type == ClabHistory.TASK_SCHEDULED && entry.Name is { } name && (name == operation || name.EndsWith("/" + operation, StringComparison.Ordinal)))
			.Select(static entry => entry.EventId)];
}
