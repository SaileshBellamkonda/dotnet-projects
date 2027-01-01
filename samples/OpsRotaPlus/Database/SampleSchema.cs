// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.OpsRotaPlus.Samples.Database;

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

	/// <summary>Gets the schema of OpsRotaPlus.</summary>
	public static SampleSchema OpsRotaPlus { get; } = new("opsrotaplus", "opsrotaplus.shift_roster");

	/// <summary>Gets the schema of the workflow engine.</summary>
	public static SampleSchema Workflow { get; } = new("workflow", "workflow.instances");

	/// <summary>Gets the name of the schema, which is also the name of its script folder.</summary>
	/// <value>The folder below <c>database/postgresql</c>.</value>
	public string Name { get; }

	/// <summary>Gets a table whose presence shows that the schema has been applied.</summary>
	/// <value>A schema-qualified table name.</value>
	public string Table { get; }
}
