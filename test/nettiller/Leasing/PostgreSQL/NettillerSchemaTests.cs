// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Leasing.PostgreSQL;

/// <summary>The lease table and the lease routines of the <c>nettiller</c> schema, called as a store calls them. Every time is the database's clock.</summary>
/// <param name="fixture">The shared container fixture, injected by xUnit via <see cref="NetTillerPostgreSqlCollection"/>.</param>
[Collection(nameof(NetTillerPostgreSqlCollection))]
[Trait("Category", "Docker")]
[SuppressMessage("Maintainability", "CA1515:Consider making public types internal",
	Justification = "xUnit test class; must be public for test discovery.")]
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
[SuppressMessage("Security", "CA2100:Review SQL queries for security vulnerabilities",
	Justification = "Every statement in this file is a fixed literal; values are parameters.")]
public sealed class NettillerSchemaTests(NetTillerPostgreSqlContainerFixture fixture)
{
	private const long LONG_TTL = 60_000;

	private const long SHORT_TTL = 100;

	private static CancellationToken Token => TestContext.Current.CancellationToken;

	[Fact]
	public async Task Acquire_GrantsUpToTheCapacity_ThenAnswersBusyWithTheTimeToTheEarliestExpiry()
	{
		string key = NewKey();

		Answer first = await AcquireAsync(key, slots: 1, capacity: 2);
		Answer second = await AcquireAsync(key, slots: 1, capacity: 2);
		Answer third = await AcquireAsync(key, slots: 1, capacity: 2);

		Assert.Equal("granted", first.Status);
		Assert.Equal(1, first.Slots);
		Assert.Null(first.RetryAfter);
		Assert.Equal("granted", second.Status);
		Assert.True(second.Fence > first.Fence);
		Assert.Equal("busy", third.Status);
		Assert.Null(third.Fence);
		Assert.Null(third.Slots);
		Assert.InRange(third.RetryAfter!.Value, 1, LONG_TTL);
	}

	[Fact]
	public async Task Acquire_GrantsNoMoreSlotsThanTheCapacity()
	{
		Answer granted = await AcquireAsync(NewKey(), slots: 5, capacity: 2);

		Assert.Equal(2, granted.Slots);
	}

	[Fact]
	public async Task Acquire_GrantsSlotsTogetherOrNotAtAll()
	{
		string key = NewKey();
		_ = await AcquireAsync(key, slots: 2, capacity: 3);

		Assert.Equal("busy", (await AcquireAsync(key, slots: 2, capacity: 3)).Status);
		Assert.Equal("granted", (await AcquireAsync(key, slots: 1, capacity: 3)).Status);
	}

	[Fact]
	public async Task Acquire_KeepsTheCapacityOfTheLiveGrants_UntilTheKeyIsFree()
	{
		string key = NewKey();
		Answer first = await AcquireAsync(key, slots: 1, capacity: 1);

		Assert.Equal("busy", (await AcquireAsync(key, slots: 1, capacity: 5)).Status);

		await ReleaseAsync(key, first.Fence!.Value);

		Assert.Equal(5, (await AcquireAsync(key, slots: 5, capacity: 5)).Slots);
	}

	[Fact]
	public async Task Release_FreesTheSlot_AndIgnoresAGrantItDoesNotHold()
	{
		string key = NewKey();
		Answer granted = await AcquireAsync(key, slots: 1, capacity: 1);

		await ReleaseAsync(NewKey(), granted.Fence!.Value);
		await ReleaseAsync(key, long.MaxValue);
		Assert.Equal("busy", (await AcquireAsync(key, slots: 1, capacity: 1)).Status);

		await ReleaseAsync(key, granted.Fence.Value);
		await ReleaseAsync(key, granted.Fence.Value);
		Assert.Equal("granted", (await AcquireAsync(key, slots: 1, capacity: 1)).Status);
	}

	[Fact]
	public async Task Renew_ExtendsALiveGrantByItsTimeToLive()
	{
		string key = NewKey();
		Answer granted = await AcquireAsync(key, slots: 1, capacity: 1);
		DateTime before = await ReadAsync<DateTime>("SELECT expires_at FROM nettiller.device_leases WHERE fence_token = $1", granted.Fence!.Value);
		await ExecuteAsync("SELECT pg_sleep(0.05)");

		Assert.True(await RenewAsync(key, granted.Fence.Value));

		Assert.True(await ReadAsync<DateTime>("SELECT expires_at FROM nettiller.device_leases WHERE fence_token = $1", granted.Fence.Value) > before);
		Assert.True(await ReadAsync<bool>("SELECT updated_at > created_at FROM nettiller.device_leases WHERE fence_token = $1", granted.Fence.Value));
	}

	[Fact]
	public async Task Renew_OfAnotherKeyOrAReleasedGrant_IsFalse()
	{
		string key = NewKey();
		Answer granted = await AcquireAsync(key, slots: 1, capacity: 1);

		Assert.False(await RenewAsync(NewKey(), granted.Fence!.Value));
		await ReleaseAsync(key, granted.Fence.Value);
		Assert.False(await RenewAsync(key, granted.Fence.Value));
	}

