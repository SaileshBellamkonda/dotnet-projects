// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Workflow.Store.Internal;

/// <summary>
/// Recognizes the one PostgreSQL failure this provider handles rather than reports: a write landing on a
/// partitioned table with no partition covering it. Every other SQLSTATE is mapped straight to the engine's
/// <see cref="WorkflowStoreException"/> hierarchy by the store itself, so this type recognizes and does not
/// translate.
/// </summary>
internal static class PostgreSqlPartitionErrors
{
	/// <summary>
	/// The SQLSTATE PostgreSQL raises when an insert targets a partitioned table with no partition covering the
	/// row's partition-key value ("no partition found for row"). Never matched on message text (localized by
	/// <c>lc_messages</c>) — callers on a write path should catch this specifically, call
	/// <c>WORKFLOW.SP_ENSURE_PARTITIONS</c>, and retry exactly once.
	/// </summary>
	/// <remarks>
	/// <strong>Shared with, and not unique to, an ordinary <c>CHECK</c> constraint violation.</strong> PostgreSQL
	/// raises this exact SQLSTATE for both conditions — verified against a real PostgreSQL 16 server: a
	/// partition-routing failure reports <c>SCHEMA NAME</c>/<c>TABLE NAME</c> but no <c>CONSTRAINT NAME</c> at all,
	/// while a <c>CHECK</c> violation always carries one (e.g. <c>chk_api_keys_name</c>). <see cref="IsMissingPartition"/>
	/// therefore also requires a <see langword="null"/> <see cref="PostgresException.ConstraintName"/>; matching on
	/// <see cref="PostgresException.SqlState"/> alone would send an ordinary constraint violation through the
	/// ensure-and-retry path for no reason.
	/// </remarks>
	public const string MISSING_PARTITION_SQL_STATE = "23514";

	/// <summary>The monthly-partitioned tables this recovery path applies to.</summary>
	private static readonly FrozenSet<string> _partitionedTableNames =
		FrozenSet.ToFrozenSet(["executions", "history"], StringComparer.OrdinalIgnoreCase);

	/// <summary>
	/// Determines whether <paramref name="exception"/> represents PostgreSQL's "no partition found for row"
	/// condition.
	/// </summary>
	/// <param name="exception">The exception to inspect.</param>
	/// <returns>
	/// <see langword="true"/> if the exception is a <see cref="PostgresException"/> carrying
	/// <see cref="MISSING_PARTITION_SQL_STATE"/>, no <see cref="PostgresException.ConstraintName"/>, and, when a
	/// table name is reported at all, one of this provider's partitioned tables; otherwise <see langword="false"/>.
	/// </returns>
	public static bool IsMissingPartition(Exception exception) =>
		exception is PostgresException
		{
			SqlState: MISSING_PARTITION_SQL_STATE,
			ConstraintName: null,
		} postgresException
		&& (postgresException.TableName is null || _partitionedTableNames.Contains(postgresException.TableName));
}
