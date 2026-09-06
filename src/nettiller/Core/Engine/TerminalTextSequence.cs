// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Core.Engine;

/// <summary>The control sequence found at an escape character.</summary>
/// <param name="Kind">What the sequence is.</param>
/// <param name="Length">The number of characters of the sequence.</param>
/// <param name="Count">The number of lines the sequence asks for.</param>
internal readonly record struct TerminalTextSequence(TerminalTextSequenceKind Kind, int Length, int Count)
{
	// A terminal cannot show more inserted lines than it has rows, and this is the height of the terminal a session asks for by default (TerminalSpec.PtyRows). The cap keeps one short sequence from asking for
	// gigabytes where the text is cleaned without an output limit.
	private const int MAX_INSERTED_LINES = 1000;

	private const char CONTROL_SEQUENCE_OPENING = '[';

	private const char NEXT_LINE_FINAL = 'E';

	private const char INSERT_LINE_FINAL = 'L';

	/// <summary>Reads the sequence that starts at an escape character.</summary>
	/// <param name="text">The text.</param>
	/// <param name="escapeIndex">The index of the escape character in <paramref name="text"/>.</param>
	/// <returns>The sequence; <see cref="TerminalTextSequenceKind.None"/> with no length when the characters there are neither a complete control sequence (ECMA-48 CSI) nor the next-line escape.</returns>
	internal static TerminalTextSequence Read(ReadOnlySpan<char> text, int escapeIndex)
	{
		ReadOnlySpan<char> introducer = text[(escapeIndex + 1)..];
		if (introducer.IsEmpty)
		{
			return default;
		}

		if (introducer[0] == NEXT_LINE_FINAL)
		{
			return new TerminalTextSequence(TerminalTextSequenceKind.NextLine, 2, 1);
		}

		if (introducer[0] != CONTROL_SEQUENCE_OPENING)
		{
			return default;
		}

		// The grammar of ECMA-48: parameter characters (0x30 to 0x3F), intermediate characters (0x20 to 0x2F), one final character (0x40 to 0x7E).
		ReadOnlySpan<char> body = introducer[1..];
		int parameterLength = body.IndexOfAnyExceptInRange('0', '?');
		if (parameterLength < 0)
		{
			return default;
		}

		int intermediateLength = body[parameterLength..].IndexOfAnyExceptInRange(' ', '/');
		if (intermediateLength < 0)
		{
			return default;
		}

		int finalIndex = parameterLength + intermediateLength;
		char final = body[finalIndex];
		if (final is < '@' or > '~')
		{
			return default;
		}

		// The escape character, the opening bracket and the final character are the three that the index leaves out.
		int length = finalIndex + 3;
		ReadOnlySpan<char> parameters = body[..parameterLength];

		// Intermediate characters, or a parameter that starts with one of < = > ?, make it another function than the one the final character alone names.
		bool standard = intermediateLength == 0 && (parameters.IsEmpty || parameters[0] < '<');
		return final == INSERT_LINE_FINAL && standard
			? new TerminalTextSequence(TerminalTextSequenceKind.InsertLine, length, LineCount(parameters))
			: new TerminalTextSequence(TerminalTextSequenceKind.Removed, length, 0);
	}

	// The first parameter; a sequence without one, or with zero, means one line.
	private static int LineCount(ReadOnlySpan<char> parameters)
	{
		int count = 0;
		foreach (char current in parameters)
		{
			if (!char.IsAsciiDigit(current))
			{
				break;
			}

			count = Math.Min(MAX_INSERTED_LINES, (count * 10) + (current - '0'));
		}

		return Math.Max(1, count);
	}
}
