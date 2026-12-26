// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Workflow;

/// <summary>
/// Decides which workflow and entity names a list of name patterns allows.
/// </summary>
/// <remarks>
/// In a pattern, <c>*</c> matches any run of characters, including none, and <c>?</c> matches exactly one character,
/// counted as a Unicode code point, so a surrogate pair is one character. Every other character, <c>%</c>, <c>_</c>
/// and <c>\</c> included, stands for itself. A pattern has to match the whole name, and the comparison is ordinal and
/// case-sensitive.
/// <para>
/// A list that holds the pattern <c>*</c> is unrestricted and allows every name. An empty list allows nothing. A
/// restricted list never allows <see cref="ENTITY_CALL_WORKFLOW_NAME"/> or <see cref="EVENT_RELAY_WORKFLOW_NAME"/>,
/// whatever its patterns say, because neither name tells which entity or instance an execution acts on.
/// </para>
/// <para>
/// A <see langword="null"/> entry in a list is not a pattern: it matches nothing and is skipped wherever it stands, so the
/// answer never depends on the order of the list.
/// </para>
/// </remarks>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "UPPER_SNAKE_CASE is this repository's mandated constant-field style (docs/dev/code-standards.md).")]
public static class WorkflowNamePatterns
{
	/// <summary>The built-in workflow name of an entity call, which no restricted list allows.</summary>
	public const string ENTITY_CALL_WORKFLOW_NAME = "Workflow/EntityCall";

	/// <summary>The built-in workflow name of the event relay, which no restricted list allows.</summary>
	public const string EVENT_RELAY_WORKFLOW_NAME = "Workflow/EventRelay";

	/// <summary>Reports whether a list of patterns places no restriction on names.</summary>
	/// <param name="patterns">The name patterns.</param>
	/// <returns><see langword="true"/> if <paramref name="patterns"/> holds the pattern <c>*</c>; otherwise <see langword="false"/>. A <see langword="null"/> entry is ignored.</returns>
	/// <exception cref="ArgumentNullException"><paramref name="patterns"/> is <see langword="null"/>.</exception>
	public static bool IsUnrestricted(IReadOnlyList<string> patterns)
	{
		ArgumentNullException.ThrowIfNull(patterns);

		for (int index = 0; index < patterns.Count; index++)
		{
			if (patterns[index] is "*")
			{
				return true;
			}
		}

		return false;
	}

	/// <summary>Reports whether a list of patterns allows a name.</summary>
	/// <param name="patterns">The name patterns.</param>
	/// <param name="name">The workflow or entity name.</param>
	/// <returns><see langword="true"/> if the name is allowed; otherwise <see langword="false"/>. A <see langword="null"/> entry in <paramref name="patterns"/> matches nothing and is skipped.</returns>
	/// <exception cref="ArgumentNullException"><paramref name="patterns"/> or <paramref name="name"/> is <see langword="null"/>.</exception>
	public static bool IsAllowed(IReadOnlyList<string> patterns, string name)
	{
		ArgumentNullException.ThrowIfNull(patterns);
		ArgumentNullException.ThrowIfNull(name);

		if (IsUnrestricted(patterns))
		{
			return true;
		}

		if (name is ENTITY_CALL_WORKFLOW_NAME or EVENT_RELAY_WORKFLOW_NAME)
		{
			return false;
		}

		for (int index = 0; index < patterns.Count; index++)
		{
			if (patterns[index] is { } pattern && Matches(pattern, name))
			{
				return true;
			}
		}

		return false;
	}

	/// <summary>Reports whether a list of patterns allows every effective name of an execution.</summary>
	/// <param name="patterns">The name patterns.</param>
	/// <param name="name">The name of the execution.</param>
	/// <param name="instanceId">The instance id of the execution.</param>
	/// <returns><see langword="true"/> if every effective name is allowed; otherwise <see langword="false"/>.</returns>
	/// <exception cref="ArgumentNullException"><paramref name="patterns"/>, <paramref name="name"/> or <paramref name="instanceId"/> is <see langword="null"/>.</exception>
	/// <remarks>
	/// The effective names are <paramref name="name"/> and, when <paramref name="instanceId"/> is an entity id (see
	/// <see cref="EntityInstanceId"/>), the entity name inside it.
	/// </remarks>
	public static bool IsExecutionAllowed(IReadOnlyList<string> patterns, string name, string instanceId)
	{
		ArgumentNullException.ThrowIfNull(patterns);
		ArgumentNullException.ThrowIfNull(name);
		ArgumentNullException.ThrowIfNull(instanceId);

		return IsAllowed(patterns, name)
			&& (!EntityInstanceId.TryParse(instanceId, out string? entityName, out _) || IsAllowed(patterns, entityName));
	}

	// Two cursors and one remembered '*', so the cost is at most the product of the two lengths. A regular expression
	// built from a pattern could backtrack without limit on hostile input.
	private static bool Matches(string pattern, string name)
	{
		int patternIndex = 0;
		int nameIndex = 0;
		int afterStar = -1;
		int starEnd = 0;

		while (nameIndex < name.Length)
		{
			if (patternIndex < pattern.Length && pattern[patternIndex] == '*')
			{
				afterStar = ++patternIndex;
				starEnd = nameIndex;
				continue;
			}

			int nameWidth = CodePointWidth(name, nameIndex);

			if (patternIndex < pattern.Length)
			{
				int patternWidth = CodePointWidth(pattern, patternIndex);

				if (pattern[patternIndex] == '?'
					|| name.AsSpan(nameIndex, nameWidth).SequenceEqual(pattern.AsSpan(patternIndex, patternWidth)))
				{
					patternIndex += patternWidth;
					nameIndex += nameWidth;
					continue;
				}
			}

			if (afterStar < 0)
			{
				return false;
			}

			// Let the last '*' take one more character and try the rest of the pattern again.
			starEnd += CodePointWidth(name, starEnd);
			nameIndex = starEnd;
			patternIndex = afterStar;
		}

		while (patternIndex < pattern.Length && pattern[patternIndex] == '*')
		{
			patternIndex++;
		}

		return patternIndex == pattern.Length;
	}

	private static int CodePointWidth(string value, int index)
		=> char.IsHighSurrogate(value[index]) && index + 1 < value.Length && char.IsLowSurrogate(value[index + 1]) ? 2 : 1;
}
