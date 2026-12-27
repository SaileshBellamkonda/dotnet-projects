// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Utils.Csv;

/// <summary>The dialect and the limits of a <see cref="CsvReader"/>.</summary>
public sealed class CsvReaderOptions
{
	/// <summary>Gets the character between two fields.</summary>
	/// <value>The delimiter; a comma by default. A quotation mark and a line break are refused.</value>
	public char Delimiter { get; init; } = ',';

	/// <summary>Gets a value indicating whether the first row names the columns.</summary>
	/// <value><see langword="true"/> by default.</value>
	public bool HasHeader { get; init; } = true;

	/// <summary>Gets a value indicating whether spaces and tabs around a field are removed.</summary>
	/// <value><see langword="false"/> by default. What stands between quotation marks is never changed.</value>
	public bool Trim { get; init; }

	/// <summary>Gets the largest number of characters of one field.</summary>
	/// <value>The limit; 1,048,576 by default.</value>
	public int MaxFieldLength { get; init; } = 1_048_576;

	/// <summary>Gets the largest number of fields of one row.</summary>
	/// <value>The limit; 1,024 by default.</value>
	public int MaxFieldCount { get; init; } = 1_024;

	/// <summary>Gets the largest number of characters of one row, quotes and delimiters included, its line break not.</summary>
	/// <value>The limit; 4,194,304 by default.</value>
	public int MaxRowLength { get; init; } = 4_194_304;

	/// <summary>Gets the largest number of rows, the header row not counted.</summary>
	/// <value>The limit; 1,000,000 by default.</value>
	public long MaxRowCount { get; init; } = 1_000_000;

	/// <summary>Gets the largest number of characters of the whole content, line breaks included.</summary>
	/// <value>The limit; 1,073,741,824 by default.</value>
	public long MaxContentLength { get; init; } = 1_073_741_824;

	internal void Validate()
	{
		if (Delimiter is '"' or '\r' or '\n')
		{
			throw new ArgumentException("A quotation mark or a line break cannot be the delimiter.", nameof(Delimiter));
		}

		ArgumentOutOfRangeException.ThrowIfNegativeOrZero(MaxFieldLength);
		ArgumentOutOfRangeException.ThrowIfNegativeOrZero(MaxFieldCount);
		ArgumentOutOfRangeException.ThrowIfNegativeOrZero(MaxRowLength);
		ArgumentOutOfRangeException.ThrowIfNegativeOrZero(MaxRowCount);
		ArgumentOutOfRangeException.ThrowIfNegativeOrZero(MaxContentLength);
	}
}
