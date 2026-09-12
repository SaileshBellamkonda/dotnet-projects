// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Templates.TextExtract;

/// <summary>
/// Cuts a sample into lines and tells the kind of each line.
/// </summary>
/// <remarks>
/// <para>
/// Lines end at LF, CR LF or a lone CR, as the engine reads them, and a final terminator does not add an empty line. The tests that tell a line from another are deliberately plain: a key starts with a
/// letter, has at most six words and forty-eight characters, and is followed by a colon or an equals sign and then white space or the end of the line, so that times, addresses and URLs are not keys.
/// </para>
/// </remarks>
internal static class SuggestionLines
{
	private const int MAX_KEY_CHARS = 48;
	private const int MAX_KEY_WORDS = 6;
	private const int MIN_SEPARATOR_MARKS = 3;
	private const string SEPARATOR_MARKS = "-=_+*~";
	private const string KEY_PUNCTUATION = "_-./()#";

	/// <summary>Cuts a sample into lines.</summary>
	/// <param name="sample">The sample.</param>
	/// <returns>The lines in order; empty when the sample is empty.</returns>
	internal static List<SuggestionLine> Split(string sample)
	{
		ArgumentNullException.ThrowIfNull(sample);

		List<SuggestionLine> lines = [];
		int start = 0;
		int index = 0;
		while (index < sample.Length)
		{
			char current = sample[index];
			if (current is '\n' or '\r')
			{
				lines.Add(Create(lines.Count, sample[start..index]));
				if (current == '\r' && index + 1 < sample.Length && sample[index + 1] == '\n')
				{
					index++;
				}

				start = index + 1;
			}

			index++;
		}

		if (start < sample.Length)
		{
			lines.Add(Create(lines.Count, sample[start..]));
		}

		return lines;
	}

	/// <summary>Tells whether a line can be the header of a table: a line of other text whose words have no digit and of which at least one word has a letter.</summary>
	/// <param name="line">The line.</param>
	/// <returns><see langword="true"/> for a line that reads like names of columns.</returns>
	internal static bool IsLabelLine(SuggestionLine line)
	{
		ArgumentNullException.ThrowIfNull(line);

		return line.Kind == SuggestionLine.LineKind.Other && !HasDigit(line) && line.Text.Any(char.IsLetter);
	}

	/// <summary>Tells whether the first line of a run of rows is a header although some of its words have digits: every word has a letter, and every line below holds a plain number (digits without a letter) under at least one word that has a digit.</summary>
	/// <param name="first">The first line of the run.</param>
	/// <param name="below">The other lines of the run, which have as many words as the first one; there is at least one.</param>
	/// <returns><see langword="true"/> when the line reads like names that include a digit.</returns>
	internal static bool IsNumberedHeader(SuggestionLine first, IReadOnlyList<SuggestionLine> below)
	{
		ArgumentNullException.ThrowIfNull(first);
		ArgumentNullException.ThrowIfNull(below);

		if (first.Tokens.Any(static token => !ContainsLetter(token)))
		{
			return false;
		}

		for (int column = 0; column < first.Tokens.Count; column++)
		{
			if (ContainsDigit(first.Tokens[column]) && below.All(line => IsPlainNumber(line.Tokens[column])))
			{
				return true;
			}
		}

		return false;
	}

	/// <summary>Tells whether any word of a line has a digit.</summary>
	/// <param name="line">The line.</param>
	/// <returns><see langword="true"/> when a digit occurs in the line.</returns>
	internal static bool HasDigit(SuggestionLine line)
	{
		ArgumentNullException.ThrowIfNull(line);

		return line.Text.Any(char.IsDigit);
	}

	/// <summary>Tells where each word of a line starts and how much white space stands in front of it.</summary>
	/// <param name="text">The text of the line.</param>
	/// <returns>For each word in order, the position of its first character and the number of white-space characters between the word before it, or the start of the line, and that position.</returns>
	internal static List<(int Start, int Gap)> Words(string text)
	{
		ArgumentNullException.ThrowIfNull(text);

		List<(int Start, int Gap)> words = [];
		int gap = 0;
		for (int index = 0; index < text.Length; index++)
		{
			if (char.IsWhiteSpace(text[index]))
			{
				gap++;
				continue;
			}

			if (index == 0 || gap > 0)
			{
				words.Add((index, gap));
			}

			gap = 0;
		}

		return words;
	}

