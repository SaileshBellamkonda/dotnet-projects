// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Logging;

/// <summary>
/// Checks lists of <see cref="LogEventRange"/> blocks, and the event ids declared by log methods, against each other.
/// </summary>
/// <remarks>
/// <para>
/// Both methods return the violations as plain strings and never throw for a violation, so any test project can assert on
/// an empty list without a testing-framework dependency. They are meant for unit tests of a library's own log classes.
/// </para>
/// </remarks>
public static class LogEventRangeValidator
{
	private const BindingFlags LOG_METHOD_FLAGS = BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Static | BindingFlags.Instance | BindingFlags.DeclaredOnly;

	/// <summary>
	/// Checks that a list of blocks is sorted by first id, has unique area names and has no overlapping blocks.
	/// </summary>
	/// <param name="ranges">The blocks, in declaration order.</param>
	/// <returns>One message per violation; empty when the list is well-formed.</returns>
	/// <exception cref="ArgumentNullException"><paramref name="ranges"/> is <see langword="null"/>.</exception>
	public static IReadOnlyList<string> Validate(IReadOnlyList<LogEventRange> ranges)
	{
		ArgumentNullException.ThrowIfNull(ranges);

		List<string> violations = [];
		HashSet<string> areas = new(StringComparer.Ordinal);

		// Of the blocks seen so far, the one that reaches furthest: in a sorted list, a block overlaps an earlier one exactly when it overlaps this one.
		LogEventRange? widest = null;

		for (int i = 0; i < ranges.Count; i++)
		{
			LogEventRange range = ranges[i];

			if (!areas.Add(range.Area))
			{
				violations.Add($"Area '{range.Area}' is declared more than once.");
			}

			if (widest is null)
			{
				widest = range;
				continue;
			}

			LogEventRange previous = ranges[i - 1];

			if (range.First < previous.First)
			{
				violations.Add($"Range '{range.Area}' ({range.First}-{range.Last}) is declared after '{previous.Area}' ({previous.First}-{previous.Last}) but starts lower; keep the list sorted by first id.");
			}
			else if (range.Overlaps(widest))
			{
				violations.Add($"Range '{range.Area}' ({range.First}-{range.Last}) overlaps '{widest.Area}' ({widest.First}-{widest.Last}).");
			}

			if (range.Last > widest.Last)
			{
				widest = range;
			}
		}

		return violations;
	}

	/// <summary>
	/// Checks the event ids and names that log methods declare: every id is explicit, unique, inside one of the blocks, and every
	/// event has a unique name.
	/// </summary>
	/// <param name="logTypes">The types that declare <c>[LoggerMessage]</c> or <c>[LocalizedLoggerMessage]</c> methods.</param>
	/// <param name="ranges">The blocks every id must fall into.</param>
	/// <returns>One message per violation; empty when every declared event is valid.</returns>
	/// <exception cref="ArgumentNullException"><paramref name="logTypes"/> or <paramref name="ranges"/> is <see langword="null"/>.</exception>
	/// <remarks>
	/// Reads the attributes of every method declared by a type through reflection, so it is not trim or AOT safe; call it from
	/// a test project only.
	/// </remarks>
	[RequiresUnreferencedCode("Reads the log-method attributes of the given types through reflection.")]
	public static IReadOnlyList<string> ValidateEventIds(IEnumerable<Type> logTypes, IReadOnlyList<LogEventRange> ranges)
	{
		ArgumentNullException.ThrowIfNull(logTypes);
		ArgumentNullException.ThrowIfNull(ranges);

		List<string> violations = [];
		Dictionary<int, string> idOwners = [];
		Dictionary<string, string> nameOwners = new(StringComparer.Ordinal);

		foreach (Type type in logTypes)
		{
			foreach (MethodInfo method in type.GetMethods(LOG_METHOD_FLAGS))
			{
				string owner = $"{type.FullName}.{method.Name}";

				if (method.GetCustomAttribute<LoggerMessageAttribute>() is { } standard)
				{
					Check(owner, standard.EventId, standard.EventName, ranges, idOwners, nameOwners, violations);
				}

				if (method.GetCustomAttribute<LocalizedLoggerMessageAttribute>() is { } localized)
				{
					Check(owner, localized.EventId, localized.EventName, ranges, idOwners, nameOwners, violations);
				}
			}
		}

		return violations;
	}

	private static void Check(string owner, int eventId, string? eventName, IReadOnlyList<LogEventRange> ranges, Dictionary<int, string> idOwners, Dictionary<string, string> nameOwners, List<string> violations)
	{
		if (eventId < 0)
		{
			violations.Add($"{owner} has no explicit event id.");
		}
		else
		{
			if (!idOwners.TryAdd(eventId, owner))
			{
				violations.Add($"{owner} reuses event id {eventId}, already used by {idOwners[eventId]}.");
			}

			if (!ranges.Any(range => range.Contains(eventId)))
			{
				violations.Add($"{owner} uses event id {eventId}, which is outside every declared range.");
			}
		}

		if (string.IsNullOrWhiteSpace(eventName))
		{
			violations.Add($"{owner} has no event name.");
		}
		else if (!nameOwners.TryAdd(eventName, owner))
		{
			violations.Add($"{owner} reuses event name '{eventName}', already used by {nameOwners[eventName]}.");
		}
	}
}
