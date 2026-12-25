// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using GoldBull.Workflow.Schedules;

namespace GoldBull.Workflow.Engine;

/// <summary>
/// Decides what one round of the scheduler does to a claimed schedule.
/// </summary>
/// <remarks>
/// <para>
/// The planner reads no clock and does no I/O: the time is <see cref="WorkflowScheduleClaim.Now"/>, and the running
/// instances are those the claim names.
/// </para>
/// <para>
/// The due times of a round run from the stored next due time, which counts as due, up to the time of the claim. Those
/// older than the catch-up window are missed, at most <see cref="WorkflowScheduleLimits.MAX_MISSED_PER_ROUND"/> of them;
/// past that number the rest of the gap is neither walked nor counted. <see cref="WorkflowScheduleOverlapPolicy.AllowAll"/>
/// starts every other one, the oldest first, and leaves those past the limit of the round for the next one. The other
/// policies act on the latest and count the earlier ones as skipped.
/// </para>
/// <para>
/// <see cref="WorkflowScheduleOverlapPolicy.BufferOne"/> keeps one due time waiting while an instance runs and looks again
/// after <see cref="BufferedRecheckInterval"/>. The waiting one is started when nothing runs, however old it is by then,
/// unless a later due time takes its place.
/// </para>
/// </remarks>
internal static class WorkflowScheduleRoundPlanner
{
	/// <summary>Gets how soon a schedule with a waiting due time is looked at again.</summary>
	public static TimeSpan BufferedRecheckInterval => TimeSpan.FromSeconds(10);

	/// <summary>Plans the round of a claimed schedule.</summary>
	/// <param name="claim">The claimed schedule, the time of the claim and the instances still running.</param>
	/// <param name="maxStartsPerRound">The most instances one round starts, at least 1.</param>
	/// <param name="occurrences">
	/// Where the due times come from, given as the parameters of <see cref="WorkflowScheduleCalculator.GetOccurrences"/>,
	/// or <see langword="null"/> for that method.
	/// </param>
	/// <returns>The round to complete the claim with.</returns>
	/// <exception cref="ArgumentNullException"><paramref name="claim"/> is <see langword="null"/>.</exception>
	/// <exception cref="ArgumentOutOfRangeException"><paramref name="maxStartsPerRound"/> is less than 1.</exception>
	/// <exception cref="FormatException">The cron expression cannot be used.</exception>
	/// <exception cref="TimeZoneNotFoundException">The host does not know the time zone.</exception>
	public static WorkflowScheduleRound Plan(
		WorkflowScheduleClaim claim,
		int maxStartsPerRound,
		Func<WorkflowScheduleDefinition, DateTime, DateTime, bool, IEnumerable<DateTime>>? occurrences = null)
		=> throw new NotImplementedException();
}
