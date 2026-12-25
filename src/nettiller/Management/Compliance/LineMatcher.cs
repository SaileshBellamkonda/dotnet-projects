// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Management.Compliance;

/// <summary>What a pattern says about one line.</summary>
internal enum LineMatch
{
	/// <summary>The line does not match, whatever its masks hide.</summary>
	No,

	/// <summary>The line matches.</summary>
	Yes,

	/// <summary>An expression matches, and its match reads a mask: enough to fail a check, not to pass one.</summary>
	Uncertain,

	/// <summary>The line does not match, but it might if what a mask hides could be read.</summary>
	Hidden,
}

/// <summary>
/// Matches a literal or an expression against a redacted line.
/// </summary>
/// <remarks>
/// <para>
/// A literal matches from the start of a line, in whole words: the line may not go on with the last word of the literal, so <c>version 2</c> does not match
/// <c>version 20</c>. <c>&lt;redacted&gt;</c> takes a mask or the word that stands there, and <c>&lt;any&gt;</c> takes one word, which a mask is as well. Where the
/// literal asks for text and the line has a mask, or the line ends in a mask while the literal goes on, the line is undecided. A literal that asks for an empty
/// quoted value is the exception: a mask is never one, so the line does not match.
/// </para>
/// <para>
/// An expression cannot say what it needs of a masked line. Its match counts for a pass only when it reads no mask, and its silence counts only when it starts with
/// <c>^</c> and words that already differ from the line before the first mask.
/// </para>
/// </remarks>
internal static class LineMatcher
{
	private const string ANY = "<any>";

	/// <summary>Matches one line.</summary>
	/// <param name="literal">The literal, or <see langword="null"/>.</param>
	/// <param name="expression">The compiled expression; read when <paramref name="literal"/> is <see langword="null"/>.</param>
	/// <param name="line">The line.</param>
	/// <returns>What the pattern says about the line.</returns>
	internal static LineMatch Match(string? literal, System.Text.RegularExpressions.Regex? expression, EvaluatedLine line) =>
		literal is not null ? MatchLiteral(literal, line) : MatchExpression(expression!, line);

	private static LineMatch MatchLiteral(string literal, EvaluatedLine line)
	{
		string text = line.Text;

		// Where the content ends, without what a brace format or a quoted value puts after it.
		int contentEnd = text.AsSpan().TrimEnd(";{\"' \t").Length;
		bool endsMasked = line.Masks.Count > 0 && line.Masks[^1].End == contentEnd;

		int inLiteral = 0;
		int inLine = 0;
		bool endsInText = false;
		while (inLiteral < literal.Length)
		{
			ReadOnlySpan<char> asked = literal.AsSpan(inLiteral);
			int token = asked.StartsWith(ConfigRedactor.MASK, StringComparison.Ordinal) ? ConfigRedactor.MASK.Length
				: asked.StartsWith(ANY, StringComparison.Ordinal) ? ANY.Length : 0;
			if (token > 0)
			{
				int end = ValueEnd(line, inLine);
				if (end == inLine)
				{
					return Mismatch();
				}

				inLiteral += token;
				inLine = end;
				endsInText = false;
			}
			else if (inLine >= text.Length)
			{
				return Mismatch();
			}
			else if (MaskAt(line, inLine) is not null)
			{
				// Redaction leaves two quotes as they are, so no mask stands for an empty value.
				return asked.StartsWith("\"\"", StringComparison.Ordinal) || asked.StartsWith("''", StringComparison.Ordinal) ? LineMatch.No : LineMatch.Hidden;
			}
			else if (literal[inLiteral] != text[inLine])
			{
				// A quoted mask is a mask with quotes around it.
				return text[inLine] is '"' or '\'' && MaskAt(line, inLine + 1) is not null ? LineMatch.Hidden : Mismatch();
			}
			else
			{
				inLiteral++;
				inLine++;
				endsInText = true;
			}
		}

		// Whole words: the line must not go on with the last word of the literal. A value that <redacted> or <any> took is whole already.
		if (!endsInText || inLine >= text.Length || char.IsWhiteSpace(literal[^1]) || literal[^1] is ';' or '{' or '}' or '"' or '\'' or '>' or '[' or '(')
		{
			return LineMatch.Yes;
		}

		if (MaskAt(line, inLine) is not null)
		{
			return LineMatch.Hidden;
		}

		char next = text[inLine];
		return char.IsWhiteSpace(next) || next is ';' or '{' or '}' or '"' or '\'' or '<' or ']' or ')' ? LineMatch.Yes : LineMatch.No;

		LineMatch Mismatch() => endsMasked && inLine >= contentEnd ? LineMatch.Hidden : LineMatch.No;
	}

