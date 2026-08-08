// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Sap.NCo.Exceptions;

/// <summary>
/// Exception thrown when there is a mismatch between the number of fields returned by SAP for a table row and the expected field count defined in the code.
///  This typically indicates an issue with the SAP data structure or the way it is being processed in the application,
///  such as changes in the SAP table structure or incorrect assumptions about the data format.
///  The exception includes details about the row string that caused the mismatch, as well as the expected and actual field counts to aid in debugging and resolution.
/// </summary>
/// <remarks>
/// This exception is intended to be used in scenarios where the application is processing rows of data returned from SAP and expects a certain number of
///  fields based on the defined data structure. If the actual number of fields in a row does not match the expected count, this exception can be thrown to
///  indicate the issue and provide relevant information for troubleshooting.
/// </remarks>
public sealed class SapTableRowFieldCountMismatchException : InvalidOperationException
{
	/// <summary>
	/// Gets the string representation of the SAP table row that caused the field count mismatch.
	///  This can be used for logging or debugging purposes to identify the specific data that led to the exception.
	/// </summary>
	public string RowString { get; } = string.Empty;

	/// <summary>
	/// Gets the expected number of fields for the SAP table row.
	/// </summary>
	public int ExpectedFieldCount { get; }

	/// <summary>
	/// Gets the actual number of fields returned by SAP for the table row, which caused the mismatch.
	/// </summary>
	public int ActualFieldCount { get; }

	/// <summary>
	/// Initializes a new instance of the <see cref="SapTableRowFieldCountMismatchException"/> class with a specified error message,
	///  the row string that caused the mismatch, and the expected and actual field counts.
	/// </summary>
	/// <param name="rowString">The string representation of the SAP table row that caused the mismatch.</param>
	/// <param name="expectedFieldCount">The expected number of fields for the SAP table row.</param>
	/// <param name="actualFieldCount">The actual number of fields returned by SAP for the table row.</param>
	public SapTableRowFieldCountMismatchException(string rowString, int expectedFieldCount, int actualFieldCount)
		: this($"Mismatch between number of fields returned by SAP ({actualFieldCount}) and expected field count ({expectedFieldCount}).")
	{
		RowString = rowString;
		ExpectedFieldCount = expectedFieldCount;
		ActualFieldCount = actualFieldCount;
	}

	private SapTableRowFieldCountMismatchException(string message)
		: base(message)
	{
	}


	private SapTableRowFieldCountMismatchException()
	{
	}

	private SapTableRowFieldCountMismatchException(string message, Exception innerException)
		: base(message, innerException)
	{
	}
}