	[Fact]
	public async Task Renew_AfterExpiry_IsFalse_AndRemovesTheRow()
	{
		string key = NewKey();
		Answer granted = await AcquireAsync(key, slots: 1, capacity: 1, ttl: SHORT_TTL);
		await ExecuteAsync("SELECT pg_sleep(0.2)");

		Assert.False(await RenewAsync(key, granted.Fence!.Value));

		Assert.Equal(0L, await CountAsync(key));
	}

	[Fact]
	public async Task Acquire_AfterExpiry_TakesTheSlot_AndRemovesTheLapsedRow()
	{
		string key = NewKey();
		_ = await AcquireAsync(key, slots: 1, capacity: 1, ttl: SHORT_TTL);
		await ExecuteAsync("SELECT pg_sleep(0.2)");

		Assert.Equal("granted", (await AcquireAsync(key, slots: 1, capacity: 1)).Status);

		Assert.Equal(1L, await CountAsync(key));
	}

	[Fact]
	public async Task Acquire_ByFiftyCallersAtOnce_NeverExceedsTheCapacity()
	{
		string key = NewKey();

		Answer[] answers = await Task.WhenAll(Enumerable.Range(0, 50).Select(_ => AcquireAsync(key, slots: 1, capacity: 5)));

		Assert.Equal(5, answers.Count(static answer => answer.Status == "granted"));
		Assert.Equal(45, answers.Count(static answer => answer.Status == "busy"));
		Assert.Equal(5, answers.Where(static answer => answer.Fence is not null).Select(static answer => answer.Fence).Distinct().Count());
		Assert.Equal(5L, await CountAsync(key));
	}

	[Fact]
	public async Task Acquire_DoesNotWaitForAClaimOnAnotherKey()
	{
		NpgsqlConnection connection = await fixture.DataSource.OpenConnectionAsync(Token);
		await using (connection.ConfigureAwait(true))
		{
			NpgsqlTransaction transaction = await connection.BeginTransactionAsync(Token);
			await using (transaction.ConfigureAwait(true))
			{
				NpgsqlCommand holding = new("SELECT status FROM nettiller.fn_try_acquire_lease($1, 1, 1, 1000)", connection, transaction)
				{
					Parameters = { new NpgsqlParameter { Value = NewKey() } },
				};
				await using (holding.ConfigureAwait(true))
				{
					_ = await holding.ExecuteScalarAsync(Token);
				}

				Assert.Equal("granted", (await AcquireAsync(NewKey(), slots: 1, capacity: 1).WaitAsync(TimeSpan.FromSeconds(10), Token)).Status);
			}
		}
	}

	// Under a snapshot taken before the lock is granted, two claims would both count the same free slot.
	[Theory]
	[InlineData("REPEATABLE READ")]
	[InlineData("SERIALIZABLE")]
	public async Task Acquire_UnderASnapshotIsolationLevel_IsRefused(string level)
	{
		PostgresException refused = await Assert.ThrowsAsync<PostgresException>(() => ExecuteAsync(
			$"BEGIN ISOLATION LEVEL {level}; SELECT * FROM nettiller.fn_try_acquire_lease('isolation', 1, 1, 1000); COMMIT"));

		Assert.Equal("25000", refused.SqlState);
	}

	[Theory]
	[InlineData("NULL, 1, 1, 1000")]
	[InlineData("'', 1, 1, 1000")]
	[InlineData("repeat('k', 513), 1, 1, 1000")]
	[InlineData("'k', 0, 1, 1000")]
	[InlineData("'k', 1, 0, 1000")]
	[InlineData("'k', 1, 1, 0")]
	[InlineData("'k', NULL, 1, 1000")]
	public async Task Acquire_OfAnInvalidClaim_IsRefused(string arguments)
	{
		PostgresException refused = await Assert.ThrowsAsync<PostgresException>(
			() => ExecuteAsync($"SELECT * FROM nettiller.fn_try_acquire_lease({arguments})"));

		Assert.Equal("22023", refused.SqlState);
	}

	[Fact]
	public async Task Acquire_WithTheLargestTimeToLive_IsCapped()
	{
		Answer granted = await AcquireAsync(NewKey(), slots: 1, capacity: 1, ttl: long.MaxValue);

		Assert.Equal("granted", granted.Status);
	}

	[Fact]
	public async Task Purge_RemovesTheLapsedRowsOfEveryKey_AndNoOther()
	{
		string lapsed = NewKey();
		string live = NewKey();
		_ = await AcquireAsync(lapsed, slots: 1, capacity: 1, ttl: SHORT_TTL);
		_ = await AcquireAsync(live, slots: 1, capacity: 1);
		await ExecuteAsync("SELECT pg_sleep(0.2)");

		Assert.True(await ReadAsync<int>("SELECT nettiller.fn_purge_expired_leases()") >= 1);

		Assert.Equal(0L, await CountAsync(lapsed));
		Assert.Equal(1L, await CountAsync(live));
	}

