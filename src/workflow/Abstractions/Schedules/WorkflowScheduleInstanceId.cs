// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Globalization;
using System.Text;

namespace GoldBull.Workflow.Schedules;

/// <summary>
/// Builds and reads the instance ids of the workflows that a schedule starts.
/// </summary>
/// <remarks>
/// <para>
/// A start for a due time has the id <c>schedule:&lt;scheduleId&gt;:&lt;yyyyMMddTHHmmssZ&gt;</c>, so that the same due
/// time is never started twice while its instance exists. A manual start has the id
/// <c>schedule:&lt;scheduleId&gt;:manual-&lt;requestId&gt;</c>. A workflow reads its due time from its own instance id with
/// <see cref="TryParse"/>.
/// </para>
/// <para>
/// A schedule id may hold <c>:</c>, so an id is read from its end. A request id may not, which keeps a manual id from
/// reading as the id of a due time. The longest id built here is within <see cref="InstanceIdRule.MAXIMUM_LENGTH"/>.
/// </para>
/// </remarks>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "UPPER_SNAKE_CASE is this repository's mandated constant-field style (docs/dev/code-standards.md).")]
public static class WorkflowScheduleInstanceId
{
	/// <summary>What the instance id of every scheduled or manual start begins with. The prefix is not reserved.</summary>
	public const string PREFIX = "schedule:";

	private const string MANUAL = "manual-";

	private const string TIME_FORMAT = "yyyyMMdd'T'HHmmss'Z'";

	/// <summary>Builds the instance id of the start for a due time.</summary>
	/// <param name="scheduleId">The id of the schedule.</param>
	/// <param name="dueAtUtc">The due time in UTC. Fractions of a second are dropped.</param>
	/// <returns>The instance id.</returns>
	/// <exception cref="ArgumentException">
	/// <paramref name="scheduleId"/> is empty, longer than <see cref="WorkflowScheduleLimits.MAX_SCHEDULE_ID_LENGTH"/> or
	/// holds a character that <see cref="InstanceIdRule"/> refuses, or <paramref name="dueAtUtc"/> is a local time.
	/// </exception>
	/// <exception cref="ArgumentNullException"><paramref name="scheduleId"/> is <see langword="null"/>.</exception>
	public static string ForDueTime(string scheduleId, DateTime dueAtUtc)
	{
		ThrowIfNotAllowed(scheduleId, nameof(scheduleId));

		return dueAtUtc.Kind == DateTimeKind.Local
			? throw new ArgumentException("The due time must be in UTC.", nameof(dueAtUtc))
			: PREFIX + scheduleId + ':' + dueAtUtc.ToString(TIME_FORMAT, CultureInfo.InvariantCulture);
	}

	/// <summary>Builds the instance id of a manual start.</summary>
	/// <param name="scheduleId">The id of the schedule.</param>
	/// <param name="requestId">The id of the request, so that a repeat of the request starts nothing.</param>
	/// <returns>The instance id.</returns>
	/// <exception cref="ArgumentException">
	/// <paramref name="scheduleId"/> is not a schedule id as <see cref="ForDueTime"/> describes it, or
	/// <paramref name="requestId"/> is empty, longer than <see cref="WorkflowScheduleLimits.MAX_REQUEST_ID_LENGTH"/>, holds
	/// <c>:</c> or holds a character that <see cref="InstanceIdRule"/> refuses.
	/// </exception>
	/// <exception cref="ArgumentNullException">An argument is <see langword="null"/>.</exception>
	public static string ForRequest(string scheduleId, string requestId)
	{
		ThrowIfNotAllowed(scheduleId, nameof(scheduleId));
		ArgumentNullException.ThrowIfNull(requestId);
		if (!IsIdPart(requestId, WorkflowScheduleLimits.MAX_REQUEST_ID_LENGTH) || requestId.Contains(':', StringComparison.Ordinal))
		{
			throw new ArgumentException(
				$"A request id must be 1 to {WorkflowScheduleLimits.MAX_REQUEST_ID_LENGTH} characters of an instance id, without ':'.",
				nameof(requestId));
		}

		return PREFIX + scheduleId + ':' + MANUAL + requestId;
	}

	/// <summary>Reads the schedule id and the due time from the instance id of a start for a due time.</summary>
	/// <param name="instanceId">The instance id, which may be <see langword="null"/>.</param>
	/// <param name="scheduleId">The id of the schedule, when the method returns <see langword="true"/>.</param>
	/// <param name="dueAtUtc">The due time in UTC, to the second, when the method returns <see langword="true"/>.</param>
	/// <returns>
	/// <see langword="true"/> if <paramref name="instanceId"/> is the id of a start for a due time;
	/// <see langword="false"/> for every other id, the ids of manual starts included.
	/// </returns>
	public static bool TryParse(string? instanceId, [NotNullWhen(true)] out string? scheduleId, out DateTime dueAtUtc)
	{
		scheduleId = null;
		dueAtUtc = default;
		if (instanceId is null || !instanceId.StartsWith(PREFIX, StringComparison.Ordinal))
		{
			return false;
		}

		// From the end, because the schedule id may hold ':' itself.
		int separator = instanceId.LastIndexOf(':');
		if (separator < PREFIX.Length)
		{
			return false;
		}

		string id = instanceId[PREFIX.Length..separator];
		if (!IsIdPart(id, WorkflowScheduleLimits.MAX_SCHEDULE_ID_LENGTH)
			|| !DateTime.TryParseExact(
				instanceId.AsSpan(separator + 1),
				TIME_FORMAT,
				CultureInfo.InvariantCulture,
				DateTimeStyles.AssumeUniversal | DateTimeStyles.AdjustToUniversal,
				out DateTime time))
		{
			return false;
		}

		scheduleId = id;
		dueAtUtc = time;
		return true;
	}

	private static void ThrowIfNotAllowed(string scheduleId, string paramName)
	{
		ArgumentNullException.ThrowIfNull(scheduleId, paramName);
		if (!IsIdPart(scheduleId, WorkflowScheduleLimits.MAX_SCHEDULE_ID_LENGTH))
		{
			throw new ArgumentException(
				$"A schedule id must be 1 to {WorkflowScheduleLimits.MAX_SCHEDULE_ID_LENGTH} characters of an instance id.",
				paramName);
		}
	}

	private static bool IsIdPart(string value, int maximumLength)
	{
		if (value.Length == 0 || value.Length > maximumLength)
		{
			return false;
		}

		foreach (Rune rune in value.EnumerateRunes())
		{
			if (!InstanceIdRule.IsAllowed(rune))
			{
				return false;
			}
		}

		return true;
	}
}
