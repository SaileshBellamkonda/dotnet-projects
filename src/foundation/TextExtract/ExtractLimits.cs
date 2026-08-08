// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.TextExtract;

/// <summary>
/// The size limits that apply while text is extracted.
/// </summary>
/// <remarks>
/// <para>
/// Every limit has a default that lies well above the largest value seen in the recorded outputs of the bundled
/// template collection. A value of zero or less is invalid; the method that receives the options throws
/// <see cref="ArgumentOutOfRangeException"/> naming the property before it does any work. Exceeding a limit fails the
/// extraction closed: it reports a diagnostic and returns no records.
/// </para>
/// </remarks>
/// <seealso cref="ExtractOptions"/>
public sealed record ExtractLimits
{
	/// <summary>
	/// Gets the limits with all defaults.
	/// </summary>
	/// <value>A shared instance with the default value of every limit.</value>
	public static ExtractLimits Default { get; } = new();

	/// <summary>
	/// Gets the longest input, in characters, that is extracted; line terminators count.
	/// </summary>
	/// <value>The limit in characters; 33,554,432 by default. A longer input is reported as TX1002.</value>
	/// <remarks>
	/// <para>
	/// For a string or a span the whole length counts, terminators included. For a reader each line counts its length plus one,
	/// and the line that takes the count over the limit is refused as soon as it does, without being read to its end unless the
	/// reader is read line by line (see <see cref="TextExtractTemplate.Extract(TextReader, ExtractOptions?, CancellationToken)"/>).
	/// </para>
	/// </remarks>
	public int MaxInputChars { get; init; } = 33_554_432;

	/// <summary>
	/// Gets the longest input line, in characters.
	/// </summary>
	/// <value>The limit in characters; 65,536 by default. A longer line is reported as TX1003.</value>
	/// <remarks>
	/// <para>
	/// The terminator is not part of the line. While a reader is read, a line is refused as soon as it is longer than the limit,
	/// so it is never held in full, and the message says that it has more than the limit; a reader that is read line by line (see
	/// <see cref="TextExtractTemplate.Extract(TextReader, ExtractOptions?, CancellationToken)"/>) holds the line itself before
	/// it can be refused, with the same message. For a string or a span the message gives the length of the line. A line of a
	/// reader that is also longer than what is left of <see cref="MaxInputChars"/> after the one character counted for its
	/// terminator is reported as TX1002 when that remainder is not larger than this limit, and as TX1003 otherwise.
	/// </para>
	/// </remarks>
	public int MaxLineChars { get; init; } = 65_536;

	/// <summary>
	/// Gets the largest number of records an extraction may produce.
	/// </summary>
	/// <value>The limit; 100,000 by default. One more record is reported as TX1004.</value>
	public int MaxRecords { get; init; } = 100_000;

	/// <summary>
	/// Throws when a limit is not greater than zero.
	/// </summary>
	/// <exception cref="ArgumentOutOfRangeException">Thrown, naming the property, when a limit is zero or negative.</exception>
	internal void Validate()
	{
		ArgumentOutOfRangeException.ThrowIfNegativeOrZero(MaxInputChars);
		ArgumentOutOfRangeException.ThrowIfNegativeOrZero(MaxLineChars);
		ArgumentOutOfRangeException.ThrowIfNegativeOrZero(MaxRecords);
	}
}
