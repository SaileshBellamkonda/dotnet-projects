// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using Microsoft.Extensions.Hosting;

namespace GoldBull.LogMgmt;

/// <summary>
/// The search of the PostgreSQL store: filters, keyset pages, the full-text match and the indexes it uses. Each test has a
/// database of its own.
/// </summary>
/// <param name="fixture">The shared container fixture, injected by xUnit via <see cref="LogMgmtPostgreSqlCollection"/>.</param>
[Collection(nameof(LogMgmtPostgreSqlCollection))]
[Trait("Category", "Docker")]
[SuppressMessage("Maintainability", "CA1515:Consider making public types internal", Justification = "xUnit test class; must be public for test discovery.")]
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
[SuppressMessage("Security", "CA2100:Review SQL queries for security vulnerabilities", Justification = "Every statement is a literal of a test or the built search statement.")]
public sealed class LogQueryRepositoryTests(LogMgmtPostgreSqlContainerFixture fixture) : IAsyncDisposable
{
	private static readonly Guid s_first = Guid.Parse("11111111-2222-3333-4444-555555555555");

	private static readonly Guid s_second = Guid.Parse("22222222-2222-3333-4444-555555555555");

	// The script creates the partitions of the previous and the current month, so entries on both sides of this exist.
	private static readonly DateTimeOffset s_month = new(DateTime.UtcNow.Year, DateTime.UtcNow.Month, 1, 0, 0, 0, TimeSpan.Zero);

	private readonly List<ScratchDatabase> _databases = [];

	private static CancellationToken Token => TestContext.Current.CancellationToken;

	private static LogQuery Query => new() { From = s_month.AddDays(-2), To = s_month.AddDays(2) };

	/// <inheritdoc/>
	public async ValueTask DisposeAsync()
	{
		foreach (ScratchDatabase database in _databases)
		{
			await database.DisposeAsync().ConfigureAwait(true);
		}
	}

	[Fact]
	public async Task Search_EachFilterAloneAndTogether_ReturnsTheMatchingEntriesAsync()
	{
		(LogQueryRepository repository, ScratchDatabase database) = await CreateAsync();
		await WriteAsync(
			database,
			Entry("plain", s_month.AddMinutes(1)),
			Entry("other application", s_month.AddMinutes(2)) with { ApplicationId = s_second },
			Entry("warned", s_month.AddMinutes(3)) with { Level = "Warning" },
			Entry("failed", s_month.AddMinutes(4)) with { Level = "Error", Exception = "IOException" },
			Entry("fatal", s_month.AddMinutes(5)) with { Level = "Critical" },
			Entry("traced", s_month.AddMinutes(6)) with { TraceId = "trace", SpanId = "span" },
			WithProperties(Entry("tagged", s_month.AddMinutes(7)), ("host", "web-1"), ("region", "eu")),
			Entry("too old", s_month.AddDays(-3)),
			Entry("at the end", s_month.AddDays(2)),
			Entry("at the start", s_month.AddDays(-2)));

		Assert.Equal(["tagged", "traced", "fatal", "failed", "warned", "other application", "plain", "at the start"], await MessagesAsync(repository, Query));
		Assert.Equal(["other application"], await MessagesAsync(repository, Query with { ApplicationIds = [s_second] }));
		Assert.Empty(await MessagesAsync(repository, Query with { ApplicationIds = [] }));
		Assert.Equal(["fatal", "failed", "warned"], await MessagesAsync(repository, Query with { MinimumLevel = "Warning" }));
		Assert.Equal(["fatal", "failed"], await MessagesAsync(repository, Query with { MinimumLevel = "Error" }));
		Assert.Equal(["fatal"], await MessagesAsync(repository, Query with { MinimumLevel = "Critical" }));
		Assert.Equal(8, (await MessagesAsync(repository, Query with { MinimumLevel = "Trace" })).Length);
		Assert.Equal(["traced"], await MessagesAsync(repository, Query with { TraceId = "trace" }));
		Assert.Equal(["traced"], await MessagesAsync(repository, Query with { SpanId = "span" }));
		Assert.Equal(["failed"], await MessagesAsync(repository, Query with { HasException = true }));
		Assert.Equal(7, (await MessagesAsync(repository, Query with { HasException = false })).Length);
		Assert.Equal(["tagged"], await MessagesAsync(repository, Query with { Properties = Properties(("host", "web-1"), ("region", "eu")) }));
		Assert.Empty(await MessagesAsync(repository, Query with { Properties = Properties(("host", "web-2")) }));
		Assert.Equal(["warned"], await MessagesAsync(repository, Query with { Text = "warned" }));
		Assert.Equal(["failed"], await MessagesAsync(repository, Query with
		{
			ApplicationIds = [s_first],
			MinimumLevel = "Error",
			HasException = true,
			Text = "failed",
		}));
	}

