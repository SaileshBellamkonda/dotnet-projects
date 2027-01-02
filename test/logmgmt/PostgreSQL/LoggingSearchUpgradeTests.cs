// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.LogMgmt;

/// <summary>
/// The upgrade of a database at <c>logging</c> version 1 with entries to the search script, under the roles that the
/// database setup guide describes: the grants of a writer of version 1 stay enough to write.
/// </summary>
/// <param name="fixture">The shared container fixture, injected by xUnit via <see cref="LogMgmtPostgreSqlCollection"/>.</param>
[Collection(nameof(LogMgmtPostgreSqlCollection))]
[Trait("Category", "Docker")]
[SuppressMessage("Maintainability", "CA1515:Consider making public types internal", Justification = "xUnit test class; must be public for test discovery.")]
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
[SuppressMessage("Security", "CA2100:Review SQL queries for security vulnerabilities", Justification = "Every statement is a literal of a test or holds a generated role name.")]
public sealed class LoggingSearchUpgradeTests(LogMgmtPostgreSqlContainerFixture fixture)
{
	private static CancellationToken Token => TestContext.Current.CancellationToken;

	[Fact]
	public async Task Upgrade_WithEntriesInSeveralMonths_KeepsWritingAndFindsThemAsync()
	{
		ScratchDatabase database = await ScratchDatabase.CreateAsync(fixture.ConnectionString, Token).ConfigureAwait(true);
		await using (database.ConfigureAwait(true))
		{
			await SchemaScripts.InstallLoggingAsync(database.DataSource, 1, Token).ConfigureAwait(true);
			string suffix = Guid.NewGuid().ToString("N");
			string writer = "writer_" + suffix;
			string reader = "reader_" + suffix;
			await ExecuteAsync(database,
				$"CREATE ROLE {writer}; CREATE ROLE {reader}; "
				+ $"GRANT USAGE ON SCHEMA core, logging TO {writer}, {reader}; "
				+ $"GRANT EXECUTE ON FUNCTION core.get_version(), logging.get_version() TO {writer}, {reader}; "
				+ $"GRANT INSERT, SELECT ON logging.logs TO {writer}; "
				+ $"GRANT EXECUTE ON PROCEDURE logging.sp_ensure_partitions(INTEGER, INTEGER) TO {writer}");

			try
			{
				NpgsqlConnection connection = await database.DataSource.OpenConnectionAsync(Token).ConfigureAwait(true);
				await using (connection.ConfigureAwait(true))
				{
					await connection.ReloadTypesAsync(Token).ConfigureAwait(true);
				}

				DateTimeOffset now = DateTimeOffset.UtcNow;
				DateTimeOffset[] months = [now.AddMonths(-1), now, now.AddMonths(2)];
				LogRepository repository = new(database.DataSource, NullLogger<LogRepository>.Instance);
				await repository.WriteAsync([.. months.Select(static month => Entry("before upgrade", month))], Token).ConfigureAwait(true);

				foreach ((int number, string path) in SchemaScripts.List("logging"))
				{
					if (number == 2)
					{
						await ExecuteAsync(database, await File.ReadAllTextAsync(path, Token).ConfigureAwait(true)).ConfigureAwait(true);
					}
				}

				await ExecuteAsync(database,
					$"GRANT SELECT ON logging.logs TO {reader}; GRANT INSERT ON logging.query_audit TO {reader}");

				// The statement of the writer of version 1, under its grants, after the upgrade.
				await ExecuteAsync(database,
					$"SET ROLE {writer}; INSERT INTO logging.logs (application_id, timestamp, level, message, properties) "
					+ "VALUES ('11111111-2222-3333-4444-555555555555', now(), 'Error', 'after upgrade', ''); RESET ROLE");
				await repository.WriteAsync(Entry("after upgrade", now), Token).ConfigureAwait(true);
				await repository.WriteAsync([Entry("after upgrade", now), Entry("after upgrade", now.AddMonths(2))], Token).ConfigureAwait(true);

				await ExecuteAsync(database,
					$"SET ROLE {reader}; SELECT count(*) FROM logging.logs; "
					+ "INSERT INTO logging.query_audit (actor, filter, row_count) VALUES ('a', '{}', 0); RESET ROLE");

				LogQueryRepository query = new(database.DataSource, TimeSpan.FromSeconds(30));
				LogPage page = await query.SearchAsync(
					new LogQuery { From = now.AddMonths(-2), To = now.AddMonths(3), Text = "upgrade" }, Token).ConfigureAwait(true);

				Assert.Equal(7, page.Records.Count);
				Assert.Equal(3, page.Records.Count(static record => record.Message == "before upgrade"));
			}
			finally
			{
				await ExecuteAsync(database, $"DROP OWNED BY {writer}, {reader}; DROP ROLE {writer}, {reader}").ConfigureAwait(true);
			}
		}
	}

	private static LogEntry Entry(string message, DateTimeOffset timestamp)
		=> new() { ApplicationId = Guid.Parse("11111111-2222-3333-4444-555555555555"), Timestamp = timestamp, Level = "Information", Message = message };

	private static Task ExecuteAsync(ScratchDatabase database, string sql) => SchemaScripts.RunAsync(database.DataSource, sql, Token);
}
