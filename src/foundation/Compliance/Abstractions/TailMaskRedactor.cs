// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Compliance;

/// <summary>
/// Masks a value so only its last four characters stay visible, which is enough to correlate a log line with a delivery report.
/// </summary>
/// <remarks>
/// <para>
/// A value of four characters or fewer is masked completely. The output is exactly as long as the input and the mask character
/// is <c>*</c>. Characters are counted as UTF-16 code units.
/// </para>
/// </remarks>
/// <example>
/// <code>
/// // +14155550123  becomes  ********0123
/// // 1234          becomes  ****
/// </code>
/// </example>
public sealed class TailMaskRedactor : Redactor
{
	private const int VISIBLE_CHARACTERS = 4;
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

		int maskedLength = source.Length <= VISIBLE_CHARACTERS ? source.Length : source.Length - VISIBLE_CHARACTERS;

		destination[..maskedLength].Fill(MASK_CHARACTER);
		source[maskedLength..].CopyTo(destination[maskedLength..]);

		return source.Length;
	}
}