	[Fact]
	public async Task Search_EntryWithEveryField_ReturnsThemAllAsync()
	{
		(LogQueryRepository repository, ScratchDatabase database) = await CreateAsync();
		LogEntry entry = WithProperties(
			Entry("full", s_month.AddTicks(1230)) with { Level = "Error", Exception = "boom", TraceId = "t", SpanId = "s" },
			("k", "v"));
		await WriteAsync(database, entry);

		LogRecord record = Assert.Single((await repository.SearchAsync(Query, Token).ConfigureAwait(true)).Records);
		LogRecord? read = await repository.GetAsync(record.Id, record.Timestamp, cancellationToken: Token).ConfigureAwait(true);

		Assert.NotNull(read);
		foreach (LogRecord actual in new[] { record, read })
		{
			Assert.Equal(record.Id, actual.Id);
			Assert.Equal(entry.ApplicationId, actual.ApplicationId);
			Assert.Equal(entry.Timestamp, actual.Timestamp);
			Assert.Equal(("Error", "full", "boom", "t", "s"), (actual.Level, actual.Message, actual.Exception, actual.TraceId, actual.SpanId));
			Assert.Equal("v", actual.Properties["k"]);
		}

		Assert.Null(await repository.GetAsync(record.Id, record.Timestamp.AddSeconds(1), cancellationToken: Token).ConfigureAwait(true));
		Assert.Null(await repository.GetAsync(Guid.NewGuid(), record.Timestamp, cancellationToken: Token).ConfigureAwait(true));
	}

	[Fact]
	public async Task Search_WithoutExceptions_DoesNotReadThemAsync()
	{
		(LogQueryRepository repository, ScratchDatabase database) = await CreateAsync();
		await WriteAsync(database, Entry("full", s_month) with { Exception = "boom" });

		LogRecord record = Assert.Single((await repository.SearchAsync(Query with { ExcludeException = true }, Token).ConfigureAwait(true)).Records);
		LogRecord? read = await repository.GetAsync(record.Id, record.Timestamp, excludeException: true, Token).ConfigureAwait(true);

		Assert.Equal(((string?)null, "full"), (record.Exception, record.Message));
		Assert.Equal(((string?)null, "full"), (read!.Exception, read.Message));
	}

	[Fact]
	public async Task Search_PagesAcrossMonthsWithEqualTimestamps_ReturnEveryEntryOnceAsync()
	{
		(LogQueryRepository repository, ScratchDatabase database) = await CreateAsync();
		await WriteAsync(database, [.. Enumerable.Range(0, 5).Select(static i => Entry($"old {i}", s_month.AddSeconds(-1)))]);
		await WriteAsync(database, [.. Enumerable.Range(0, 5).Select(static i => Entry($"new {i}", s_month))]);

		LogQuery query = Query with { PageSize = 3 };
		List<LogRecord> records = [];
		int pages = 0;
		for (string? cursor = null; pages == 0 || cursor is not null; pages++)
		{
			LogPage page = await repository.SearchAsync(query with { Cursor = cursor }, Token).ConfigureAwait(true);
			records.AddRange(page.Records);
			cursor = page.NextCursor;
			Assert.True(pages < 10, "The cursor does not advance.");

			// Entries written between two pages: a newer one is never returned, and nothing already there is lost.
			if (pages == 0)
			{
				await WriteAsync(database, Entry("later", s_month.AddHours(1)));
			}
		}

		Assert.Equal(4, pages);
		Assert.Equal(10, records.Select(static record => record.Id).Distinct().Count());
		Assert.Equal(10, records.Count);
		Assert.Equal(records.OrderByDescending(static record => record.Timestamp).Select(static record => record.Timestamp), records.Select(static record => record.Timestamp));
		Assert.DoesNotContain(records, static record => record.Message == "later");
	}

	[Fact]
	public async Task Search_LastPageThatIsFull_HasNoCursorAsync()
	{
		(LogQueryRepository repository, ScratchDatabase database) = await CreateAsync();
		await WriteAsync(database, Entry("one", s_month), Entry("two", s_month));

		LogPage page = await repository.SearchAsync(Query with { PageSize = 2 }, Token).ConfigureAwait(true);

		Assert.Equal(2, page.Records.Count);
		Assert.Null(page.NextCursor);
	}

