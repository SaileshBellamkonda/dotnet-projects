// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using Cronos;

using GoldBull.Workflow.Schedules;

namespace GoldBull.Workflow.Engine;

/// <summary>
/// Computes the due times of a schedule.
/// </summary>
/// <remarks>
/// <para>
/// A cron expression is read in the time zone of the schedule: a local time skipped when the clocks go forward runs at the
/// next valid time, and one repeated when they go back runs in both passes only when the minute or hour field holds
/// <c>*</c>, a range or a step. An interval is counted in UTC, so a clock change does not move it.
/// </para>
/// <para>
/// Due times are strictly increasing and lie between <see cref="WorkflowScheduleDefinition.StartAt"/> and
/// <see cref="WorkflowScheduleDefinition.EndAt"/>, both included. An instant of unspecified kind is read as UTC.
/// </para>
/// </remarks>
internal static class WorkflowScheduleCalculator
{
	/// <summary>Gets the first due time of a schedule after an instant.</summary>
	/// <param name="definition">The definition of the schedule.</param>
	/// <param name="createdAtUtc">When the schedule was created, which anchors an interval without a start.</param>
	/// <param name="fromUtc">The instant to search from.</param>
	/// <param name="inclusive">Whether a due time equal to <paramref name="fromUtc"/> counts.</param>
	/// <returns>The due time in UTC, or <see langword="null"/> when there is none.</returns>
	/// <exception cref="ArgumentException">An instant is a local time.</exception>
	/// <exception cref="ArgumentNullException"><paramref name="definition"/> is <see langword="null"/>.</exception>
	/// <exception cref="FormatException">The cron expression cannot be used.</exception>
	/// <exception cref="TimeZoneNotFoundException">The host does not know the time zone.</exception>
	public static DateTime? GetNextOccurrence(WorkflowScheduleDefinition definition, DateTime createdAtUtc, DateTime fromUtc, bool inclusive = false)
	{
		foreach (DateTime occurrence in GetOccurrences(definition, createdAtUtc, fromUtc, inclusive))
		{
			return occurrence;
		}

		return null;
	}

	/// <summary>Gets the due times of a schedule from an instant on, in ascending order.</summary>
	/// <param name="definition">The definition of the schedule.</param>
	/// <param name="createdAtUtc">When the schedule was created, which anchors an interval without a start.</param>
	/// <param name="fromUtc">The instant to search from.</param>
	/// <param name="inclusive">Whether a due time equal to <paramref name="fromUtc"/> counts.</param>
	/// <returns>The due times in UTC, which may be without end.</returns>
	/// <exception cref="ArgumentException">An instant is a local time.</exception>
	/// <exception cref="ArgumentNullException"><paramref name="definition"/> is <see langword="null"/>.</exception>
	/// <exception cref="FormatException">The cron expression cannot be used.</exception>
	/// <exception cref="TimeZoneNotFoundException">The host does not know the time zone.</exception>
	/// <remarks>The arguments are checked by the call, before the first due time is asked for.</remarks>
	public static IEnumerable<DateTime> GetOccurrences(WorkflowScheduleDefinition definition, DateTime createdAtUtc, DateTime fromUtc, bool inclusive = false)
	{
		ArgumentNullException.ThrowIfNull(definition);
		DateTime created = AsUtc(createdAtUtc, nameof(createdAtUtc));
		DateTime from = AsUtc(fromUtc, nameof(fromUtc));
		DateTime? start = definition.StartAt is { } startAt ? AsUtc(startAt, nameof(definition)) : null;
		DateTime end = definition.EndAt is { } endAt ? AsUtc(endAt, nameof(definition)) : DateTime.MaxValue;

		// Nothing is due before the start, and the start itself may be due.
		if (start > from)
		{
			from = start.Value;
			inclusive = true;
		}

		if (definition.Interval is { } interval)
		{
			ArgumentOutOfRangeException.ThrowIfLessThanOrEqual(interval, TimeSpan.Zero, nameof(definition));

			// A start is the first due time; without one the first is an interval after the creation.
			DateTime first = start ?? created.Add(interval);
			return IntervalOccurrences(first, interval, from, inclusive, end);
		}

		if (!TryParseCron(definition.Cron, out CronExpression? cron, out string? reason))
		{
			throw new FormatException(reason);
		}

		return CronOccurrences(cron, TimeZoneInfo.FindSystemTimeZoneById(definition.TimeZoneId), from, inclusive, end);
	}

	/// <summary>Reads a cron expression as schedules accept it: five fields or a macro, without jitter.</summary>
	/// <param name="expression">The expression, which may be <see langword="null"/>.</param>
	/// <param name="cron">The parsed expression, when the method returns <see langword="true"/>.</param>
	/// <param name="reason">Why the expression is refused, when the method returns <see langword="false"/>.</param>
	/// <returns>Whether schedules accept the expression.</returns>
	public static bool TryParseCron(string? expression, [NotNullWhen(true)] out CronExpression? cron, [NotNullWhen(false)] out string? reason)
	{
		cron = null;
		if (string.IsNullOrWhiteSpace(expression))
		{
			reason = "The cron expression is empty.";
			return false;
		}

		string trimmed = expression.Trim();
		if (trimmed.Equals("@every_second", StringComparison.OrdinalIgnoreCase))
		{
			reason = "The cron expression @every_second is not supported: a schedule runs at most once a minute.";
			return false;
		}

		if (!trimmed.StartsWith('@') && HasJitter(trimmed))
		{
			reason = "The cron expression holds the jitter character H, which is not supported.";
			return false;
		}

		if (!CronExpression.TryParse(trimmed, CronFormat.Standard, out cron))
		{
			reason = "The cron expression cannot be read: it needs five fields (minute, hour, day of month, month, day of week) or a macro such as @daily.";
			return false;
		}

		reason = null;
		return true;
	}

	// An item that begins with H; a day or month name such as THU only holds one.
	private static bool HasJitter(string expression)
		=> expression
			.Split([' ', '\t', ',', '-', '/', '#'], StringSplitOptions.RemoveEmptyEntries)
			.Any(static item => item.StartsWith('H') || item.StartsWith('h'));

	private static IEnumerable<DateTime> IntervalOccurrences(DateTime first, TimeSpan interval, DateTime from, bool inclusive, DateTime end)
	{
		// The number of intervals to the last due time at or before the instant.
		long passed = from > first ? (from - first).Ticks / interval.Ticks : 0;
		DateTime due = first.AddTicks(passed * interval.Ticks);
		bool skip = due < from || (!inclusive && due == from);

		while (true)
		{
			if (skip)
			{
				if (DateTime.MaxValue - due < interval)
				{
					yield break;
				}

				due = due.Add(interval);
			}

			if (due > end)
			{
				yield break;
			}

			yield return due;
			skip = true;
		}
	}

	private static IEnumerable<DateTime> CronOccurrences(CronExpression cron, TimeZoneInfo zone, DateTime from, bool inclusive, DateTime end)
	{
		DateTime? due = cron.GetNextOccurrence(from, zone, inclusive);
		while (due is { } occurrence && occurrence <= end)
		{
			yield return occurrence;
			due = cron.GetNextOccurrence(occurrence, zone);
		}
	}

	private static DateTime AsUtc(DateTime value, string paramName) => value.Kind switch
	{
		DateTimeKind.Utc => value,
		DateTimeKind.Unspecified => DateTime.SpecifyKind(value, DateTimeKind.Utc),
		_ => throw new ArgumentException("The time must be in UTC.", paramName),
	};
}
