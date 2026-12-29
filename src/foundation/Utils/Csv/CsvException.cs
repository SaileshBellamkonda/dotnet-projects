// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Utils.Csv;

/// <summary>Content is not valid CSV or passes a limit of <see cref="CsvReader"/> or <see cref="CsvWriter"/>.</summary>
/// <remarks>The message names the reason and the row, never any of the content.</remarks>
[SuppressMessage("Design", "CA1032:Implement standard exception constructors", Justification = "The exception has no meaning without a reason and a row.")]
[SuppressMessage("Roslynator", "RCS1194:Implement exception constructors", Justification = "The exception has no meaning without a reason and a row.")]
public sealed class CsvException : Exception
{
	/// <summary>Initializes a new instance of the <see cref="CsvException"/> class.</summary>
	/// <param name="reason">Why the row was refused.</param>
	/// <param name="row">The number of the row, counted from 1 and with the header row.</param>
	public CsvException(CsvError reason, long row)
		: base($"The CSV content was refused at row {row} ({reason}).")
	{
		Reason = reason;
		Row = row;
	}

	/// <summary>Gets why the row was refused.</summary>
	/// <value>The reason.</value>
	public CsvError Reason { get; }

	/// <summary>Gets the number of the refused row.</summary>
	/// <value>The number, counted from 1 and with the header row.</value>
	public long Row { get; }
}