	[Fact]
	public async Task Search_ExceptionText_IsMatchedOnlyWhenAskedForAsync()
	{
		(LogQueryRepository repository, ScratchDatabase database) = await CreateAsync();
		await WriteAsync(database, Entry("request failed", s_month) with { Exception = "TimeoutException at Orders" });

		Assert.Empty(await MessagesAsync(repository, Query with { Text = "TimeoutException" }));
		Assert.Single(await MessagesAsync(repository, Query with { Text = "TimeoutException", SearchExceptionText = true }));
		Assert.Single(await MessagesAsync(repository, Query with { Text = "request", SearchExceptionText = true }));
		Assert.Empty(await MessagesAsync(repository, Query with { Text = "absent", SearchExceptionText = true }));
	}

	// The web search syntax of PostgreSQL accepts any input.
	[Theory]
	[InlineData("\"unterminated")]
	[InlineData("-")]
	[InlineData("a & | ! ( :*")]
	[InlineData("'); DROP TABLE logging.logs; --")]
	[InlineData("or or \"\"")]
	[InlineData("\\")]
	public async Task Search_OddSyntax_IsAcceptedAsync(string text)
	{
		(LogQueryRepository repository, ScratchDatabase database) = await CreateAsync();
		await WriteAsync(database, Entry("kept", s_month));

		_ = await repository.SearchAsync(Query with { Text = text, SearchExceptionText = true }, Token).ConfigureAwait(true);

		Assert.Equal(["kept"], await MessagesAsync(repository, Query));
	}

	[Theory]
	[InlineData("disk")]
	[InlineData("\"disk full\"")]
	[InlineData("disk -full")]
	[InlineData("-disk")]
	[InlineData("full or host")]
	[InlineData("web-1.example.com")]
	[InlineData("tail")]
	[InlineData("  ")]
	public async Task MatchText_SameTextAsASearch_FindsTheSameEntriesAsync(string text)
	{
		(LogQueryRepository repository, ScratchDatabase database) = await CreateAsync();
		string[] messages =
		[
			"disk full",
			"full disk",
			"disk ok",
			"host web-1.example.com is down",

			// Beyond the indexed length: neither the search nor the match finds the last word.
			new string(' ', 100_000) + "tail",
		];
		await WriteAsync(database, [.. messages.Select(static (message, i) => Entry(message, s_month.AddSeconds(i)))]);

		IReadOnlyList<bool> matches = await repository.MatchTextAsync(text, messages, Token).ConfigureAwait(true);
		string[] found = await MessagesAsync(repository, Query with { Text = text });

		Assert.Equal(messages.Length, matches.Count);
		Assert.Equal(found.Order(), messages.Where((_, i) => matches[i]).Order());
		Assert.Equal(text == "tail", found.Length == 0);
	}

	[Theory]
	[InlineData("message", "message_search")]
	[InlineData("exception", "exception_search")]
	[InlineData("trace", "trace_id")]
	[InlineData("application", "application_id_timestamp")]
	[InlineData("properties", "properties_idx")]
	public async Task Search_Plan_UsesTheIndexOfTheFilterAsync(string filter, string index)
	{
		(_, ScratchDatabase database) = await CreateAsync();
		await ExecuteAsync(database,
			"INSERT INTO logging.logs (application_id, timestamp, level, message, exception, trace_id, properties) "
			+ "SELECT '11111111-2222-3333-4444-555555555555', now(), 'Information', 'common ' || g, 'common ' || g, 'trace' || g, hstore('n', g::text) "
			+ "FROM generate_series(1, 20000) AS g");
		await ExecuteAsync(database, "ANALYZE logging.logs");
		LogQuery query = new() { From = DateTimeOffset.UtcNow.AddDays(-1), To = DateTimeOffset.UtcNow.AddDays(1) };
		query = filter switch
		{
			"message" => query with { Text = "rare" },
			"exception" => query with { Text = "rare", SearchExceptionText = true },
			"trace" => query with { TraceId = "trace7" },
			"application" => query with { ApplicationIds = [s_second] },
			_ => query with { Properties = Properties(("n", "7")) },
		};

		NpgsqlCommand command = database.DataSource.CreateCommand();
		await using (command.ConfigureAwait(true))
		{
			command.CommandText = "EXPLAIN " + LogQueryRepository.BuildSearch(query, command.Parameters);
			System.Text.StringBuilder plan = new();
			NpgsqlDataReader reader = await command.ExecuteReaderAsync(Token).ConfigureAwait(true);
			await using (reader.ConfigureAwait(true))
			{
				while (await reader.ReadAsync(Token).ConfigureAwait(true))
				{
					plan.AppendLine(reader.GetString(0));
				}
			}

			Assert.Contains(index, plan.ToString(), StringComparison.Ordinal);
		}
	}