	// The hot-path list of docs/dev/sql.md: no update trigger. The other table of the schema is that of the configuration archive.
	[Fact]
	public async Task Schema_HoldsTheLeaseTable_WhichIsHotPathAndHasNoTrigger()
	{
		Assert.Equal("config_versions,device_leases",
			await ReadAsync<string>("SELECT string_agg(tablename::TEXT, ',' ORDER BY tablename) FROM pg_tables WHERE schemaname = 'nettiller'"));
		Assert.Equal(0L, await ReadAsync<long>("SELECT count(*) FROM pg_trigger WHERE tgrelid = 'nettiller.device_leases'::REGCLASS AND NOT tgisinternal"));
	}

	[Fact]
	public async Task Routines_BelongToTheOwnerRole_AndPublicCannotExecuteThem()
	{
		Assert.Equal(11L, await ReadAsync<long>("""
			SELECT count(*) FROM pg_proc p
			WHERE p.pronamespace = 'nettiller'::REGNAMESPACE AND p.prosecdef
				AND pg_get_userbyid(p.proowner) = 'goldbull_owner' AND NOT has_function_privilege('public', p.oid, 'EXECUTE')
			"""));
	}

	[Fact]
	public async Task AnApplicationRole_NeedsOnlyUsageAndExecute()
	{
		string role = "app_" + Guid.NewGuid().ToString("N");
		NpgsqlConnection connection = await fixture.DataSource.OpenConnectionAsync(Token);
		await using (connection.ConfigureAwait(true))
		{
			NpgsqlTransaction transaction = await connection.BeginTransactionAsync(Token);
			await using (transaction.ConfigureAwait(true))
			{
				NpgsqlCommand command = new($"""
					CREATE ROLE {role};
					GRANT USAGE ON SCHEMA nettiller TO {role};
					GRANT EXECUTE ON ALL ROUTINES IN SCHEMA nettiller TO {role};
					SET LOCAL ROLE {role};
					SELECT status FROM nettiller.fn_try_acquire_lease('{role}', 1, 1, 1000);
					""", connection, transaction);
				await using (command.ConfigureAwait(true))
				{
					Assert.Equal("granted", await command.ExecuteScalarAsync(Token));
				}

				await transaction.RollbackAsync(Token);
			}
		}
	}

	private static string NewKey() => "DEVICE-" + Guid.NewGuid().ToString("N");

	private async Task<Answer> AcquireAsync(string key, int slots, int capacity, long ttl = LONG_TTL)
	{
		NpgsqlCommand command = fixture.DataSource.CreateCommand(
			"SELECT status, fence_token, slots, retry_after_ms FROM nettiller.fn_try_acquire_lease($1, $2, $3, $4)");
		await using (command.ConfigureAwait(false))
		{
			command.Parameters.Add(new NpgsqlParameter { Value = key });
			command.Parameters.Add(new NpgsqlParameter { Value = slots });
			command.Parameters.Add(new NpgsqlParameter { Value = capacity });
			command.Parameters.Add(new NpgsqlParameter { Value = ttl });

			NpgsqlDataReader reader = await command.ExecuteReaderAsync(Token).ConfigureAwait(false);
			await using (reader.ConfigureAwait(false))
			{
				Assert.True(await reader.ReadAsync(Token).ConfigureAwait(false));

				return new Answer(
					reader.GetString(0),
					await reader.IsDBNullAsync(1, Token).ConfigureAwait(false) ? null : reader.GetInt64(1),
					await reader.IsDBNullAsync(2, Token).ConfigureAwait(false) ? null : reader.GetInt32(2),
					await reader.IsDBNullAsync(3, Token).ConfigureAwait(false) ? null : reader.GetInt64(3));
			}
		}
	}

	private Task<bool> RenewAsync(string key, long fence) => ReadAsync<bool>("SELECT nettiller.fn_renew_lease($1, $2)", key, fence);

	private Task ReleaseAsync(string key, long fence) => ExecuteAsync("CALL nettiller.sp_release_lease($1, $2)", key, fence);

	private Task<long> CountAsync(string key) => ReadAsync<long>("SELECT count(*) FROM nettiller.device_leases WHERE lease_key = $1", key);

	private async Task ExecuteAsync(string sql, params object[] values)
	{
		NpgsqlCommand command = Command(sql, values);
		await using (command.ConfigureAwait(false))
		{
			_ = await command.ExecuteNonQueryAsync(Token).ConfigureAwait(false);
		}
	}

	private async Task<T> ReadAsync<T>(string sql, params object[] values)
	{
		NpgsqlCommand command = Command(sql, values);
		await using (command.ConfigureAwait(false))
		{
			return (T)(await command.ExecuteScalarAsync(Token).ConfigureAwait(false))!;
		}
	}

	private NpgsqlCommand Command(string sql, object[] values)
	{
		NpgsqlCommand command = fixture.DataSource.CreateCommand(sql);
		foreach (object value in values)
		{
			command.Parameters.Add(new NpgsqlParameter { Value = value });
		}

		return command;
	}

	private sealed record Answer(string Status, long? Fence, int? Slots, long? RetryAfter);
}
