// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Compliance;

/// <summary>
/// Masks an identifier so only a small tail stays visible: at most four characters, and never more than a quarter of the value.
/// </summary>
/// <remarks>
/// <para>
/// An identifier (a chat channel, a user or a push recipient) can single out a person, and a short one is mostly given away by a
/// fixed four-character tail. This redactor keeps <c>length / 4</c> characters, capped at four, so a value of fewer than four
/// characters is masked completely and a long value keeps the same four-character tail as <see cref="TailMaskRedactor"/>. The output is
/// exactly as long as the input and the mask character is <c>*</c>. Characters are counted as UTF-16 code units.
/// </para>
/// </remarks>
/// <example>
/// <code>
/// // C1234567890        becomes  *********90
/// // user-1234567890    becomes  ************890
/// // 123                becomes  ***
/// </code>
/// </example>
public sealed class IdentifierMaskRedactor : Redactor
{
	private const int MAX_VISIBLE_CHARACTERS = 4;
	private const int VISIBLE_FRACTION_DENOMINATOR = 4;
	private const char MASK_CHARACTER = '*';

	/// <inheritdoc />
	public override int GetRedactedLength(ReadOnlySpan<char> input) => input.Length;

	/// <inheritdoc />
	/// <exception cref="ArgumentException"><paramref name="destination"/> is shorter than <paramref name="source"/>.</exception>
	public override int Redact(ReadOnlySpan<char> source, Span<char> destination)
	{
		if (destination.Length < source.Length)
		{
			throw new ArgumentException("The destination is shorter than the value to redact.", nameof(destination));
		}

		int visibleLength = Math.Min(MAX_VISIBLE_CHARACTERS, source.Length / VISIBLE_FRACTION_DENOMINATOR);
		int maskedLength = source.Length - visibleLength;

		destination[..maskedLength].Fill(MASK_CHARACTER);
		source[maskedLength..].CopyTo(destination[maskedLength..]);

		return source.Length;
	}
}
