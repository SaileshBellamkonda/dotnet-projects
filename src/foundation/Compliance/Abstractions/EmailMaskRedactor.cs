// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Compliance;

/// <summary>
/// Masks an email address so only the first character of the local part and the whole domain stay visible.
/// </summary>
/// <remarks>
/// <para>
/// The domain stays readable to correlate a log line with a delivery report. A value without an <c>@</c>, or whose first
/// character is the <c>@</c>, is not a usable address and is masked completely. The output is exactly as long as the input and
/// the mask character is <c>*</c>.
/// </para>
/// </remarks>
/// <example>
/// <code>
/// // jane.doe@example.com  becomes  j*******@example.com
/// // not-an-address        becomes  **************
/// </code>
/// </example>
public sealed class EmailMaskRedactor : Redactor
{
	private const char MASK_CHARACTER = '*';
	private const char AT_SIGN = '@';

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

		int atIndex = source.IndexOf(AT_SIGN);

		if (atIndex <= 0)
		{
			destination[..source.Length].Fill(MASK_CHARACTER);

			return source.Length;
		}

		destination[0] = source[0];
		destination[1..atIndex].Fill(MASK_CHARACTER);
		source[atIndex..].CopyTo(destination[atIndex..]);

		return source.Length;
	}
}
