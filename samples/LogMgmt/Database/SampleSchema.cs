// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.LogMgmt.Samples.Database;

/// <summary>A schema of the repository's PostgreSQL scripts.</summary>
public sealed class SampleSchema
{
	private SampleSchema(string name, string table)
	{
		Name = name;
		Table = table;
	}

	/// <summary>Gets the schema of users and groups, which the others build on.</summary>
	public static SampleSchema Core { get; } = new("core", "core.users");

	/// <summary>Gets the schema of LogMgmt. The table is the newest one, so a database that lacks a script is refused.</summary>
	public static SampleSchema Logging { get; } = new("logging", "logging.checkpoints");

	/// <summary>Gets the name of the schema, which is also the name of its script folder.</summary>
	/// <value>The folder below <c>database/postgresql</c>.</value>
	public string Name { get; }

	/// <summary>Gets a table whose presence shows that the schema has been applied.</summary>
	/// <value>A schema-qualified table name.</value>
	public string Table { get; }
}
