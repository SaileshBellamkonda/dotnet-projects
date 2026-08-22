// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Workflow.Ui.Services;

/// <summary>
/// Joins the history a screen holds to the events that were read after it, and refuses a join that leaves a gap or repeats
/// an event.
/// </summary>
/// <remarks>
/// The sequence numbers of one execution's history are contiguous, so what follows the last event held starts at the
/// next number and goes up by one. Anything else means that what was read is not what follows what is held, and the
/// caller reads the history again from its start.
/// </remarks>
internal static class HistoryDelta
{
	/// <summary>Appends the events read after the last held one.</summary>
	/// <param name="held">The events the screen holds, oldest first. There is at least one.</param>
	/// <param name="read">The events read after the last of <paramref name="held"/>, oldest first.</param>
	/// <returns>
	/// <paramref name="held"/> itself when nothing was read, so that a caller can tell that nothing changed; the two lists
	/// joined when the events follow without a gap or a repeat; otherwise <see langword="null"/>.
	/// </returns>
	public static IReadOnlyList<WorkflowHistoryEventResponse>? TryAppend(
		IReadOnlyList<WorkflowHistoryEventResponse> held,
		IReadOnlyList<WorkflowHistoryEventResponse> read)
	{
		ArgumentNullException.ThrowIfNull(held);
		ArgumentNullException.ThrowIfNull(read);
		ArgumentOutOfRangeException.ThrowIfZero(held.Count);

		if (read.Count == 0)
		{
			return held;
		}

		long expected = held[^1].SequenceNumber + 1;

		foreach (WorkflowHistoryEventResponse item in read)
		{
			if (item.SequenceNumber != expected)
			{
				return null;
			}

			expected++;
		}

		return [.. held, .. read];
	}
}
