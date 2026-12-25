// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Management.Archive.PostgreSQL;

/// <summary>
/// The configuration version table and its functions, called directly. The expectations are those of <see cref="IConfigArchiveStore"/> and of the
/// schema rules in <c>docs/dev/sql.md</c>.
/// </summary>
/// <param name="fixture">The shared container fixture, injected by xUnit via <see cref="NetTillerPostgreSqlCollection"/>.</param>
[Collection(nameof(NetTillerPostgreSqlCollection))]
[Trait("Category", "Docker")]
[SuppressMessage("Maintainability", "CA1515:Consider making public types internal", Justification = "xunit discovers only public test classes.")]
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
[SuppressMessage("Security", "CA2100:Review SQL queries for security vulnerabilities",
	Justification = "Every statement is a fixed literal or is built from values that the test itself generates.")]
public sealed class ConfigArchiveSchemaTests(NetTillerPostgreSqlContainerFixture fixture)
{
	private static CancellationToken Token => TestContext.Current.CancellationToken;

	[Fact]
	public async Task Add_StoresAVersionOnlyWhenHashOrTextDiffersFromTheLatestOne()
	{
		string key = NewKey();

		(string status, long first) = await AddAsync(key, "one", "hash-1");
		(string unchanged, long same) = await AddAsync(key, "one", "hash-1");
		(_, long otherHash) = await AddAsync(key, "one", "hash-2");
		(_, long otherText) = await AddAsync(key, "two", "hash-2");
		(string returned, long again) = await AddAsync(key, "one", "hash-1");

		Assert.Equal("added", status);
		Assert.Equal("unchanged", unchanged);
		Assert.Equal(first, same);
		Assert.Equal("added", returned);
		Assert.True(first < otherHash && otherHash < otherText && otherText < again);
		Assert.Equal(again, await ReadAsync<long>($"SELECT version_id FROM nettiller.fn_get_latest_config_version('{key}', 'Running')"));
		Assert.Equal([again, otherText], await IdsAsync($"SELECT version_id FROM nettiller.fn_list_config_versions('{key}', 'Running', 2)"));
	}

	[Fact]
	public async Task Add_ByManyCallersAtOnce_StoresOneVersion()
	{
		string key = NewKey();

		(string Status, long Id)[] answers = await Task.WhenAll(Enumerable.Range(0, 20).Select(_ => AddAsync(key, "one", "hash-1")));

		Assert.Single(answers, static answer => answer.Status == "added");
		Assert.Single(answers.Select(static answer => answer.Id).Distinct());
	}

	// A claim of the lease store on the same device key holds its own advisory lock, which an add does not wait for.
	[Fact]
	public async Task Add_DoesNotWaitForALeaseClaimOfTheSameKey()
	{
		string key = NewKey();
		NpgsqlConnection connection = await fixture.DataSource.OpenConnectionAsync(Token);
		await using (connection)
		{
			NpgsqlTransaction transaction = await connection.BeginTransactionAsync(Token);
			await using (transaction)
			{
				NpgsqlCommand claim = new($"SELECT status FROM nettiller.fn_try_acquire_lease('{key}', 1, 1, 1000)", connection, transaction);
				await using (claim)
				{
					_ = await claim.ExecuteScalarAsync(Token);
				}

				Assert.Equal("added", (await AddAsync(key, "one", "hash-1").WaitAsync(TimeSpan.FromSeconds(10), Token)).Status);
			}
		}
	}

	// Under a snapshot taken before the lock is granted, two adds of one content would both find no version of it.
	[Theory]
	[InlineData("REPEATABLE READ")]
	[InlineData("SERIALIZABLE")]
	public async Task Add_UnderASnapshotIsolationLevel_IsRefused(string level)
	{
		PostgresException refused = await Assert.ThrowsAsync<PostgresException>(() => ExecuteAsync(
			$"BEGIN ISOLATION LEVEL {level}; SELECT * FROM nettiller.fn_add_config_version('k', 'Running', NULL, 'cisco_ios', 'one', 'h', FALSE, now(), NULL); COMMIT"));

		Assert.Equal("25000", refused.SqlState);
	}

