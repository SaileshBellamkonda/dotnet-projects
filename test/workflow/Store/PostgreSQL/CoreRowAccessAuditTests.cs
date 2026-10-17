// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Workflow.Store;

/// <summary>
/// Proves the row-access audit of <c>core</c>: recording takes duplicate keys and overlapping callers, writes nothing for an
/// entry that is still fresh, and the application lookups audit exactly the rows they return.
/// </summary>
/// <param name="fixture">The shared container fixture, injected by xUnit via <see cref="PostgreSqlCollection"/>.</param>
[Collection(nameof(PostgreSqlCollection))]
[Trait("Category", "Docker")]
[SuppressMessage("Maintainability", "CA1515:Consider making public types internal",
	Justification = "xUnit test class; must be public for test discovery.")]
[SuppressMessage("Security", "CA2100:Review SQL queries for security vulnerabilities",
	Justification = "Every statement in this file is fixed text; the values travel as parameters.")]
public sealed class CoreRowAccessAuditTests(PostgreSqlContainerFixture fixture)
{
	private const string RECORD = "CALL core.sp_record_row_access_set('core', @table, @keys, INTERVAL '0 seconds')";
	private const string RECORD_HOURLY = "CALL core.sp_record_row_access_set('core', @table, @keys, INTERVAL '1 hour')";

