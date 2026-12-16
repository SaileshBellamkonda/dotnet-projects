// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.LogMgmt;

/// <summary>
/// Applies the <c>core</c> and <c>logging</c> scripts a second time to the database the fixture built, as an operator who
/// runs the setup again does: role, ownership and partition statements are the ones that fail on a second run.
/// </summary>
/// <param name="fixture">The shared container fixture, injected by xUnit via <see cref="LogMgmtPostgreSqlCollection"/>.</param>
[Collection(nameof(LogMgmtPostgreSqlCollection))]
[Trait("Category", "Docker")]
[SuppressMessage("Maintainability", "CA1515:Consider making public types internal",
	Justification = "xUnit test class; must be public for test discovery.")]
[SuppressMessage("Security", "CA2100:Review SQL queries for security vulnerabilities",
	Justification = "The executed text is this repo's own schema scripts, read from disk, and fixed literals; nothing is user input.")]
public sealed class LoggingSchemaReapplyTests(LogMgmtPostgreSqlContainerFixture fixture)
{
	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task CoreAndLoggingScripts_AppliedASecondTime_Succeed_AndLeaveTheSchemasAsTheyWere()
	{
		CancellationToken cancellationToken = TestContext.Current.CancellationToken;
		(long Tables, long Indexes, long Constraints) before = await CountObjectsAsync(cancellationToken).ConfigureAwait(true);
		Assert.True(before.Tables > 0 && before.Indexes > 0 && before.Constraints > 0, "The fixture built no schema to compare.");

		foreach (string schema in new[] { "core", "logging" })
		{
			foreach (string script in await LogMgmtPostgreSqlContainerFixture.ReadSchemaScriptsAsync(schema, cancellationToken).ConfigureAwait(true))
			{
				NpgsqlCommand apply = fixture.DataSource.CreateCommand(script);
				await using (apply.ConfigureAwait(false))
				{
					_ = await apply.ExecuteNonQueryAsync(cancellationToken).ConfigureAwait(true);
				}
			}
		}

		Assert.Equal(before, await CountObjectsAsync(cancellationToken).ConfigureAwait(true));
	}

	private async Task<(long Tables, long Indexes, long Constraints)> CountObjectsAsync(CancellationToken cancellationToken)
	{
		NpgsqlCommand command = fixture.DataSource.CreateCommand("""
			SELECT
				(SELECT count(*) FROM pg_catalog.pg_class c JOIN pg_catalog.pg_namespace n ON n.oid = c.relnamespace
					WHERE n.nspname IN ('core', 'logging') AND c.relkind IN ('r', 'p')),
				(SELECT count(*) FROM pg_catalog.pg_class c JOIN pg_catalog.pg_namespace n ON n.oid = c.relnamespace
					WHERE n.nspname IN ('core', 'logging') AND c.relkind IN ('i', 'I')),
				(SELECT count(*) FROM pg_catalog.pg_constraint k JOIN pg_catalog.pg_namespace n ON n.oid = k.connamespace
					WHERE n.nspname IN ('core', 'logging'))
			""");
		await using (command.ConfigureAwait(false))
		{
			NpgsqlDataReader reader = await command.ExecuteReaderAsync(cancellationToken).ConfigureAwait(false);
			await using (reader.ConfigureAwait(false))
			{
				Assert.True(await reader.ReadAsync(cancellationToken).ConfigureAwait(false));

				return (reader.GetInt64(0), reader.GetInt64(1), reader.GetInt64(2));
			}
		}
	}
}
