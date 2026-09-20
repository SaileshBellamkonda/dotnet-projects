// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Testing;

/// <summary>
/// The text of the diff that a <see cref="ReplayMismatchException"/> carries: the line that was expected and the line that was written, masked, cut and with the control characters written as escapes, so that no secret and no raw control character is in it.
/// </summary>
internal static class ReplayDiff
{
	/// <summary>The most characters of a line that the diff shows; a longer line is cut and ends in a mark.</summary>
	private const int MAX_LINE_LENGTH = 100;

	private const string CUT_MARK = "...";

	private const string NOTHING_EXPECTED = "(no more writes were recorded)";

	/// <summary>Writes the diff of a mismatch in strict or tolerant mode.</summary>
	/// <param name="mode">The mode of the replay.</param>
	/// <param name="expected">The compared text of the recorded writes.</param>
	/// <param name="actual">The compared text that the session wrote, up to and including the character that differs.</param>
	/// <param name="position">The position of the first character in which the two differ, or of the first character that the recording does not have; it is less than the length of <paramref name="actual"/>.</param>
	/// <param name="writesAccepted">How many writes were accepted before the one that differs.</param>
	/// <param name="masker">The masker of the connection.</param>
	/// <returns>The message: a header, the expected line, the line that was written, and where they differ (line and column in the compared text).</returns>
	internal static string Stream(ReplayMode mode, string expected, string actual, int position, int writesAccepted, SecretMasker masker)
	{
		int lineStart = position == 0 ? 0 : actual.LastIndexOf('\n', position - 1) + 1;
		int line = actual.AsSpan(0, position).Count('\n') + 1;
		int column = position - lineStart + 1;
		string expectedLine = position < expected.Length ? LineFrom(expected, lineStart, position, masker) : NOTHING_EXPECTED;
		string actualLine = LineFrom(actual, lineStart, position, masker);

		return string.Create(
			CultureInfo.InvariantCulture,
			$"{Header(mode, writesAccepted)}\n- expected: {expectedLine}\n+ actual:   {actualLine}\n  first difference at line {line}, column {column}");
	}

	/// <summary>Writes the diff of a mismatch in fuzzy mode.</summary>
	/// <param name="command">The line that no recorded line matches, as it was compared.</param>
	/// <param name="writesAccepted">How many writes were accepted before the one that differs.</param>
	/// <param name="unused">How many recorded lines no written line has matched yet.</param>
	/// <param name="total">How many lines the recording holds.</param>
	/// <param name="timedOut"><see langword="true"/> when a template took too long to match the line, so the line was not matched at all.</param>
	/// <param name="masker">The masker of the connection.</param>
	/// <returns>The message: a header, the line that was written, and why it was not matched.</returns>
	internal static string Fuzzy(string command, int writesAccepted, int unused, int total, bool timedOut, SecretMasker masker)
	{
		string reason = timedOut
			? "matching it against a recorded line took too long."
			: string.Create(CultureInfo.InvariantCulture, $"no recorded line matches it; recorded lines left unused: {unused} of {total}.");

		return string.Create(CultureInfo.InvariantCulture, $"{Header(ReplayMode.Fuzzy, writesAccepted)}\n+ actual:   {Render(command, masker)}\n  {reason}");
	}

	private static string Header(ReplayMode mode, int writesAccepted)
	{
		string name = mode switch
		{
			ReplayMode.Strict => "strict",
			ReplayMode.Tolerant => "tolerant",
			_ => "fuzzy",
		};

		return string.Create(CultureInfo.InvariantCulture, $"Replay mismatch ({name} mode); writes accepted so far: {writesAccepted}.");
	}

	// The line of the text that starts at lineStart and holds the position: up to the next line feed at or after the position, or to the end of the text.
	private static string LineFrom(string text, int lineStart, int position, SecretMasker masker)
	{
		int lineEnd = text.IndexOf('\n', position);
		return Render(text[lineStart..(lineEnd < 0 ? text.Length : lineEnd)], masker);
	}

	// Masks the text with the secrets of the connection and the rules for the secrets of a configuration, cuts it, and writes its control characters as escapes. The text is masked whole, before it is cut, so a secret that the cut would split is still masked.
	private static string Render(string line, SecretMasker masker)
	{
		string masked = masker.MaskConfig(line);
		string cut = masked.Length > MAX_LINE_LENGTH ? masked[..MAX_LINE_LENGTH] + CUT_MARK : masked;

		StringBuilder text = new(cut.Length);
		foreach (char character in cut)
		{
			_ = character switch
			{
				'\\' => text.Append("\\\\"),
				'\r' => text.Append("\\r"),
				'\t' => text.Append("\\t"),
				'\u001b' => text.Append("\\e"),
				< ' ' or '\u007f' => text.Append("\\x").Append(((int)character).ToString("X2", CultureInfo.InvariantCulture)),
				_ => text.Append(character),
			};
		}

		return text.ToString();
	}
}
