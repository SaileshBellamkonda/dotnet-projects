// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Text.RegularExpressions;

namespace GoldBull.Workflow.Store;

/// <summary>
/// Quotes the identifiers the store writes into SQL text, where a bind parameter cannot stand. Only a name that is
/// known in advance, or that has the shape of a partition the schema creates, is quoted; any other is refused. Names are
/// lower case, as the catalog holds them: a quoted name is not folded.
/// </summary>
internal static partial class PostgreSqlIdentifiers
{
	/// <summary>The procedure that abandons a workflow claim.</summary>
	internal const string ABANDON_WORKFLOW = "sp_abandon_workflow";

	/// <summary>The procedure that releases a workflow claim.</summary>
	internal const string RELEASE_WORKFLOW = "sp_release_workflow";

	private const string SCHEMA = "workflow";

	/// <summary>Gets a value saying whether a table and its parent are a monthly partition of the schema.</summary>
	/// <param name="parentName">The unqualified name of the partitioned table.</param>
	/// <param name="partitionName">The unqualified name of the partition.</param>
	/// <returns><see langword="true"/> when both names are the schema's own.</returns>
	internal static bool IsPartition(string parentName, string partitionName)
		=> parentName is "executions" or "history"
			&& PartitionName().IsMatch(partitionName)
			&& partitionName.StartsWith(parentName, StringComparison.Ordinal);

	/// <summary>Quotes a partitioned table of the schema.</summary>
	/// <param name="name">The unqualified table name.</param>
	/// <returns>The quoted, schema-qualified name.</returns>
	/// <exception cref="ArgumentException"><paramref name="name"/> is not a partitioned table of the schema.</exception>
	internal static string PartitionedTable(string name)
		=> name is "executions" or "history" ? Qualify(name) : throw new ArgumentException($"'{name}' is not a partitioned table of the schema.", nameof(name));

	/// <summary>Quotes a monthly partition of the schema.</summary>
	/// <param name="name">The unqualified partition name.</param>
	/// <returns>The quoted, schema-qualified name.</returns>
	/// <exception cref="ArgumentException"><paramref name="name"/> is not the name of a monthly partition.</exception>
	internal static string Partition(string name)
		=> PartitionName().IsMatch(name) ? Qualify(name) : throw new ArgumentException($"'{name}' is not a monthly partition of the schema.", nameof(name));

	/// <summary>Quotes one of the routines the store names at run time.</summary>
	/// <param name="name">The unqualified routine name.</param>
	/// <returns>The quoted, schema-qualified name.</returns>
	/// <exception cref="ArgumentException"><paramref name="name"/> is not one of those routines.</exception>
	internal static string Routine(string name)
		=> name is ABANDON_WORKFLOW or RELEASE_WORKFLOW ? Qualify(name) : throw new ArgumentException($"'{name}' is not a routine the store names at run time.", nameof(name));

	/// <summary>The schema and the name, each quoted on its own.</summary>
	private static string Qualify(string name)
	{
		using NpgsqlCommandBuilder builder = new();
		return $"{builder.QuoteIdentifier(SCHEMA)}.{builder.QuoteIdentifier(name)}";
	}

	/// <summary>A monthly partition's name. <c>\z</c>, not <c>$</c>, which would let a trailing line break through.</summary>
	[GeneratedRegex(@"\A(?:executions|history)_[0-9]{4}_[0-9]{2}\z", RegexOptions.CultureInvariant, matchTimeoutMilliseconds: 1000)]
	private static partial Regex PartitionName();
}
