// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Core.Engine;

/// <summary>
/// Replaces the line ends of a text by one separator, with the line ends of the engine or with the ones a platform names.
/// </summary>
internal static class TerminalTextLineEnds
{
	private const char CARRIAGE_RETURN = '\r';

	/// <summary>Replaces each line end of a text by the separator.</summary>
	/// <param name="text">The text.</param>
	/// <param name="separator">What a line end becomes.</param>
	/// <param name="sequences">The line ends of a platform, which replace the built-in one; <see langword="null"/> for the built-in one. Its empty matches are ignored.</param>
	/// <returns>The text with its line ends replaced; <paramref name="text"/> itself when nothing changes.</returns>
	/// <exception cref="RegexMatchTimeoutException"><paramref name="sequences"/> ran out of match time.</exception>
	/// <remarks>
	/// <para>
	/// A carriage return that no line end takes starts the line again, as a device does to repaint it. Each such return becomes the separator too, so that what is repainted is never glued to what it covers.
	/// </para>
	/// </remarks>
	internal static string Replace(string text, string separator, Regex? sequences)
	{
		StringBuilder result = new(text.Length);
		int copied = 0;
		if (sequences is null)
		{
			TerminalTextLineEndScanner scanner = new(text);
			while (scanner.MoveNext())
			{
				AppendBetween(result, text.AsSpan(copied, scanner.Start - copied), separator);
				_ = result.Append(separator);
				copied = scanner.Start + scanner.Length;
			}
		}
		else
		{
			foreach (ValueMatch match in sequences.EnumerateMatches(text))
			{
				if (match.Length > 0)
				{
					AppendBetween(result, text.AsSpan(copied, match.Index - copied), separator);
					_ = result.Append(separator);
					copied = match.Index + match.Length;
				}
			}
		}

		AppendBetween(result, text.AsSpan(copied), separator);
		return result.Equals(text.AsSpan()) ? text : result.ToString();
	}

	// The text between two line ends: no line end took a return in it, so each one breaks the line on its own. One pass keeps the returns that a separator holds out of it.
	private static void AppendBetween(StringBuilder result, ReadOnlySpan<char> between, string separator)
	{
		for (int at = between.IndexOf(CARRIAGE_RETURN); at >= 0; at = between.IndexOf(CARRIAGE_RETURN))
		{
			_ = result.Append(between[..at]).Append(separator);
			between = between[(at + 1)..];
		}

		_ = result.Append(between);
	}
}