	// The message of a refusal reaches logs, so it names the parameter and never the value.
	[Theory]
	[InlineData("NULL, 'Running', NULL, 'cisco_ios', 'secret', 'h', FALSE, now(), NULL")]
	[InlineData("'', 'Running', NULL, 'cisco_ios', 'secret', 'h', FALSE, now(), NULL")]
	[InlineData("repeat('k', 513), 'Running', NULL, 'cisco_ios', 'secret', 'h', FALSE, now(), NULL")]
	[InlineData("'k', 'Candidate', NULL, 'cisco_ios', 'secret', 'h', FALSE, now(), NULL")]
	[InlineData("'k', 'Running', NULL, NULL, 'secret', 'h', FALSE, now(), NULL")]
	[InlineData("'k', 'Running', NULL, 'cisco_ios', NULL, 'h', FALSE, now(), NULL")]
	[InlineData("'k', 'Running', NULL, 'cisco_ios', 'secret', NULL, FALSE, now(), NULL")]
	[InlineData("'k', 'Running', NULL, 'cisco_ios', 'secret', 'h', NULL, now(), NULL")]
	[InlineData("'k', 'Running', NULL, 'cisco_ios', 'secret', 'h', FALSE, NULL, NULL")]
	public async Task Add_OfAnInvalidArgument_IsRefused(string arguments)
	{
		PostgresException refused = await Assert.ThrowsAsync<PostgresException>(
			() => ExecuteAsync($"SELECT * FROM nettiller.fn_add_config_version({arguments})"));

		Assert.Equal("22023", refused.SqlState);
		Assert.DoesNotContain("secret", refused.Message, StringComparison.Ordinal);
	}

	[Fact]
	public async Task Purge_KeepsTheNewestVersionsOfEachHistoryOfOneDevice()
	{
		string key = NewKey();
		string other = NewKey();
		for (int number = 1; number <= 3; number++)
		{
			_ = await AddAsync(key, $"running {number}", $"hash-{number}");
			_ = await AddAsync(other, $"running {number}", $"hash-{number}");
		}

		_ = await AddAsync(key, "startup", "hash-1", "Startup");
		long[] newest = await IdsAsync($"SELECT version_id FROM nettiller.fn_list_config_versions('{key}', 'Running', 2)");

		Assert.Equal(0, await ReadAsync<int>($"SELECT nettiller.fn_purge_config_versions('{key}', 0)"));
		Assert.Equal(1, await ReadAsync<int>($"SELECT nettiller.fn_purge_config_versions('{key}', 2)"));

		Assert.Equal(newest, await IdsAsync($"SELECT version_id FROM nettiller.fn_list_config_versions('{key}', 'Running', 10)"));
		Assert.Single(await IdsAsync($"SELECT version_id FROM nettiller.fn_list_config_versions('{key}', 'Startup', 10)"));
		Assert.Equal(3L, await ReadAsync<long>($"SELECT count(*) FROM nettiller.config_versions WHERE device_key = '{other}'"));
	}

	[Fact]
	public async Task Purge_OfANegativeLimit_IsRefused()
	{
		PostgresException refused = await Assert.ThrowsAsync<PostgresException>(() => ExecuteAsync("SELECT nettiller.fn_purge_config_versions('k', -1)"));

		Assert.Equal("22023", refused.SqlState);
	}

	// Only the functions that give a version back record access; an add and the device list return no version.
	[Fact]
	public async Task Reads_RecordTheAccessOfEveryVersionTheyReturn()
	{
		string key = NewKey();
		(_, long first) = await AddAsync(key, "one", "hash-1");
		(_, long second) = await AddAsync(key, "two", "hash-2");
		(_, long third) = await AddAsync(key, "three", "hash-3");
		Assert.Equal(1L, await ReadAsync<long>($"SELECT count(*) FROM nettiller.fn_list_config_devices() AS d WHERE d.device_key = '{key}'"));
		Assert.Equal(0L, await RecordedAsync(first, second, third));

		_ = await IdsAsync($"SELECT version_id FROM nettiller.fn_get_config_version({first})");
		Assert.Equal(1L, await RecordedAsync(first, second, third));

		_ = await IdsAsync($"SELECT version_id FROM nettiller.fn_get_latest_config_version('{key}', 'Running')");
		Assert.Equal(2L, await RecordedAsync(first, second, third));

		_ = await IdsAsync($"SELECT version_id FROM nettiller.fn_list_config_versions('{key}', 'Running', 10)");
		Assert.Equal(3L, await RecordedAsync(first, second, third));
	}

	// Ordinal order, as the store contract lists devices: an order by culture puts "a" before "B".
	[Fact]
	public async Task Devices_AreListedOnceEach_InOrdinalOrder()
	{
		string prefix = NewKey();
		foreach (string suffix in (string[])["-b", "-B", "-a"])
		{
			_ = await AddAsync(prefix + suffix, "one", "hash-1");
			_ = await AddAsync(prefix + suffix, "two", "hash-2");
		}

		string listed = await ReadAsync<string>(
			$"SELECT string_agg(right(d.device_key, 2), ',') FROM nettiller.fn_list_config_devices() AS d WHERE d.device_key LIKE '{prefix}%'");

		Assert.Equal("-B,-a,-b", listed);
	}