	/// <summary>The writing transaction and time of one entry, which change when it is rewritten.</summary>
	private const string ENTRY_VERSION =
		"SELECT xmin::TEXT || ' ' || last_accessed_at::TEXT FROM core.audit_table_row_last_accessed WHERE table_name = @value AND primary_key_data ->> 'id' = '1'";

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task Record_WithDuplicateKeys_WritesOneRowPerKey()
	{
		string table = NewProbeTable();

		await RecordAsync(table, ["{\"id\": \"1\"}", "{\"id\": \"1\"}", "{\"id\": \"2\"}"]);

		List<string> keys = await QueryTextsAsync(
			"SELECT primary_key_data ->> 'id' FROM core.audit_table_row_last_accessed WHERE table_name = @value ORDER BY 1",
			table);
		Assert.Equal(["1", "2"], keys);
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task Record_ByOverlappingCallersInOppositeOrder_DoesNotDeadlock()
	{
		const int KEY_COUNT = 500;
		const int ROUNDS = 25;

		string table = NewProbeTable();
		string[] ascending = [.. Enumerable.Range(0, KEY_COUNT).Select(i => $"{{\"id\": \"{i:D4}\"}}")];
		string[] descending = [.. ascending.Reverse()];

		for (int round = 0; round < ROUNDS; round++)
		{
			// A deadlock surfaces as a PostgresException with SQLSTATE 40P01 and fails the test.
			await Task.WhenAll(
				Task.Run(() => RecordAsync(table, ascending), TestContext.Current.CancellationToken),
				Task.Run(() => RecordAsync(table, descending), TestContext.Current.CancellationToken));
		}
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task Record_OfAFreshEntry_RewritesNothingAndAssignsNoTransactionId()
	{
		CancellationToken ct = TestContext.Current.CancellationToken;
		string table = NewProbeTable();
		await RecordAsync(table, ["{\"id\": \"1\"}"]);
		string written = Assert.Single(await QueryTextsAsync(ENTRY_VERSION, table));

		NpgsqlConnection connection = await fixture.DataSource.OpenConnectionAsync(ct).ConfigureAwait(true);
		await using (connection.ConfigureAwait(true))
		{
			NpgsqlTransaction transaction = await connection.BeginTransactionAsync(ct).ConfigureAwait(true);
			await using (transaction.ConfigureAwait(true))
			{
				await RecordAsync(connection, RECORD_HOURLY, table, ["{\"id\": \"1\"}"]);

				NpgsqlCommand transactionId = new("SELECT txid_current_if_assigned() IS NULL", connection, transaction);
				await using (transactionId.ConfigureAwait(true))
				{
					// A row lock assigns one too, so this also says that the entry was not locked.
					Assert.True((bool?)await transactionId.ExecuteScalarAsync(ct).ConfigureAwait(true));
				}

				await transaction.CommitAsync(ct).ConfigureAwait(true);
			}

			// A new key beside the fresh one is still recorded.
			await RecordAsync(connection, RECORD_HOURLY, table, ["{\"id\": \"1\"}", "{\"id\": \"2\"}"]);
		}

		Assert.Equal(written, Assert.Single(await QueryTextsAsync(ENTRY_VERSION, table)));
		Assert.Equal(
			["1", "2"],
			await QueryTextsAsync("SELECT primary_key_data ->> 'id' FROM core.audit_table_row_last_accessed WHERE table_name = @value ORDER BY 1", table));
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task Record_OfAStaleEntry_RewritesIt()
	{
		string table = NewProbeTable();
		await RecordAsync(table, ["{\"id\": \"1\"}"]);
		_ = await QueryTextsAsync(
			"UPDATE core.audit_table_row_last_accessed SET last_accessed_at = now() - INTERVAL '2 hours' WHERE table_name = @value RETURNING table_name",
			table);

		NpgsqlConnection connection = await fixture.DataSource.OpenConnectionAsync(TestContext.Current.CancellationToken).ConfigureAwait(true);
		await using (connection.ConfigureAwait(true))
		{
			await RecordAsync(connection, RECORD_HOURLY, table, ["{\"id\": \"1\"}"]);
		}

		Assert.Equal(
			["true"],
			await QueryTextsAsync(
				"SELECT (last_accessed_at > now() - INTERVAL '1 hour')::TEXT FROM core.audit_table_row_last_accessed WHERE table_name = @value",
				table));
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	[SuppressMessage("Reliability", "CA2025:Ensure tasks using 'IDisposable' instances complete before the instances are disposed",
		Justification = "The task is awaited before its connection is disposed; when an assertion fails first, the test is over.")]
	public async Task Record_ByConcurrentFirstAccesses_RecordsOnce()
	{
		CancellationToken ct = TestContext.Current.CancellationToken;
		string table = NewProbeTable();

		NpgsqlConnection first = await fixture.DataSource.OpenConnectionAsync(ct).ConfigureAwait(true);
		await using (first.ConfigureAwait(true))
		{
			NpgsqlConnection second = await fixture.DataSource.OpenConnectionAsync(ct).ConfigureAwait(true);
			await using (second.ConfigureAwait(true))
			{
				NpgsqlTransaction transaction = await first.BeginTransactionAsync(ct).ConfigureAwait(true);
				await using (transaction.ConfigureAwait(true))
				{
					await RecordAsync(first, RECORD_HOURLY, table, ["{\"id\": \"1\"}"]);

					// The second caller does not see the uncommitted entry, so it inserts too and waits on the first's.
					Task waiting = RecordAsync(second, RECORD_HOURLY, table, ["{\"id\": \"1\"}"]);
					await WaitForLockWaitAsync(second.ProcessID, waiting).ConfigureAwait(true);
					await transaction.CommitAsync(ct).ConfigureAwait(true);
					await waiting.ConfigureAwait(true);
				}
			}
		}

		_ = Assert.Single(await QueryTextsAsync(ENTRY_VERSION, table));
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task GetApplicationsByIds_AuditsOnlyTheApplicationItReturns()
	{
		Guid existing = await InsertApplicationAsync();
		Guid unknown = Guid.NewGuid();

		List<string> returned = await QueryTextsAsync(
			"SELECT id::TEXT FROM core.fn_get_applications_by_ids(@value)",
			new[] { existing, unknown });

		Assert.Equal([existing.ToString()], returned);
		Assert.Equal([existing.ToString()], await AuditedApplicationsAsync(existing, unknown));
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task GetApplicationInternal_AuditsOnlyTheApplicationItReturns()
	{
		// The public lookups filter the identifiers first, so only the helper itself can be handed an unknown one.
		Guid existing = await InsertApplicationAsync();
		Guid unknown = Guid.NewGuid();

		List<string> returned = await QueryTextsAsync(
			"SELECT id::TEXT FROM core.fn_get_application_internal(@value)",
			new[] { existing, unknown });

		Assert.Equal([existing.ToString()], returned);
		Assert.Equal([existing.ToString()], await AuditedApplicationsAsync(existing, unknown));
	}

	private static string NewProbeTable() => "probe_audit_" + Guid.NewGuid().ToString("N");

	private Task<List<string>> AuditedApplicationsAsync(params Guid[] ids)
		=> QueryTextsAsync(
			"""
			SELECT primary_key_data ->> 'id'
			FROM core.audit_table_row_last_accessed
			WHERE table_schema = 'core' AND table_name = 'applications' AND primary_key_data ->> 'id' = ANY(@value)
			""",
			ids.Select(id => id.ToString()).ToArray());

	private async Task<Guid> InsertApplicationAsync()
	{
		NpgsqlCommand command = fixture.DataSource.CreateCommand("INSERT INTO core.applications (name) VALUES (@name) RETURNING id");
		await using (command.ConfigureAwait(false))
		{
			command.Parameters.AddWithValue("name", "audit-" + Guid.NewGuid().ToString("N"));

			return Assert.IsType<Guid>(await command.ExecuteScalarAsync(TestContext.Current.CancellationToken).ConfigureAwait(false));
		}
	}

	private async Task RecordAsync(string table, string[] keys)
	{
		NpgsqlConnection connection = await fixture.DataSource.OpenConnectionAsync(TestContext.Current.CancellationToken).ConfigureAwait(false);
		await using (connection.ConfigureAwait(false))
		{
			await RecordAsync(connection, RECORD, table, keys).ConfigureAwait(false);
		}
	}

	private static async Task RecordAsync(NpgsqlConnection connection, string call, string table, string[] keys)
	{
		NpgsqlCommand command = new(call, connection);
		await using (command.ConfigureAwait(false))
		{
			command.Parameters.AddWithValue("table", table);
			command.Parameters.AddWithValue("keys", NpgsqlDbType.Array | NpgsqlDbType.Jsonb, keys);

			await command.ExecuteNonQueryAsync(TestContext.Current.CancellationToken).ConfigureAwait(false);
		}
	}

	private async Task WaitForLockWaitAsync(int processId, Task waiting)
	{
		using CancellationTokenSource deadline = CancellationTokenSource.CreateLinkedTokenSource(TestContext.Current.CancellationToken);
		deadline.CancelAfter(TimeSpan.FromSeconds(30));

		while ((await QueryTextsAsync("SELECT wait_event_type FROM pg_stat_activity WHERE pid = @value AND wait_event_type = 'Lock'", processId).ConfigureAwait(false)).Count == 0)
		{
			Assert.False(waiting.IsCompleted, "The second caller finished without waiting for the first.");
			await Task.Delay(TimeSpan.FromMilliseconds(25), deadline.Token).ConfigureAwait(false);
		}
	}

	private async Task<List<string>> QueryTextsAsync(string sql, object value)
	{
		List<string> texts = [];

		NpgsqlCommand command = fixture.DataSource.CreateCommand(sql);
		await using (command.ConfigureAwait(false))
		{
			command.Parameters.AddWithValue("value", value);

			NpgsqlDataReader reader = await command.ExecuteReaderAsync(TestContext.Current.CancellationToken).ConfigureAwait(false);
			await using (reader.ConfigureAwait(false))
			{
				while (await reader.ReadAsync(TestContext.Current.CancellationToken).ConfigureAwait(false))
				{
					texts.Add(reader.GetString(0));
				}
			}
		}

		return texts;
	}
}
