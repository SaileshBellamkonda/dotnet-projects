// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Text.RegularExpressions;

namespace GoldBull.OpsRotaPlus.Workflow;

/// <summary>The patterns of version 1 behind <see cref="MaskedText"/> and <see cref="MaskedJson"/>.</summary>
internal static partial class TextMasker
{
	private const int MATCH_TIMEOUT_MS = 2_000;
	private const int MAX_PHONE_DIGITS = 15;

	// Letters and digits of any script and the other characters an unquoted local part may hold.
	private const string LOCAL = @"[\p{L}\p{M}\p{N}.!#$%&'*+/=?^_`{|}~-]";

	// The last label needs letters, so user@10.0.0.1 is not an address. Starting only where a run of local characters
	// starts, or where the previous match ended, keeps the matching linear.
	private const string EMAIL_PATTERN = @"(?:(?<!" + LOCAL + @")|\G)(?>" + LOCAL + @"+)@(?:(?>[\p{L}\p{M}\p{N}-]+)\.)+(?:xn--(?>[a-zA-Z0-9-]+)|\p{L}[\p{L}\p{M}]+)";

	// A + number that does not follow a time of day (+0000 is a zone there) and does not run into a date.
	private const string INTERNATIONAL = @"(?<!:\d\d(?:\.\d{1,9})? ?)\+(?:[\p{Zs}\t.()\p{Pd}]{0,3}(?!\d{4}-\d\d-\d\d)\d){8,}";

	private const string NATIONAL = @"(?:\(\d{3}\)[\p{Zs}.\p{Pd}]?|(?<![\p{L}\d])\d{3}[\p{Zs}.\p{Pd}])\d{3}[\p{Zs}.\p{Pd}]\d{4}(?!\d)";

	/// <summary>Replaces every e-mail address and phone number.</summary>
	/// <param name="value">The text to mask.</param>
	/// <returns>The masked text.</returns>
	/// <exception cref="ArgumentException">Thrown when the text is too long or cannot be matched in time.</exception>
	public static string Mask(string value)
	{
		RequireLength(value);

		try
		{
			string masked = Email().Replace(value, static match =>
			{
				// Quotes and braces around an address are kept, though a local part may hold them.
				int kept = match.Length - match.ValueSpan.TrimStart("'`{").Length;
				return string.Concat(match.ValueSpan[..kept], "[email]");
			});

			masked = Phone().Replace(masked, static match => IsBareRun(match.ValueSpan) ? match.Value : "[phone]");
			RequireLength(masked);
			return masked;
		}
		catch (RegexMatchTimeoutException)
		{
			// The exception is not kept: it holds the text.
			throw new ArgumentException("The text could not be masked in time.", nameof(value));
		}
	}

	// More digits than a phone number has and nothing between them: an identifier.
	private static bool IsBareRun(ReadOnlySpan<char> match)
		=> match[0] == '+' && match.Length - 1 > MAX_PHONE_DIGITS && !match[1..].ContainsAnyExceptInRange('0', '9');

	private static void RequireLength(string value)
	{
		if (value.Length > MaskedText.MaxLength)
		{
			throw new ArgumentException($"The text is longer than {MaskedText.MaxLength} characters.", nameof(value));
		}
	}

	[GeneratedRegex(EMAIL_PATTERN, RegexOptions.CultureInvariant, MATCH_TIMEOUT_MS)]
	private static partial Regex Email();

	[GeneratedRegex(INTERNATIONAL + "|" + NATIONAL, RegexOptions.CultureInvariant, MATCH_TIMEOUT_MS)]
	private static partial Regex Phone();
}
