// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Workflow.Steps.Data;

/// <summary>The form of the file that the <c>Database/Export</c> step writes. Both are UTF-8 without a byte order mark.</summary>
public enum DatabaseExportFormat
{
	/// <summary>Comma separated values after RFC 4180: a row of column names, then one line for each row, with CRLF.</summary>
	Csv,

	/// <summary>One JSON object for each row, its members named after the columns, with a line feed.</summary>
	JsonLines,
}
