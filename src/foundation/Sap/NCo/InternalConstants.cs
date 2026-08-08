// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Sap.NCo;

/// <summary>
/// Holds compile-time constants for SAP <c>RFC_READ_TABLE</c> function module parameter names.
/// </summary>
internal static class InternalConstants
{
	#region RFC_READ_TABLE Constants
	/// <summary>The name of the SAP RFC function module used to read table data.</summary>
	public const string RFC_READ_TABLE_FUNCTION_NAME = "RFC_READ_TABLE";

	/// <summary>The import parameter name that specifies the transparent table to read.</summary>
	public const string RFC_READ_TABLE_PARAM_QUERY_TABLE = "QUERY_TABLE";

	/// <summary>The import parameter name that suppresses data rows, returning only field metadata when set to <c>'X'</c>.</summary>
	public const string RFC_READ_TABLE_PARAM_NO_DATA = "NO_DATA";

	/// <summary>The table parameter name that lists the field names to retrieve (input) or the returned field metadata (output).</summary>
	public const string RFC_READ_TABLE_PARAM_FIELDS = "FIELDS";

	/// <summary>The export table parameter name for the efficient delimited data return path (requires <c>USE_ET_DATA_4_RETURN = 'X'</c>).</summary>
	public const string RFC_READ_TABLE_PARAM_ET_DATA = "ET_DATA";

	/// <summary>The export table parameter name for the standard fixed-width data return path.</summary>
	public const string RFC_READ_TABLE_PARAM_DATA = "DATA";

	/// <summary>The table parameter name that holds WHERE clause chunks (max 71 characters each).</summary>
	public const string RFC_READ_TABLE_PARAM_OPTIONS = "OPTIONS";

	/// <summary>The import parameter name that requests consistent field ordering when set to <c>'X'</c>.</summary>
	public const string RFC_READ_TABLE_PARAM_GET_SORTED = "GET_SORTED";

	/// <summary>The import parameter name that enables the efficient <c>ET_DATA</c> return path when set to <c>'X'</c>.</summary>
	public const string RFC_READ_TABLE_PARAM_USE_ET_DATA_4_RETURN = "USE_ET_DATA_4_RETURN";

	/// <summary>The import parameter name that specifies the field delimiter character used in the <c>ET_DATA</c> return path.</summary>
	public const string RFC_READ_TABLE_PARAM_DELIMITER = "DELIMITER";

	/// <summary>The import parameter name that limits the maximum number of rows returned per RFC call.</summary>
	public const string RFC_READ_TABLE_PARAM_ROW_COUNT = "ROWCOUNT";

	/// <summary>The import parameter name that sets the zero-based row offset from which reading begins.</summary>
	public const string RFC_READ_TABLE_PARAM_ROW_SKIPS = "ROWSKIPS";

	/// <summary>The ASCII Unit Separator character, used as the field delimiter of the <c>ET_DATA</c> return path.</summary>
	public const char SEPARATOR_UNIT = '\x1F';
	#endregion
}