	// Append-only (docs/dev/sql.md): no update columns and no trigger.
	[Fact]
	public async Task Versions_AreAppendOnly()
	{
		Assert.Equal(0L, await ReadAsync<long>(
			"SELECT count(*) FROM information_schema.columns WHERE table_schema = 'nettiller' AND table_name = 'config_versions' AND column_name LIKE 'updated%'"));
		Assert.Equal(0L, await ReadAsync<long>("SELECT count(*) FROM pg_trigger WHERE tgrelid = 'nettiller.config_versions'::REGCLASS AND NOT tgisinternal"));
	}

	[Fact]
	public async Task AnApplicationRole_NeedsOnlyUsageAndExecute()
	{
		string role = "app_" + Guid.NewGuid().ToString("N");
		NpgsqlConnection connection = await fixture.DataSource.OpenConnectionAsync(Token);
		await using (connection)
		{
			NpgsqlTransaction transaction = await connection.BeginTransactionAsync(Token);
			await using (transaction)
			{
				NpgsqlCommand command = new($"""
					CREATE ROLE {role};
					GRANT USAGE ON SCHEMA nettiller TO {role};
					GRANT EXECUTE ON ALL ROUTINES IN SCHEMA nettiller TO {role};
					SET LOCAL ROLE {role};
					SELECT status FROM nettiller.fn_add_config_version('{role}', 'Running', NULL, 'cisco_ios', 'one', 'h', FALSE, now(), NULL);
					SELECT config_text FROM nettiller.fn_get_latest_config_version('{role}', 'Running');
					""", connection, transaction);
				await using (command)
				{
					NpgsqlDataReader reader = await command.ExecuteReaderAsync(Token);
					await using (reader)
					{
						Assert.True(await reader.ReadAsync(Token));
						Assert.Equal("added", reader.GetString(0));
						Assert.True(await reader.NextResultAsync(Token));
						Assert.True(await reader.ReadAsync(Token));
						Assert.Equal("one", reader.GetString(0));
					}
				}

				foreach (string statement in (string[])["SELECT config_text FROM nettiller.config_versions", "DELETE FROM nettiller.config_versions"])
				{
					// A failed statement ends the transaction up to the savepoint, which keeps the role.
					await transaction.SaveAsync("direct", Token);
					NpgsqlCommand direct = new(statement, connection, transaction);
					await using (direct)
					{
						PostgresException refused = await Assert.ThrowsAsync<PostgresException>(() => direct.ExecuteNonQueryAsync(Token));
						Assert.Equal(PostgresErrorCodes.InsufficientPrivilege, refused.SqlState);
					}

					await transaction.RollbackAsync("direct", Token);
				}

				await transaction.RollbackAsync(Token);
			}
		}
	}

	private static string NewKey() => "DEVICE-" + Guid.NewGuid().ToString("N");

	private async Task<(string Status, long Id)> AddAsync(string key, string text, string hash, string source = "Running")
	{
		NpgsqlCommand command = fixture.DataSource.CreateCommand(
			"SELECT status, version_id FROM nettiller.fn_add_config_version($1, $2, NULL, 'cisco_ios', $3, $4, FALSE, now(), NULL)");
		await using (command)
		{
			foreach (string value in (string[])[key, source, text, hash])
			{
				_ = command.Parameters.Add(new NpgsqlParameter { Value = value });
			}

			NpgsqlDataReader reader = await command.ExecuteReaderAsync(Token);
			await using (reader)
			{
				Assert.True(await reader.ReadAsync(Token));
				return (reader.GetString(0), reader.GetInt64(1));
			}
		}
	}

	private Task<long> RecordedAsync(params long[] versionIds) => ReadAsync<long>($"""
		SELECT count(*) FROM core.audit_table_row_last_accessed
		WHERE table_schema = 'nettiller' AND table_name = 'config_versions'
			AND (primary_key_data ->> 'version_id')::BIGINT IN ({string.Join(',', versionIds)})
		""");

	private async Task<long[]> IdsAsync(string sql)
	{
		NpgsqlCommand command = fixture.DataSource.CreateCommand(sql);
		await using (command)
		{
			NpgsqlDataReader reader = await command.ExecuteReaderAsync(Token);
			await using (reader)
			{
				List<long> ids = [];
				while (await reader.ReadAsync(Token))
				{
					ids.Add(reader.GetInt64(0));
				}

				return [.. ids];
			}
		}
	}

	private async Task ExecuteAsync(string sql) => await SchemaScripts.RunAsync(fixture.DataSource, sql, Token);

	private async Task<T> ReadAsync<T>(string sql)
	{
		NpgsqlCommand command = fixture.DataSource.CreateCommand(sql);
		await using (command)
		{
			return (T)(await command.ExecuteScalarAsync(Token))!;
		}
	}
}
