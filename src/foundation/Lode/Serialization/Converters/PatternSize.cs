// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Lode.Serialization.Converters;

/// <summary>
/// The size of a pattern with its repetitions written out, found without building anything.
/// </summary>
internal static class PatternSize
{
	/// <summary>Measures a pattern: one for each character, class or escape, a repeated item as often as its largest count.</summary>
	/// <param name="pattern">The pattern, which need not be valid.</param>
	/// <param name="ignoreWhitespace">Whether white space and comments are no part of the pattern.</param>
	/// <param name="limit">The size beyond which the exact number does not matter.</param>
	/// <returns>The size, at most one more than <paramref name="limit"/>.</returns>
	public static long Measure(string pattern, bool ignoreWhitespace, long limit)
	{
		long cap = limit + 1;

		// The open groups are in a list, not on the call stack: each holds the size before it, that of the item before it,
		// and whether white space was ignored there, which an option inside the group can change until the group ends.
		List<(long Total, long Last, bool IgnoreWhitespace)> open = [];
		long total = 0;
		long last = 0;
		int index = 0;
		while (index < pattern.Length)
		{
			char current = pattern[index];
			if (ignoreWhitespace && current is ' ' or '\t' or '\n' or '\f' or '\r')
			{
				index++;
			}
			else if (ignoreWhitespace && current == '#')
			{
				int end = pattern.IndexOf('\n', index);
				index = end < 0 ? pattern.Length : end + 1;
			}
			else if (current == '(' && pattern.AsSpan(index).StartsWith("(?#"))
			{
				int end = pattern.IndexOf(')', index);
				index = end < 0 ? pattern.Length : end + 1;
			}
			else if (current == '(')
			{
				bool inner = ignoreWhitespace;
				int next = SkipGroupPrefix(pattern, index + 1, ref inner, out bool optionsOnly);

				// Options that stand alone open no group: they hold until the group around them ends.
				if (!optionsOnly)
				{
					open.Add((total, last, ignoreWhitespace));
					total = 0;
					last = 0;
				}

				ignoreWhitespace = inner;
				index = next;
			}
			else if (current == ')' && open.Count > 0)
			{
				long group = total;
				total = Math.Min(open[^1].Total + group, cap);
				last = group;
				ignoreWhitespace = open[^1].IgnoreWhitespace;
				open.RemoveAt(open.Count - 1);
				index++;
			}
			else if (current == '{' && TryReadRepeat(pattern, index, cap, out long count, out int next))
			{
				long repeated = last > 0 && count > cap / last ? cap : last * count;
				total = Math.Min(total - last + repeated, cap);
				last = repeated;
				index = next;
			}
			else
			{
				index = current switch
				{
					'\\' => SkipEscape(pattern, index),
					'[' => SkipClass(pattern, index),
					_ => index + 1,
				};

				// A quantifier without a count, and its lazy mark, repeat nothing that is counted.
				if (current is not ('*' or '+' or '?'))
				{
					total = Math.Min(total + 1, cap);
					last = 1;
				}
			}
		}

		// Groups left open make the pattern invalid; their sizes still count.
		return open.Aggregate(total, (sum, group) => Math.Min(sum + group.Total, cap));
	}

	// The marks of a group, such as ?: or ?<name>, are no items. Inline options may change how white space is read.
	private static int SkipGroupPrefix(string pattern, int index, ref bool ignoreWhitespace, out bool optionsOnly)
	{
		optionsOnly = false;
		if (index >= pattern.Length || pattern[index] != '?')
		{
			return index;
		}

		index++;
		if (index < pattern.Length && pattern[index] is '<' or '\'' && index + 1 < pattern.Length && pattern[index + 1] is not ('=' or '!'))
		{
			int end = pattern.IndexOf(pattern[index] == '<' ? '>' : '\'', index + 1);
			return end < 0 ? pattern.Length : end + 1;
		}

		// Option letters, then the one mark that ends the prefix.
		bool enable = true;
		while (index < pattern.Length && pattern[index] is 'i' or 'm' or 'n' or 's' or 'x' or 'I' or 'M' or 'N' or 'S' or 'X' or '-' or '+')
		{
			if (pattern[index] is '-' or '+')
			{
				enable = pattern[index] == '+';
			}
			else if (pattern[index] is 'x' or 'X')
			{
				ignoreWhitespace = enable;
			}

			index++;
		}

		if (index < pattern.Length && pattern[index] == ')')
		{
			optionsOnly = true;
			return index + 1;
		}

		if (index < pattern.Length && pattern[index] == '<')
		{
			index++;
		}

		return index < pattern.Length && pattern[index] is ':' or '=' or '!' or '>' ? index + 1 : index;
	}

