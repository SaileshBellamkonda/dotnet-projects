// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using Microsoft.Extensions.DependencyInjection;

namespace GoldBull.LogMgmt.Evidence;

/// <summary>The read of an export by arrival, and the records of what left.</summary>
/// <param name="fixture">The shared container fixture, injected by xUnit via <see cref="LogMgmtPostgreSqlCollection"/>.</param>
[Collection(nameof(LogMgmtPostgreSqlCollection))]
[Trait("Category", "Docker")]
[SuppressMessage("Maintainability", "CA1515:Consider making public types internal", Justification = "xUnit test class; must be public for test discovery.")]
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
[SuppressMessage("Security", "CA2100:Review SQL queries for security vulnerabilities", Justification = "Every statement is built by the store or is a literal of a test.")]
public sealed class LogExportStoreTests(LogMgmtPostgreSqlContainerFixture fixture) : LogEvidenceTestBase(fixture)
{
	private static readonly DateTimeOffset s_from = new(2020, 4, 1, 0, 0, 0, TimeSpan.Zero);

	private LogExportStore Store => new(Database.DataSource);

	private static LogExportQuery Query => new() { ReceivedFrom = s_from, ReceivedTo = s_from.AddDays(1), Limit = 100 };

	[Fact]
	public async Task Read_PagesByArrivalAcrossMonthsWithoutSkippingAsync()
	{
		// Equal arrival times across a page boundary, and an old entry that arrived late.
		await InsertAsync("03", "2020-04-01 10:00+00", "c1");
		await InsertAsync("02", "2020-04-01 10:00+00", "c2");
		await InsertAsync("01", "2020-04-01 10:00+00", "c3");
		await InsertAsync("03", "2020-04-01 09:00+00", "b");
		await InsertAsync("01", "2020-04-01 11:00+00", "late");
		await InsertAsync("03", "2020-04-01 00:00+00", "a");
		await InsertAsync("03", "2020-03-31 23:59+00", "before");
		await InsertAsync("03", "2020-04-02 00:00+00", "after");

		List<LogExportEntry> read = [];
		LogExportQuery query = Query with { Limit = 2 };
		while ((await Store.ReadAsync(query, Token)).Entries is { Count: > 0 } page)
		{
			read.AddRange(page);
			query = query with { AfterReceivedAt = page[^1].ReceivedAt, AfterId = page[^1].Record.Id };
		}

		Assert.Equal(6, read.Count);
		Assert.Equal(["a", "b"], read.Take(2).Select(static entry => entry.Record.Message));
		Assert.Equal(["c1", "c2", "c3"], read.Skip(2).Take(3).Select(static entry => entry.Record.Message).Order(StringComparer.Ordinal));
		Assert.Equal("late", read[5].Record.Message);
		Assert.Equal("v", read[0].Record.Properties["k"]);
	}

	[Fact]
	public async Task Read_LargeEntries_EndsThePageWhenABatchIsFullAndGoesOnAsync()
	{
		for (int minute = 1; minute <= 5; minute++)
		{
			await InsertAsync("03", $"2020-04-01 10:0{minute}+00", new string('x', 500_000));
		}

		LogExportPage first = await Store.ReadAsync(Query, Token);
		LogExportPage rest = await Store.ReadAsync(
			Query with { AfterReceivedAt = first.Entries[^1].ReceivedAt, AfterId = first.Entries[^1].Record.Id }, Token);

		Assert.Equal((3, true), (first.Entries.Count, first.HasMore));
		Assert.Equal((2, false), (rest.Entries.Count, rest.HasMore));
	}

	[Fact]
	public async Task Read_NarrowsByApplicationAndLevelAndLeavesExceptionsBehindAsync()
	{
		await RunAsync(
			"INSERT INTO logging.logs (application_id, timestamp, level, message, exception, created_at) VALUES "
			+ "('11111111-2222-3333-4444-555555555555', '2020-03-15+00', 'Error', 'mine', 'boom', '2020-04-01 01:00+00'),"
			+ "('11111111-2222-3333-4444-555555555555', '2020-03-15+00', 'Debug', 'low', NULL, '2020-04-01 01:00+00'),"
			+ "('22222222-2222-3333-4444-555555555555', '2020-03-15+00', 'Error', 'other', NULL, '2020-04-01 01:00+00')");
		LogExportQuery query = Query with { ApplicationIds = [Guid.Parse("11111111-2222-3333-4444-555555555555")], MinimumLevel = "Warning" };

		LogExportEntry full = Assert.Single((await Store.ReadAsync(query, Token)).Entries);
		LogExportEntry without = Assert.Single((await Store.ReadAsync(query with { ExcludeException = true }, Token)).Entries);

		Assert.Equal(("mine", "boom"), (full.Record.Message, full.Record.Exception));
		Assert.Null(without.Record.Exception);
		Assert.Empty((await Store.ReadAsync(query with { ApplicationIds = [] }, Token)).Entries);
	}

	[Fact]
	public async Task Read_EachPartitionUsesTheArrivalIndexAsync()
	{
		NpgsqlConnection connection = await Database.DataSource.OpenConnectionAsync(Token);
		await using (connection.ConfigureAwait(true))
		{
			NpgsqlCommand command = new() { Connection = connection };
			await using (command.ConfigureAwait(true))
			{
				command.CommandText = "SET enable_seqscan = off; EXPLAIN " + LogExportStore.Build(
					Query with { AfterReceivedAt = s_from, AfterId = Guid.Empty }, command.Parameters);
				StringBuilder plan = new();
				NpgsqlDataReader reader = await command.ExecuteReaderAsync(Token);
				await using (reader.ConfigureAwait(true))
				{
					while (await reader.ReadAsync(Token))
					{
						plan.AppendLine(reader.GetString(0));
					}
				}

				Assert.Contains("logs_2020_01_created_at", plan.ToString(), StringComparison.Ordinal);
				Assert.DoesNotContain("Seq Scan", plan.ToString(), StringComparison.Ordinal);
			}
		}
	}

	[Fact]
	public async Task Read_WithoutTheIndex_RefusesAsync()
	{
		await RunAsync("DROP INDEX logging.idx_logging_logs_created_at; CREATE INDEX idx_logging_logs_created_at ON ONLY logging.logs (created_at, id)");

		InvalidOperationException exception = await Assert.ThrowsAsync<InvalidOperationException>(() => Store.ReadAsync(Query, Token));

		Assert.Contains("index-logs", exception.Message, StringComparison.Ordinal);
	}

	[Fact]
	public async Task Record_IsStoredAsync()
	{
		await Store.RecordAsync(
			new LogExportRecord { Destination = "siem", ReceivedFrom = s_from, ReceivedTo = s_from, EntryCount = 3, RejectedCount = 1, Actor = "alice" },
			Token);

		Assert.Equal("siem/3/1/alice", await ScalarAsync("SELECT destination || '/' || entry_count || '/' || rejected_count || '/' || actor FROM logging.exports"));
	}

	[Fact]
	public async Task Host_OnADatabaseWithoutTheScript_RefusesToStartAsync()
	{
		await RunAsync("DELETE FROM core.schema_versions WHERE schema_name = 'logging' AND version = 5");
		using SchemaCheckHost exporting = new(Database.DataSource, static services => services.AddLogManagementPostgreSqlExport());

		InvalidOperationException exception = await Assert.ThrowsAsync<InvalidOperationException>(() => exporting.StartAsync(Token));

		Assert.Contains("export", exception.Message, StringComparison.Ordinal);
	}
}
