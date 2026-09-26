// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Diagnostics.CodeAnalysis;
using System.Text;

namespace GoldBull.Apps.Cli.TextExtract.Import;

/// <summary>
/// Expands the command-completion groups <c>[[rst]]</c> of a legacy index command.
/// </summary>
/// <remarks>
/// <para>
/// <c>pq[[rst]]</c> expands to <c>pq(r(s(t)?)?)?</c>: each character of the bracketed text opens an optional group nested in
/// the previous one, so any left-to-right prefix of the text may be typed. The text inside is taken literally. An empty
/// group, a nested group, an unclosed <c>[[</c> and a <c>]]</c> that closes nothing cannot be expanded.
/// </para>
/// </remarks>
internal static class LegacyCompletionExpander
{
	private const string OPENING = "[[";
	private const string CLOSING = "]]";
	private const int STACK_BUFFER_CHARS = 256;

	/// <summary>
	/// Expands every completion group of a command.
	/// </summary>
	/// <param name="command">The command field of the index.</param>
	/// <param name="expanded">The command with its groups expanded, when the call succeeds.</param>
	/// <returns><see langword="false"/> when a group is empty, nested or unbalanced.</returns>
	internal static bool TryExpand(string command, [NotNullWhen(true)] out string? expanded)
	{
		expanded = null;
		StringBuilder output = new(command.Length + 16);
		int index = 0;
		while (index < command.Length)
		{
			if (string.CompareOrdinal(command, index, OPENING, 0, OPENING.Length) == 0)
			{
				int close = command.IndexOf(CLOSING, index + OPENING.Length, StringComparison.Ordinal);
				if (close < 0)
				{
					return false;
				}

				string inner = command.Substring(index + OPENING.Length, close - index - OPENING.Length);
				if (inner.Length == 0 || inner.Contains(OPENING, StringComparison.Ordinal))
				{
					return false;
				}

				AppendGroup(output, inner);
				index = close + CLOSING.Length;
			}
			else if (string.CompareOrdinal(command, index, CLOSING, 0, CLOSING.Length) == 0)
			{
				return false;
			}
			else
			{
				output.Append(command[index]);
				index++;
			}
		}

		expanded = output.ToString();
		return true;
	}

	/// <summary>
	/// Appends the expansion of one completion group, built from its last character outward.
	/// </summary>
	/// <param name="output">The text being built.</param>
	/// <param name="inner">The text between <c>[[</c> and <c>]]</c>; a surrogate pair counts as one character.</param>
	/// <remarks>
	/// The expansion has a fixed length, so it is written into one buffer starting at the innermost group: every step takes
	/// the next character towards the front of <paramref name="inner"/> and wraps what is written so far in one more optional
	/// group. No recursion is needed, so the depth does not depend on the length of the group.
	/// </remarks>
	private static void AppendGroup(StringBuilder output, string inner)
	{
		int units = inner.Length;
		for (int i = 1; i < inner.Length; i++)
		{
			if (char.IsSurrogatePair(inner[i - 1], inner[i]))
			{
				units--;
			}
		}

		int total = inner.Length + (3 * units);
		Span<char> group = total <= STACK_BUFFER_CHARS ? stackalloc char[STACK_BUFFER_CHARS] : new char[total];
		group = group[..total];

		int open = inner.Length + units;
		int close = open;
		int end = inner.Length;
		while (end > 0)
		{
			int length = end >= 2 && char.IsSurrogatePair(inner[end - 2], inner[end - 1]) ? 2 : 1;
			end -= length;
			open -= length + 1;
			group[open] = '(';
			inner.AsSpan(end, length).CopyTo(group[(open + 1)..]);
			group[close] = ')';
			group[close + 1] = '?';
			close += 2;
		}

		output.Append(group);
	}
}
