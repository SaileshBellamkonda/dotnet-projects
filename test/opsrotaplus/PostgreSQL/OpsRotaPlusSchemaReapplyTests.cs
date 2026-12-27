// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.OpsRotaPlus.Store;

/// <summary>
/// Applies the <c>core</c> scripts and then the <c>opsrotaplus</c> scripts a second time to the database the fixture built, as an
/// operator who runs the setup again does: both scripts are written to be re-run, and the fixture builds an empty
/// database once.
/// </summary>
/// <remarks>
/// The scripts carry no statements that upgrade a database from an earlier version, so re-running the version a database
/// already has must change nothing. Objects are compared by name and signature, not by number, so that a second overload
/// or a duplicated constraint shows.
/// </remarks>
/// <param name="fixture">The shared container fixture, injected by xUnit via <see cref="OpsRotaPlusPostgreSqlCollection"/>.</param>
[Collection(nameof(OpsRotaPlusPostgreSqlCollection))]
[Trait("Category", "Docker")]
[SuppressMessage("Maintainability", "CA1515:Consider making public types internal",
	Justification = "xUnit test class; must be public for test discovery.")]
[SuppressMessage("Security", "CA2100:Review SQL queries for security vulnerabilities",
	Justification = "The executed text is this repo's own schema scripts, read from disk, and fixed literals; nothing is user input.")]
public sealed class OpsRotaPlusSchemaReapplyTests(OpsRotaPlusPostgreSqlContainerFixture fixture)
{
	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task CoreAndOpsRotaPlusScripts_AppliedASecondTime_Succeed_AndLeaveTheSchemasAsTheyWere()
	{
		CancellationToken cancellationToken = TestContext.Current.CancellationToken;
		string[] before = await ReadShapeAsync(cancellationToken).ConfigureAwait(true);
		Assert.NotEmpty(before);
		// The alert objects are part of what is compared.
		Assert.Contains("relation r opsrotaplus.alerts", before);
		Assert.Contains("relation r opsrotaplus.sla_targets", before);
		Assert.Contains("column opsrotaplus.escalation_matrix.target_on_call boolean NO", before);
		Assert.Contains("column opsrotaplus.notifications.user_id uuid YES", before);
		Assert.Contains("column opsrotaplus.notifications.group_id uuid YES", before);
		Assert.Contains("constraint opsrotaplus.notifications chk_notifications_recipient", before);

		foreach (string schema in new[] { "core", "opsrotaplus" })
		{
			await SchemaScripts.ReapplyAsync(fixture.DataSource, schema, cancellationToken).ConfigureAwait(true);
		}

		string[] after = await ReadShapeAsync(cancellationToken).ConfigureAwait(true);
		Assert.Equal(before, after);
	}

	/// <summary>Lists the routines, relations, columns, constraints, triggers and types of the two schemas.</summary>
	private async Task<string[]> ReadShapeAsync(CancellationToken cancellationToken)
	{
		NpgsqlCommand command = fixture.DataSource.CreateCommand("""
			SELECT 'routine ' || p.oid::REGPROCEDURE::TEXT
			FROM pg_proc p JOIN pg_namespace n ON n.oid = p.pronamespace
			WHERE n.nspname IN ('core', 'opsrotaplus')
			UNION ALL
			SELECT 'relation ' || c.relkind::TEXT || ' ' || c.oid::REGCLASS::TEXT
			FROM pg_class c JOIN pg_namespace n ON n.oid = c.relnamespace
			WHERE n.nspname IN ('core', 'opsrotaplus')
			UNION ALL
			SELECT 'column ' || table_schema || '.' || table_name || '.' || column_name || ' ' || data_type || ' ' || is_nullable
			FROM information_schema.columns
			WHERE table_schema IN ('core', 'opsrotaplus')
			UNION ALL
			SELECT 'constraint ' || c.conrelid::REGCLASS::TEXT || ' ' || c.conname::TEXT
			FROM pg_constraint c JOIN pg_namespace n ON n.oid = c.connamespace
			WHERE n.nspname IN ('core', 'opsrotaplus')
			UNION ALL
			SELECT 'trigger ' || t.tgrelid::REGCLASS::TEXT || ' ' || t.tgname::TEXT
			FROM pg_trigger t JOIN pg_class c ON c.oid = t.tgrelid JOIN pg_namespace n ON n.oid = c.relnamespace
			WHERE n.nspname IN ('core', 'opsrotaplus') AND NOT t.tgisinternal
			UNION ALL
			SELECT 'type ' || t.oid::REGTYPE::TEXT
			FROM pg_type t JOIN pg_namespace n ON n.oid = t.typnamespace
			WHERE n.nspname IN ('core', 'opsrotaplus')
			ORDER BY 1
			""");
		await using (command.ConfigureAwait(false))
		{
			NpgsqlDataReader reader = await command.ExecuteReaderAsync(cancellationToken).ConfigureAwait(false);
			await using (reader.ConfigureAwait(false))
			{
				List<string> rows = [];
				while (await reader.ReadAsync(cancellationToken).ConfigureAwait(false))
				{
					rows.Add(reader.GetString(0));
				}

				return [.. rows];
			}
		}
	}
}
