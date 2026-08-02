// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Text;

namespace GoldBull.Json.JmesPath.Internal;

/// <content>
/// Community string functions; positions and widths count code points.
/// </content>
internal static partial class BuiltInFunctions
{
	private static Value Find(FunctionCall call, bool fromEnd)
	{
		int[] subject = CodePoints.Of(call.String(0));
		int[] search = CodePoints.Of(call.String(1));
		int start = call.Count > 2 ? Position(call.Integer(2), subject.Length) : 0;
		int end = call.Count > 3 ? Position(call.Integer(3), subject.Length) : subject.Length;
		if (search.Length == 0 || start >= end)
		{
			return Value.Null;
		}

		ReadOnlySpan<int> window = subject.AsSpan(start, end - start);
		call.Evaluator.Charge(TextSearch.Cost(window.Length, search.Length));
		int found = TextSearch.IndexOf(window, search, fromEnd);
		return found < 0 ? Value.Null : Integer(start + found);

		// A negative position counts from the end.
		static int Position(int position, int length)
			=> Math.Clamp(position < 0 ? position + length : position, 0, length);
	}

	private static Value Replace(FunctionCall call)
	{
		string subject = call.String(0);
		string search = call.String(1);
		string replacement = call.String(2);
		int count = call.Count > 3 ? NotNegative(call, 3) : int.MaxValue;

		// One pass counts the matches and another replaces them.
		call.Evaluator.Charge(TextSearch.Cost(subject.Length, search.Length) * 2);

		// An empty search matches before every code point and at the end.
		int matches = search.Length == 0
			? Math.Min(count, CodePoints.Count(subject) + 1)
			: Occurrences(subject, search, count);
		if (matches == 0)
		{
			return Value.String(subject);
		}

		// Counted before it is built, because the result may be far longer than what it is built from.
		long length = subject.Length + ((long)matches * (replacement.Length - search.Length));
		call.Evaluator.Charge(length);
		StringBuilder result = new((int)Math.Min(length, int.MaxValue));
		int copied = 0;
		for (; matches > 0; matches--)
		{
			// The empty search matches at the position itself, and then one code point is copied.
			int found = IndexFrom(subject, search, copied);
			result.Append(subject, copied, found - copied).Append(replacement);
			copied = found + search.Length;
			if (search.Length == 0 && copied < subject.Length)
			{
				int units = char.IsSurrogatePair(subject, copied) ? 2 : 1;
				result.Append(subject, copied, units);
				copied += units;
			}
		}

		return Value.String(result.Append(subject, copied, subject.Length - copied).ToString());

		static int Occurrences(string subject, string search, int most)
		{
			int found = 0;
			for (int index = 0; found < most && (index = IndexFrom(subject, search, index)) >= 0; index += search.Length)
			{
				found++;
			}

			return found;
		}
	}

	// The ordinal place of the first match at or after a position; -1 when there is none.
	private static int IndexFrom(string subject, string search, int start)
	{
		int found = TextSearch.IndexOf(subject.AsSpan(start), search.AsSpan());
		return found < 0 ? -1 : start + found;
	}

	private static Value Split(FunctionCall call)
	{
		string subject = call.String(0);
		string separator = call.String(1);
		int count = call.Count > 2 ? NotNegative(call, 2) : int.MaxValue;
		call.Evaluator.Charge(subject.Length);

		string[] parts;
		if (count == 0)
		{
			parts = [subject];
		}
		else if (separator.Length > 0)
		{
			List<string> pieces = [];
			int start = 0;
			for (int found; pieces.Count < count && (found = IndexFrom(subject, separator, start)) >= 0; start = found + separator.Length)
			{
				pieces.Add(subject[start..found]);
			}

			pieces.Add(subject[start..]);
			parts = [.. pieces];
		}
		else
		{
			// An empty separator splits between code points; what follows the last split stays whole.
			List<string> pieces = [];
			int taken = 0;
			while (taken < subject.Length && pieces.Count < count)
			{
				int units = char.IsSurrogatePair(subject, taken) ? 2 : 1;
				pieces.Add(subject.Substring(taken, units));
				taken += units;
			}

			if (taken < subject.Length)
			{
				pieces.Add(subject[taken..]);
			}

			parts = [.. pieces];
		}

		return Produced(call, [.. parts.Select(Value.String)]);
	}

	private static Value Trim(FunctionCall call, bool atStart, bool atEnd)
	{
		string subject = call.String(0);
		string characters = call.Count > 1 ? call.String(1) : string.Empty;
		if (characters.Length == 0)
		{
			// Without characters to trim, white space goes.
			string trimmed = atStart ? subject.TrimStart() : subject;
			return Produced(call, atEnd ? trimmed.TrimEnd() : trimmed);
		}

		HashSet<int> trim = [.. CodePoints.Of(characters)];
		int[] codePoints = CodePoints.Of(subject);
		int start = 0;
		int end = codePoints.Length;
		while (atStart && start < end && trim.Contains(codePoints[start]))
		{
			start++;
		}

		while (atEnd && end > start && trim.Contains(codePoints[end - 1]))
		{
			end--;
		}

		return Produced(call, CodePoints.ToText(codePoints.AsSpan(start, end - start)));
	}

	private static Value Pad(FunctionCall call, bool atStart)
	{
		string subject = call.String(0);
		int width = NotNegative(call, 1);
		string padding = call.Count > 2 ? call.String(2) : " ";
		if (CodePoints.Count(padding) != 1)
		{
			throw JmesPathErrors.InvalidValue($"The function '{call.Name}' pads with one character.");
		}

		int missing = width - CodePoints.Count(subject);
		if (missing <= 0)
		{
			return Value.String(subject);
		}

		// Counted before it is built: the width is a number of the expression.
		long length = subject.Length + ((long)missing * padding.Length);
		call.Evaluator.Charge(length);
		StringBuilder result = new((int)Math.Min(length, int.MaxValue));
		if (!atStart)
		{
			result.Append(subject);
		}

		for (; missing > 0; missing--)
		{
			result.Append(padding);
		}

		return Value.String(atStart ? result.Append(subject).ToString() : result.ToString());
	}

	[SuppressMessage("Globalization", "CA1308:Normalize strings to uppercase", Justification = "The function lowers case; nothing is normalized for a comparison.")]
	private static Value Lower(FunctionCall call)
		=> Produced(call, call.String(0).ToLowerInvariant());

	private static Value Upper(FunctionCall call)
		=> Produced(call, call.String(0).ToUpperInvariant());

	private static int NotNegative(FunctionCall call, int index)
	{
		int value = call.Integer(index);
		return value >= 0 ? value : throw JmesPathErrors.InvalidValue($"The function '{call.Name}' takes no negative number here.");
	}
}
