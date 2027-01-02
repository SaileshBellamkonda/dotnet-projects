// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.LogMgmt;

/// <summary>The query audit of the PostgreSQL store. Each test has a database of its own.</summary>
/// <param name="fixture">The shared container fixture, injected by xUnit via <see cref="LogMgmtPostgreSqlCollection"/>.</param>
[Collection(nameof(LogMgmtPostgreSqlCollection))]
[Trait("Category", "Docker")]
[SuppressMessage("Maintainability", "CA1515:Consider making public types internal", Justification = "xUnit test class; must be public for test discovery.")]
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
[SuppressMessage("Security", "CA2100:Review SQL queries for security vulnerabilities", Justification = "Every statement is a literal of a test.")]
public sealed class LogQueryAuditStoreTests(LogMgmtPostgreSqlContainerFixture fixture) : IAsyncDisposable
{
	private readonly List<ScratchDatabase> _databases = [];

	private static CancellationToken Token => TestContext.Current.CancellationToken;

	private static LogQueryAudit Audit => new() { Actor = "alice", Filter = """{"text":"disk","traceId":null}""", RowCount = 3 };

	/// <inheritdoc/>
	public async ValueTask DisposeAsync()
	{
		foreach (ScratchDatabase database in _databases)
		{
			await database.DisposeAsync().ConfigureAwait(true);
		}
	}

	[Fact]
	public async Task Record_Audit_StoresActorTimeFilterAndRowCountAsync()
	{
		ScratchDatabase database = await CreateAsync();

		await new LogQueryAuditStore(database.DataSource).RecordAsync(Audit, Token).ConfigureAwait(true);

		NpgsqlCommand command = database.DataSource.CreateCommand(
			"SELECT actor, filter ->> 'text', row_count, created_at BETWEEN now() - interval '1 minute' AND now() FROM logging.query_audit");
		await using (command.ConfigureAwait(true))
		{
			NpgsqlDataReader reader = await command.ExecuteReaderAsync(Token).ConfigureAwait(true);
			await using (reader.ConfigureAwait(true))
			{
				Assert.True(await reader.ReadAsync(Token).ConfigureAwait(true));
				Assert.Equal(("alice", "disk", 3, true), (reader.GetString(0), reader.GetString(1), reader.GetInt32(2), reader.GetBoolean(3)));
				Assert.False(await reader.ReadAsync(Token).ConfigureAwait(true));
			}
		}
	}

	[Theory]
	[InlineData("UPDATE logging.query_audit SET row_count = 0")]
	[InlineData("DELETE FROM logging.query_audit")]
	public async Task Record_StoredAudit_CannotBeChangedAsync(string statement)
	{
		ScratchDatabase database = await CreateAsync();
		await new LogQueryAuditStore(database.DataSource).RecordAsync(Audit, Token).ConfigureAwait(true);

		PostgresException exception = await Assert.ThrowsAsync<PostgresException>(
			() => SchemaScripts.RunAsync(database.DataSource, statement, Token)).ConfigureAwait(true);

		Assert.Equal("42501", exception.SqlState);
	}

	// A caller returns no entries when the audit fails, so the failure has to reach it.
	[Fact]
	public async Task Record_RefusedByTheDatabase_ThrowsAsync()
	{
		ScratchDatabase database = await CreateAsync();
		LogQueryAuditStore store = new(database.DataSource);

		await Assert.ThrowsAsync<PostgresException>(() => store.RecordAsync(Audit with { Actor = new string('a', 256) }, Token)).ConfigureAwait(true);
		await Assert.ThrowsAsync<PostgresException>(() => store.RecordAsync(Audit with { Filter = "not json" }, Token)).ConfigureAwait(true);
		await Assert.ThrowsAsync<ArgumentNullException>(() => store.RecordAsync(null!, Token)).ConfigureAwait(true);
	}

	[Fact]
	public async Task Registration_QueryStore_RegistersTheAuditStoreAsync()
	{
		ScratchDatabase database = await CreateAsync();
		ServiceCollection services = new();
		services.AddSingleton(database.DataSource);
		services.AddLogManagementPostgreSqlQuery();
		ServiceProvider provider = services.BuildServiceProvider();
		await using (provider.ConfigureAwait(true))
		{
			Assert.NotNull(provider.GetService<ILogQueryAuditStore>());
		}
	}

	private async Task<ScratchDatabase> CreateAsync()
	{
		ScratchDatabase database = await ScratchDatabase.CreateAsync(fixture.ConnectionString, Token).ConfigureAwait(true);
		_databases.Add(database);
		await SchemaScripts.InstallLoggingAsync(database.DataSource, cancellationToken: Token).ConfigureAwait(true);

		return database;
	}
}
