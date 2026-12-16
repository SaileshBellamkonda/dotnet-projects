// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Workflow.Store;

/// <summary>
/// Applies the <c>workflow</c> scripts a second time to the database the fixture built, as an operator who runs the setup again
/// does: the scripts are written to be re-run, and nothing else in the suite re-applies it, because the fixture builds an
/// empty database once.
/// </summary>
/// <remarks>
/// The scripts carry no statements that upgrade a database from an earlier version, so re-running the version a
/// database already has must change nothing. A routine whose signature changes without a <c>DROP</c> of the old one
/// would leave a second overload behind, which is why the test compares the routines by their signatures and not by their
/// number alone.
/// </remarks>
/// <param name="fixture">The shared container fixture, injected by xUnit via <see cref="PostgreSqlCollection"/>.</param>
[Collection(nameof(PostgreSqlCollection))]
[Trait("Category", "Docker")]
[SuppressMessage("Maintainability", "CA1515:Consider making public types internal",
	Justification = "xUnit test class; must be public for test discovery.")]
[SuppressMessage("Security", "CA2100:Review SQL queries for security vulnerabilities",
	Justification = "The executed text is this repo's own workflow schema scripts, read from disk, and fixed literals; nothing is user input.")]
public sealed class PostgreSqlSchemaReapplyTests(PostgreSqlContainerFixture fixture)
{
	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task WorkflowScripts_AppliedASecondTime_Succeed_AndLeaveTheSchemaAsItWas()
	{
		CancellationToken ct = TestContext.Current.CancellationToken;
		IReadOnlyList<string> scripts = await PostgreSqlContainerFixture.ReadSchemaScriptsAsync("workflow", ct).ConfigureAwait(true);
		SchemaShape before = await ReadShapeAsync(ct).ConfigureAwait(true);
		Assert.NotEmpty(before.Routines);
		Assert.NotEmpty(before.Relations);
		Assert.NotEmpty(before.Columns);

		foreach (string script in scripts)
		{
			NpgsqlCommand apply = fixture.DataSource.CreateCommand(script);
			await using (apply.ConfigureAwait(false))
			{
				_ = await apply.ExecuteNonQueryAsync(ct).ConfigureAwait(true);
			}
		}

		SchemaShape after = await ReadShapeAsync(ct).ConfigureAwait(true);
		Assert.Equal(before.Routines, after.Routines);
		Assert.Equal(before.Relations, after.Relations);
		Assert.Equal(before.Columns, after.Columns);
	}

	private async Task<SchemaShape> ReadShapeAsync(CancellationToken cancellationToken)
	{
		string[] routines = await ReadStringsAsync("""
			SELECT P.OID::REGPROCEDURE::TEXT
			FROM PG_PROC P JOIN PG_NAMESPACE N ON N.OID = P.PRONAMESPACE
			WHERE N.NSPNAME = 'workflow'
			ORDER BY 1
			""", cancellationToken).ConfigureAwait(false);

		string[] relations = await ReadStringsAsync("""
			SELECT C.RELKIND::TEXT || ' ' || C.RELNAME::TEXT
			FROM PG_CLASS C JOIN PG_NAMESPACE N ON N.OID = C.RELNAMESPACE
			WHERE N.NSPNAME = 'workflow' AND C.RELKIND IN ('r', 'p', 'v', 'm', 'i', 'I', 'S')
			ORDER BY 1
			""", cancellationToken).ConfigureAwait(false);

		string[] columns = await ReadStringsAsync("""
			SELECT TABLE_NAME::TEXT || '.' || COLUMN_NAME::TEXT || ' ' || DATA_TYPE::TEXT || ' ' || IS_NULLABLE::TEXT
			FROM INFORMATION_SCHEMA.COLUMNS
			WHERE TABLE_SCHEMA = 'workflow'
			ORDER BY 1
			""", cancellationToken).ConfigureAwait(false);

		return new SchemaShape(routines, relations, columns);
	}

	private async Task<string[]> ReadStringsAsync(string sql, CancellationToken cancellationToken)
	{
		List<string> rows = [];
		NpgsqlCommand command = fixture.DataSource.CreateCommand(sql);
		await using (command.ConfigureAwait(false))
		{
			NpgsqlDataReader reader = await command.ExecuteReaderAsync(cancellationToken).ConfigureAwait(false);
			await using (reader.ConfigureAwait(false))
			{
				while (await reader.ReadAsync(cancellationToken).ConfigureAwait(false))
				{
					rows.Add(reader.GetString(0));
				}
			}
		}

		return [.. rows];
	}

	/// <summary>What the schema holds that a second application must not change.</summary>
	/// <param name="Routines">The signature of every routine of the workflow schema, so a second overload shows.</param>
	/// <param name="Relations">The kind and name of every table, partitioned table, view, index and sequence.</param>
	/// <param name="Columns">Every column with its type and nullability.</param>
	private sealed record SchemaShape(string[] Routines, string[] Relations, string[] Columns);
}
