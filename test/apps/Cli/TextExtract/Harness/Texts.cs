// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Apps.Cli.TextExtract.Harness;

/// <summary>Small text helpers shared by the tests: UTF-8 without byte-order mark, line building and line splitting.</summary>
internal static class Texts
{
	/// <summary>Gets the encoding of every file the tests write: UTF-8 without a byte-order mark.</summary>
	/// <returns>The encoding.</returns>
	internal static UTF8Encoding Utf8()
	{
		return new UTF8Encoding(encoderShouldEmitUTF8Identifier: false);
	}

	/// <summary>Decodes bytes as UTF-8, failing on invalid input and keeping a byte-order mark as the character U+FEFF.</summary>
	/// <param name="bytes">The bytes.</param>
	/// <returns>The text.</returns>
	internal static string StrictUtf8(byte[] bytes)
	{
		ArgumentNullException.ThrowIfNull(bytes);
		return new UTF8Encoding(encoderShouldEmitUTF8Identifier: false, throwOnInvalidBytes: true).GetString(bytes);
	}

	/// <summary>Builds a text from lines, each ended by LF (the last one included).</summary>
	/// <param name="lines">The lines, without terminators.</param>
	/// <returns>The text.</returns>
	internal static string Lines(params ReadOnlySpan<string> lines)
	{
		StringBuilder builder = new();
		foreach (string line in lines)
		{
			builder.Append(line).Append('\n');
		}

		return builder.ToString();
	}

	/// <summary>Splits a text at LF only: the last piece is dropped when the text ends with LF (an empty text has no lines).</summary>
	/// <param name="text">The text.</param>
	/// <returns>The lines, a CR staying in its line.</returns>
	internal static IReadOnlyList<string> SplitLines(string text)
	{
		ArgumentNullException.ThrowIfNull(text);
		if (text.Length == 0)
		{
			return [];
		}

		List<string> lines = [.. text.Split('\n')];
		if (text.EndsWith('\n'))
		{
			lines.RemoveAt(lines.Count - 1);
		}

		return lines;
	}

	/// <summary>Writes a number in plain digits of the invariant culture.</summary>
	/// <param name="value">The number.</param>
	/// <returns>The text.</returns>
	internal static string Inv(int value)
	{
		return value.ToString(CultureInfo.InvariantCulture);
	}
}
