// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Core.Engine;

/// <summary>
/// Checks a regular expression that is held as text (in a read request or a platform description) before anything evaluates it.
/// </summary>
/// <remarks>
/// <para>
/// The check constructs the expression once to find out whether it is usable and discards it; it does not cache and it is not the evaluation path. The reasons it returns are fixed
/// text that never quotes the pattern or the parser message, so a caller can put them in a message that reaches a log.
/// </para>
/// </remarks>
internal static class PatternCheck
{
	private const string EMPTY_REASON = "must not be empty";

	private const string INVALID_REASON = "is not a valid regular expression";

	private const string UNSUPPORTED_REASON = "uses a construct that its options do not support";

	private const string MATCHES_EMPTY_REASON = "matches the empty string, so it would match every text";

	private const string TOO_SLOW_REASON = "takes too long to evaluate";

	private static readonly TimeSpan _matchTimeout = TimeSpan.FromSeconds(1);

	/// <summary>Finds out why a pattern cannot be used.</summary>
	/// <param name="pattern">The regular expression.</param>
	/// <param name="options">The options it is evaluated with.</param>
	/// <param name="mayMatchEmpty"><see langword="true"/> when a pattern that matches the empty string is acceptable.</param>
	/// <returns>A short fixed reason, or <see langword="null"/> when the pattern is usable.</returns>
	internal static string? Problem(string? pattern, RegexOptions options, bool mayMatchEmpty = false)
	{
		if (string.IsNullOrEmpty(pattern))
		{
			return EMPTY_REASON;
		}

		Regex regex;
		try
		{
			regex = new Regex(pattern, options, _matchTimeout);
		}
		catch (ArgumentException)
		{
			return INVALID_REASON;
		}
		catch (NotSupportedException)
		{
			return UNSUPPORTED_REASON;
		}

		if (mayMatchEmpty)
		{
			return null;
		}

		try
		{
			return regex.IsMatch(string.Empty) ? MATCHES_EMPTY_REASON : null;
		}
		catch (RegexMatchTimeoutException)
		{
			return TOO_SLOW_REASON;
		}
	}

	/// <summary>Determines whether a pattern is anchored to the end of a line or of the text.</summary>
	/// <param name="pattern">The regular expression.</param>
	/// <returns><see langword="true"/> when the pattern contains <c>$</c> outside a character class, or <c>\z</c> or <c>\Z</c>.</returns>
	/// <remarks>
	/// <para>
	/// An enable or secret pattern that is not anchored matches the word anywhere in the text a device printed, so a login banner or a <c>sudo</c> lecture that merely mentions the word is taken
	/// for the question and the secret is typed ahead of it.
	/// </para>
	/// <para>
	/// The check is lexical: it reads the text of the pattern, not its options, and it accepts either family of anchor. <c>\z</c> matches only at the very end of the text, so a pattern that ends in it
	/// (<c>ssword[^\r\n]*:[ \t]*\z</c>) can only match an unfinished last line, which is where a device waits for input. <c>$</c> and <c>\Z</c> are weaker: they also match in front of a line break that ends the
	/// text, so a pattern that ends in one of them can match a last line that is already finished; and <c>$</c> with <see cref="RegexOptions.Multiline"/> matches at the end of every line, so it can
	/// match a line that more text follows. Whether the anchor sits where it should, and whether it is strict enough for the question, is for the tests of the platform.
	/// </para>
	/// </remarks>
	internal static bool IsEndAnchored(string pattern)
	{
		ArgumentNullException.ThrowIfNull(pattern);

		bool inClass = false;
		for (int index = 0; index < pattern.Length; index++)
		{
			char current = pattern[index];
			if (current == '\\')
			{
				if (!inClass && index + 1 < pattern.Length && pattern[index + 1] is 'z' or 'Z')
				{
					return true;
				}

				index++;
				continue;
			}

			if (inClass)
			{
				inClass = current != ']';
				continue;
			}

			if (current == '[')
			{
				inClass = true;
			}
			else if (current == '$')
			{
				return true;
			}
		}

		return false;
	}
}
