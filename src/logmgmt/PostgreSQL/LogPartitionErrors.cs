// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.LogMgmt;

/// <summary>
/// Recognizes the one PostgreSQL failure the log repository recovers from: a row for a month of <c>logging.logs</c> that
/// has no partition.
/// </summary>
/// <remarks>
/// <para>
/// PostgreSQL reports a missing partition and a failed <c>CHECK</c> constraint with the same SQLSTATE, and only the
/// latter names a constraint. Matching is on codes and names, never on message text, which depends on
/// <c>lc_messages</c>.
/// </para>
/// </remarks>
internal static class LogPartitionErrors
{
	/// <summary>The SQLSTATE of "no partition of relation found for row".</summary>
	private const string MISSING_PARTITION_SQL_STATE = "23514";

	/// <summary>The partitioned table of the logging schema.</summary>
	private const string PARTITIONED_TABLE_NAME = "logs";

	/// <summary>
	/// Determines whether <paramref name="exception"/> reports that no partition covers a row of the log table.
	/// </summary>
	/// <param name="exception">The exception to inspect.</param>
	/// <returns>
	/// <see langword="true"/> when the exception is a <see cref="PostgresException"/> with the check-violation SQLSTATE,
	/// no <see cref="PostgresException.ConstraintName"/> and, if it names a table, the log table; otherwise
	/// <see langword="false"/>.
	/// </returns>
	public static bool IsMissingPartition(Exception exception) =>
		exception is PostgresException
		{
			SqlState: MISSING_PARTITION_SQL_STATE,
			ConstraintName: null,
			TableName: null or PARTITIONED_TABLE_NAME,
		};
}