	/// <summary>Cuts a line where two or more white-space characters follow each other.</summary>
	/// <param name="text">The text of the line.</param>
	/// <returns>The pieces, each with single spaces between its words; empty for a line without text.</returns>
	internal static List<string> SplitOnWideGaps(string text)
	{
		ArgumentNullException.ThrowIfNull(text);

		List<string> pieces = [];
		StringBuilder piece = new();
		int gap = 0;
		foreach (char character in text)
		{
			if (char.IsWhiteSpace(character))
			{
				gap++;
				continue;
			}

			if (piece.Length > 0)
			{
				if (gap >= 2)
				{
					pieces.Add(piece.ToString());
					piece.Clear();
				}
				else if (gap == 1)
				{
					piece.Append(' ');
				}
			}

			piece.Append(character);
			gap = 0;
		}

		if (piece.Length > 0)
		{
			pieces.Add(piece.ToString());
		}

		return pieces;
	}

	private static bool ContainsLetter(string word)
	{
		foreach (char character in word)
		{
			if (char.IsLetter(character))
			{
				return true;
			}
		}

		return false;
	}

	private static bool ContainsDigit(string word)
	{
		foreach (char character in word)
		{
			if (char.IsDigit(character))
			{
				return true;
			}
		}

		return false;
	}

	private static bool IsPlainNumber(string word)
	{
		bool digit = false;
		foreach (char character in word)
		{
			if (char.IsLetter(character))
			{
				return false;
			}

			digit |= char.IsDigit(character);
		}

		return digit;
	}

	private static SuggestionLine Create(int index, string raw)
	{
		string text = raw.TrimEnd();
		string[] tokens = text.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries);
		if (tokens.Length == 0)
		{
			return new SuggestionLine { Index = index, Kind = SuggestionLine.LineKind.Blank, Text = text, Tokens = tokens };
		}

		if (IsSeparator(text))
		{
			return new SuggestionLine { Index = index, Kind = SuggestionLine.LineKind.Separator, Text = text, Tokens = tokens };
		}

		if (TryParseKeyValue(text, out string key, out char separator, out string value))
		{
			return new SuggestionLine { Index = index, Kind = SuggestionLine.LineKind.KeyValue, Text = text, Tokens = tokens, Key = key, Separator = separator, Value = value };
		}

		return new SuggestionLine { Index = index, Kind = SuggestionLine.LineKind.Other, Text = text, Tokens = tokens };
	}

	private static bool IsSeparator(string text)
	{
		int marks = 0;
		foreach (char character in text)
		{
			if (char.IsWhiteSpace(character))
			{
				continue;
			}

			if (!SEPARATOR_MARKS.Contains(character, StringComparison.Ordinal))
			{
				return false;
			}

			marks++;
		}

		return marks >= MIN_SEPARATOR_MARKS;
	}

	private static bool TryParseKeyValue(string text, out string key, out char separator, out string value)
	{
		key = string.Empty;
		separator = default;
		value = string.Empty;

		int start = 0;
		while (char.IsWhiteSpace(text[start]))
		{
			start++;
		}

		int sign = text.AsSpan(start).IndexOfAny(':', '=');
		if (sign < 0)
		{
			return false;
		}

		int position = start + sign;
		if (position + 1 < text.Length && !char.IsWhiteSpace(text[position + 1]))
		{
			return false;
		}

		string candidate = text[start..position].TrimEnd();
		if (!IsKey(candidate))
		{
			return false;
		}

		key = string.Join(' ', candidate.Split(' ', StringSplitOptions.RemoveEmptyEntries));
		separator = text[position];
		value = text[(position + 1)..].Trim();
		return true;
	}

	private static bool IsKey(string candidate)
	{
		if (candidate.Length is 0 or > MAX_KEY_CHARS || !char.IsAsciiLetter(candidate[0]))
		{
			return false;
		}

		foreach (char character in candidate)
		{
			if (character != ' ' && !char.IsAsciiLetterOrDigit(character) && !KEY_PUNCTUATION.Contains(character, StringComparison.Ordinal))
			{
				return false;
			}
		}

		return candidate.Split(' ', StringSplitOptions.RemoveEmptyEntries).Length <= MAX_KEY_WORDS;
	}
}