	// A literal asks this at every character, and a line can hold many masks, so they are searched by halves: they are in the order of the line.
	private static ConfigMask? MaskAt(EvaluatedLine line, int index)
	{
		int low = 0;
		int high = line.Masks.Count - 1;
		while (low <= high)
		{
			int middle = low + ((high - low) / 2);
			ConfigMask mask = line.Masks[middle];
			if (mask.Start == index)
			{
				return mask;
			}

			if (mask.Start < index)
			{
				low = middle + 1;
			}
			else
			{
				high = middle - 1;
			}
		}

		return null;
	}

	// The end of the one value at a place: a mask, a quoted string, or a word without the semicolon that closes a statement. The place itself when there is none.
	private static int ValueEnd(EvaluatedLine line, int start)
	{
		string text = line.Text;
		if (MaskAt(line, start) is { } mask)
		{
			return mask.End;
		}

		if (start >= text.Length)
		{
			return start;
		}

		if (text[start] is '"' or '\'')
		{
			int closing = text.IndexOf(text[start], start + 1);
			if (closing >= 0)
			{
				return closing + 1;
			}
		}

		int end = start;
		while (end < text.Length && !char.IsWhiteSpace(text[end]))
		{
			end++;
		}

		while (end > start && text[end - 1] == ';')
		{
			end--;
		}

		return end;
	}

	private static LineMatch MatchExpression(System.Text.RegularExpressions.Regex expression, EvaluatedLine line)
	{
		Match match = expression.Match(line.Text);
		if (line.Masks.Count == 0)
		{
			return match.Success ? LineMatch.Yes : LineMatch.No;
		}

		if (match.Success)
		{
			return line.Masks.Any(mask => match.Index < mask.End && match.Index + match.Length > mask.Start) ? LineMatch.Uncertain : LineMatch.Yes;
		}

		return StartsOtherwise(expression.ToString(), line.Text, line.Masks[0].Start) ? LineMatch.No : LineMatch.Hidden;
	}

	// Whether an expression asks, from the start of the line, for plain characters of which one differs from the line before its first mask.
	private static bool StartsOtherwise(string pattern, string text, int maskStart)
	{
		// An alternative outside every group would not be bound by the anchor. A comment, which takes '#' and '(?', can hold
		// parentheses that hide one from the count of the groups.
		if (pattern is not ['^', ..]
			|| (pattern.Contains('#', StringComparison.Ordinal) && pattern.Contains("(?", StringComparison.Ordinal))
			|| HasTopLevelAlternative(pattern))
		{
			return false;
		}

		int position = 0;
		for (int index = 1; index < pattern.Length && position < maskStart; index++, position++)
		{
			char asked = pattern[index];
			if (asked == '\\')
			{
				// An escaped letter or digit is a class or an assertion, not itself.
				if (index + 1 >= pattern.Length || char.IsAsciiLetterOrDigit(pattern[index + 1]))
				{
					return false;
				}

				asked = pattern[++index];
			}
			else if (".$^*+?()[]{}|".Contains(asked, StringComparison.Ordinal))
			{
				return false;
			}

			// A character that may be left out says nothing.
			if (index + 1 < pattern.Length && pattern[index + 1] is '*' or '?' or '{')
			{
				return false;
			}

			if (text[position] != asked)
			{
				return true;
			}
		}

		return false;
	}

	private static bool HasTopLevelAlternative(string pattern)
	{
		int groups = 0;
		bool inClass = false;
		for (int index = 0; index < pattern.Length; index++)
		{
			switch (pattern[index])
			{
				case '\\':
					index++;
					break;
				case '[' when !inClass:
					inClass = true;

					// A ']' that comes first in a class is one of its characters, so the class goes on.
					index += pattern.AsSpan(index + 1) is ['^', ']', ..] ? 2 : pattern.AsSpan(index + 1) is [']', ..] ? 1 : 0;
					break;
				case ']':
					inClass = false;
					break;
				case '(' when !inClass:
					groups++;
					break;
				case ')' when !inClass:
					groups--;
					break;
				case '|' when !inClass && groups <= 0:
					return true;
			}
		}

		return false;
	}
}
