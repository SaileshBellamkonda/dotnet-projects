// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Core.Engine;

/// <content>
/// The prompt of several lines: where it starts in a text.
/// </content>
internal sealed partial class PromptState
{
	// A prompt block is a few lines at most; looking at this many characters at the end of a text is enough, and keeps the cost of a check independent of the size of the output.
	private const int BLOCK_WINDOW = 4096;

	/// <summary>Finds where the prompt block at the end of a text starts.</summary>
	/// <param name="text">The text, which ends with the prompt when a prompt block is there.</param>
	/// <returns>
	/// The index of the first character of the block, when the prompt pattern of the platform matches at the end of the text, starts at the start of a line, and spans more than one line;
	/// otherwise <c>-1</c>: a prompt of one line is no block, and neither is a match that begins in the middle of a line.
	/// </returns>
	/// <exception cref="ArgumentNullException"><paramref name="text"/> is <see langword="null"/>.</exception>
	/// <remarks>Only the end of the text is searched, from the start of a line, so a large output costs no more than a small one.</remarks>
	internal int MultiLineStart(string text)
	{
		ArgumentNullException.ThrowIfNull(text);

		// A pattern derived from the terminators cannot span lines.
		if (_spec.Pattern is not { } pattern)
		{
			return -1;
		}

		int offset = 0;
		if (text.Length > BLOCK_WINDOW)
		{
			int lineBreak = text.IndexOf('\n', text.Length - BLOCK_WINDOW);
			if (lineBreak < 0)
			{
				return -1;
			}

			offset = lineBreak + 1;
		}

		Match match = _patterns.Get(pattern, _spec.PatternOptions).Match(text, offset, text.Length - offset);
		if (!match.Success)
		{
			return -1;
		}

		bool startsLine = match.Index == 0 || text[match.Index - 1] == '\n';
		return startsLine && text.AsSpan(match.Index, match.Length).Contains('\n') ? match.Index : -1;
	}
}