	[Fact]
	public async Task Search_StatementOverTheTimeout_IsCancelledByTheServerAsync()
	{
		(_, ScratchDatabase database) = await CreateAsync();
		LogQueryRepository repository = new(database.DataSource, TimeSpan.FromMilliseconds(200));
		NpgsqlConnection blocker = await database.DataSource.OpenConnectionAsync(Token).ConfigureAwait(true);
		await using (blocker.ConfigureAwait(true))
		{
			NpgsqlCommand locking = new("BEGIN; LOCK TABLE logging.logs IN ACCESS EXCLUSIVE MODE", blocker);
			await using (locking.ConfigureAwait(true))
			{
				await locking.ExecuteNonQueryAsync(Token).ConfigureAwait(true);
			}

			PostgresException exception = await Assert.ThrowsAsync<PostgresException>(() => repository.SearchAsync(Query, Token)).ConfigureAwait(true);

			Assert.Equal("57014", exception.SqlState);
		}
	}

	[Fact]
	public async Task Registration_QueryStoreOnVersionOne_FailsTheStartAndTheWriterDoesNotAsync()
	{
		ScratchDatabase database = await ScratchDatabase.CreateAsync(fixture.ConnectionString, Token).ConfigureAwait(true);
		_databases.Add(database);
		await SchemaScripts.InstallLoggingAsync(database.DataSource, 1, Token).ConfigureAwait(true);

		using (IHost writer = BuildHost(database, static services => services.AddLogManagementPostgreSqlInfrastructure()))
		{
			await writer.StartAsync(Token).ConfigureAwait(true);
			await writer.StopAsync(Token).ConfigureAwait(true);
		}

		using IHost reader = BuildHost(database, static services => services
			.AddLogManagementPostgreSqlInfrastructure()
			.AddLogManagementPostgreSqlQuery());
		InvalidOperationException exception = await Assert.ThrowsAsync<InvalidOperationException>(() => reader.StartAsync(Token)).ConfigureAwait(true);

		Assert.Contains("version 2", exception.Message, StringComparison.Ordinal);
	}

	[Fact]
	public async Task Registration_QueryStore_IsResolvedAsync()
	{
		(_, ScratchDatabase database) = await CreateAsync();
		using IHost host = BuildHost(database, static services => services.AddLogManagementPostgreSqlQuery(serviceKey: "logs"));
		await host.StartAsync(Token).ConfigureAwait(true);

		ILogQueryRepository? repository = host.Services.GetKeyedService<ILogQueryRepository>("logs");

		Assert.NotNull(repository);
		await host.StopAsync(Token).ConfigureAwait(true);
	}

	private static IHost BuildHost(ScratchDatabase database, Action<IServiceCollection> register)
	{
		HostApplicationBuilder builder = Host.CreateApplicationBuilder();
		builder.Services.AddSingleton(database.DataSource);
		register(builder.Services);

		return builder.Build();
	}

	private static LogEntry Entry(string message, DateTimeOffset timestamp)
		=> new() { ApplicationId = s_first, Timestamp = timestamp, Level = "Information", Message = message };

	private static LogEntry WithProperties(LogEntry entry, params (string Key, string Value)[] properties)
	{
		foreach ((string key, string value) in properties)
		{
			entry.Properties[key] = value;
		}

		return entry;
	}

	private static Dictionary<string, string> Properties(params (string Key, string Value)[] properties)
		=> properties.ToDictionary(static property => property.Key, static property => property.Value);

	private static async Task<string[]> MessagesAsync(LogQueryRepository repository, LogQuery query)
		=> [.. (await repository.SearchAsync(query, Token).ConfigureAwait(true)).Records.Select(static record => record.Message)];

	private static Task WriteAsync(ScratchDatabase database, params LogEntry[] entries)
		=> new LogRepository(database.DataSource, NullLogger<LogRepository>.Instance).WriteAsync(entries, Token);

	private static Task ExecuteAsync(ScratchDatabase database, string sql) => SchemaScripts.RunAsync(database.DataSource, sql, Token);

	private async Task<(LogQueryRepository Repository, ScratchDatabase Database)> CreateAsync()
	{
		ScratchDatabase database = await ScratchDatabase.CreateAsync(fixture.ConnectionString, Token).ConfigureAwait(true);
		_databases.Add(database);
		await SchemaScripts.InstallLoggingAsync(database.DataSource, cancellationToken: Token).ConfigureAwait(true);

		// The data source was made before the scripts added hstore.
		NpgsqlConnection connection = await database.DataSource.OpenConnectionAsync(Token).ConfigureAwait(true);
		await using (connection.ConfigureAwait(true))
		{
			await connection.ReloadTypesAsync(Token).ConfigureAwait(true);
		}

		return (new LogQueryRepository(database.DataSource, TimeSpan.FromSeconds(30)), database);
	}
}
