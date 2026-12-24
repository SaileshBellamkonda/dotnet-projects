// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using GoldBull.Workflow.Schedules;

namespace GoldBull.Workflow.Engine;

/// <summary>
/// Computes the due times of a schedule.
/// </summary>
internal static class WorkflowScheduleCalculator
{
	/// <summary>Gets the first due time of a schedule after an instant.</summary>
	/// <param name="definition">The definition of the schedule.</param>
	/// <param name="createdAtUtc">When the schedule was created, which anchors an interval without a start.</param>
	/// <param name="fromUtc">The instant to search from.</param>
	/// <param name="inclusive">Whether a due time equal to <paramref name="fromUtc"/> counts.</param>
	/// <returns>The due time in UTC, or <see langword="null"/> when there is none.</returns>
	public static DateTime? GetNextOccurrence(WorkflowScheduleDefinition definition, DateTime createdAtUtc, DateTime fromUtc, bool inclusive = false)
		=> throw new NotImplementedException();

	/// <summary>Gets the due times of a schedule from an instant on, in ascending order.</summary>
	/// <param name="definition">The definition of the schedule.</param>
	/// <param name="createdAtUtc">When the schedule was created, which anchors an interval without a start.</param>
	/// <param name="fromUtc">The instant to search from.</param>
	/// <param name="inclusive">Whether a due time equal to <paramref name="fromUtc"/> counts.</param>
	/// <returns>The due times in UTC, which may be without end.</returns>
	public static IEnumerable<DateTime> GetOccurrences(WorkflowScheduleDefinition definition, DateTime createdAtUtc, DateTime fromUtc, bool inclusive = false)
		=> throw new NotImplementedException();
}