	private static int SkipEscape(string pattern, int index)
	{
		if (index + 1 >= pattern.Length)
		{
			return pattern.Length;
		}

		int next = index + 2;
		return pattern[index + 1] switch
		{
			'x' => Math.Min(next + 2, pattern.Length),
			'u' => Math.Min(next + 4, pattern.Length),
			'c' => Math.Min(next + 1, pattern.Length),
			'p' or 'P' when next < pattern.Length && pattern[next] == '{' => After(pattern, '}', next),
			'k' when next < pattern.Length && pattern[next] is '<' or '\'' => After(pattern, pattern[next] == '<' ? '>' : '\'', next + 1),
			_ => next,
		};
	}

	private static int After(string pattern, char closer, int index)
	{
		int end = pattern.IndexOf(closer, index);
		return end < 0 ? pattern.Length : end + 1;
	}

	// A class, with the classes subtracted from it, is one item. It is read in the order in which the engine reads it, since
	// where it ends decides what is counted after it.
	private static int SkipClass(string pattern, int index)
	{
		int depth = 0;
		bool first = false;
		bool range = false;
		while (index < pattern.Length)
		{
			char current = pattern[index];
			bool escaped = current == '\\';
			if (depth == 0)
			{
				index = OpenClass(pattern, index);
				depth = 1;
				first = true;
				continue;
			}

			if (current == ']' && !first)
			{
				index++;
				range = false;
				if (--depth == 0)
				{
					break;
				}

				continue;
			}

			bool opening = first;
			first = false;
			if (escaped)
			{
				bool shorthand = index + 1 < pattern.Length && pattern[index + 1] is 'd' or 'D' or 's' or 'S' or 'w' or 'W' or 'p' or 'P';
				index = SkipEscape(pattern, index);
				if (shorthand)
				{
					continue;
				}
			}
			else
			{
				index++;
			}

			bool subtraction = false;
			if (range)
			{
				range = false;
				subtraction = current == '[' && !escaped;
			}
			else if (index + 1 < pattern.Length && pattern[index] == '-' && pattern[index + 1] != ']')
			{
				range = true;
				index++;
			}
			else if (current == '-' && !escaped && !opening && index < pattern.Length && pattern[index] == '[')
			{
				subtraction = true;
				index++;
			}

			if (subtraction)
			{
				// The bracket has been read; a caret after it negates the inner class.
				index = OpenClass(pattern, index - 1);
				depth++;
				first = true;
			}
		}

		return index;
	}

	private static int OpenClass(string pattern, int index)
		=> index + 1 < pattern.Length && pattern[index + 1] == '^' ? index + 2 : index + 1;

	// {n}, {n,} or {n,m}; anything else is literal text.
	private static bool TryReadRepeat(string pattern, int index, long cap, out long count, out int next)
	{
		int position = index + 1;
		count = 0;
		next = index;
		if (!TryReadNumber(pattern, ref position, cap, out long low))
		{
			return false;
		}

		count = low;
		if (position < pattern.Length && pattern[position] == ',')
		{
			position++;
			if (TryReadNumber(pattern, ref position, cap, out long high))
			{
				count = Math.Max(low, high);
			}
		}

		if (position >= pattern.Length || pattern[position] != '}')
		{
			return false;
		}

		next = position + 1;
		return true;
	}

	private static bool TryReadNumber(string pattern, ref int position, long cap, out long number)
	{
		int start = position;
		number = 0;
		while (position < pattern.Length && char.IsAsciiDigit(pattern[position]))
		{
			number = Math.Min((number * 10) + (pattern[position] - '0'), cap);
			position++;
		}

		return position > start;
	}
}
