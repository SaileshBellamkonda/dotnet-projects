// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Leasing.PostgreSQL;

/// <summary>What <see cref="PostgreSqlLeaseStore"/> asks of a real database that the shared contract does not say.</summary>
/// <param name="fixture">The shared container fixture, injected by xUnit via <see cref="NetTillerPostgreSqlCollection"/>.</param>
[Collection(nameof(NetTillerPostgreSqlCollection))]
[Trait("Category", "Docker")]
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
[SuppressMessage("Maintainability", "CA1515:Consider making public types internal", Justification = "xUnit test class; must be public for test discovery.")]
public sealed class PostgreSqlLeaseStoreDatabaseTests(NetTillerPostgreSqlContainerFixture fixture)
{
	private static CancellationToken Ct => TestContext.Current.CancellationToken;

	private static DeviceLeaseClaim Claim(string key, TimeSpan ttl, int capacity = 1) => new() { Key = key, Capacity = capacity, Ttl = ttl };

	private static string NewKey() => "STORE-" + Guid.NewGuid().ToString("N").ToUpperInvariant() + ":22";

	/// <summary>A database or a role may make a stricter level the default; the store asks for the level its routines need.</summary>
	/// <param name="isolation">The default isolation of every session of the data source.</param>
	[Theory]
	[InlineData("repeatable read")]
	[InlineData("serializable")]
	public async Task EveryCall_WhereTheDefaultIsolationIsStricter_Works(string isolation)
	{
		ArgumentNullException.ThrowIfNull(isolation);
		NpgsqlConnectionStringBuilder settings = new(fixture.ConnectionString)
		{
			Options = "-c default_transaction_isolation=" + isolation.Replace(" ", "\\ ", StringComparison.Ordinal),
		};
		await using NpgsqlDataSource dataSource = NpgsqlDataSource.Create(settings.ConnectionString);
		Assert.Equal(isolation, await ScalarAsync(dataSource, "SELECT current_setting('transaction_isolation')"));
		PostgreSqlLeaseStore store = new(dataSource);
		string key = NewKey();

		// Concurrent claims of one key are where a snapshot taken too early would grant more than the capacity, or fail to serialize.
		DeviceLeaseAcquisition[] answers = await Task.WhenAll(Enumerable.Range(0, 12).Select(_ => store.TryAcquireAsync(Claim(key, TimeSpan.FromMinutes(1), capacity: 3), Ct).AsTask()));
		DeviceLeaseGrant[] grants = [.. answers.Where(static answer => answer.Status == DeviceLeaseAcquisitionStatus.Granted).Select(static answer => answer.Grant!)];
		bool[] renewed = await Task.WhenAll(grants.Select(grant => store.RenewAsync(grant, Ct).AsTask()));
		await Task.WhenAll(grants.Select(grant => store.ReleaseAsync(grant, Ct).AsTask()));
		DeviceLeaseAcquisition again = await store.TryAcquireAsync(Claim(key, TimeSpan.FromMinutes(1)), Ct);

		Assert.Equal(3, grants.Length);
		Assert.All(renewed, Assert.True);
		Assert.Equal(DeviceLeaseAcquisitionStatus.Granted, again.Status);
	}

	/// <summary>The database keeps whole milliseconds: a time-to-live is rounded up, so it is never cut short and never zero.</summary>
	/// <param name="ticks">The time-to-live of the claim in ticks.</param>
	/// <param name="milliseconds">The term the database holds.</param>
	[Theory]
	[InlineData(1L, 1L)]
	[InlineData(TimeSpan.TicksPerMillisecond, 1L)]
	[InlineData(TimeSpan.TicksPerMillisecond + 1, 2L)]
	[InlineData(90 * TimeSpan.TicksPerSecond, 90_000L)]
	public async Task TryAcquire_KeepsTheTtlInWholeMillisecondsRoundedUp(long ticks, long milliseconds)
	{
		PostgreSqlLeaseStore store = new(fixture.DataSource);
		string key = NewKey();

		DeviceLeaseAcquisition answer = await store.TryAcquireAsync(Claim(key, TimeSpan.FromTicks(ticks)), Ct);

		Assert.Equal(DeviceLeaseAcquisitionStatus.Granted, answer.Status);
		object? held = await ScalarAsync(fixture.DataSource, $"SELECT (EXTRACT(EPOCH FROM ttl) * 1000)::BIGINT FROM nettiller.device_leases WHERE fence_token = {answer.Grant!.FenceToken}");
		Assert.Equal(milliseconds, held);
	}

	/// <summary>A time-to-live longer than the database can hold lasts as long as the database can hold, and the wait it reports still fits a <see cref="TimeSpan"/>.</summary>
	[Fact]
	public async Task TryAcquire_WithTheLongestTtl_IsHeldAndRenewed()
	{
		PostgreSqlLeaseStore store = new(fixture.DataSource);
		string key = NewKey();

		DeviceLeaseAcquisition first = await store.TryAcquireAsync(Claim(key, TimeSpan.MaxValue), Ct);
		bool renewed = await store.RenewAsync(first.Grant!, Ct);
		DeviceLeaseAcquisition second = await store.TryAcquireAsync(Claim(key, TimeSpan.MaxValue), Ct);

		Assert.True(renewed);
		Assert.Equal(TimeSpan.MaxValue, first.Grant!.Ttl);
		Assert.Equal(DeviceLeaseAcquisitionStatus.Busy, second.Status);
		Assert.InRange(second.RetryAfter!.Value, TimeSpan.FromDays(365_000), TimeSpan.MaxValue);
	}

	/// <summary>
	/// A connection that breaks at the commit of a claim leaves no slot held: the store gives the grant back on a new connection, whether or not the database had made the commit.
	/// </summary>
	/// <param name="commitReachesTheServer">Whether the database is given the commit and only its answer is lost.</param>
	[Theory]
	[InlineData(true)]
	[InlineData(false)]
	public async Task TryAcquire_WhenTheConnectionBreaksAtTheCommit_LeavesNoSlotHeld(bool commitReachesTheServer)
	{
		await using CommitCuttingProxy proxy = new(fixture.ConnectionString, commitReachesTheServer);
		await using NpgsqlDataSource broken = NpgsqlDataSource.Create(proxy.ConnectionString);
		PostgreSqlLeaseStore store = new(broken);
		string key = NewKey();

		_ = await Assert.ThrowsAsync<DeviceLeaseStoreException>(async () => await store.TryAcquireAsync(Claim(key, TimeSpan.FromMinutes(10)), Ct));
		DeviceLeaseAcquisition next = await new PostgreSqlLeaseStore(fixture.DataSource).TryAcquireAsync(Claim(key, TimeSpan.FromMinutes(1)), Ct);

		Assert.Equal(1, proxy.Cuts);
		Assert.Equal(DeviceLeaseAcquisitionStatus.Granted, next.Status);
	}

	[SuppressMessage("Security", "CA2100:Review SQL queries for security vulnerabilities", Justification = "The statements are fixed text of this test and a number the database returned.")]
	private static async Task<object?> ScalarAsync(NpgsqlDataSource dataSource, string statement)
	{
		NpgsqlCommand command = dataSource.CreateCommand(statement);
		await using (command.ConfigureAwait(false))
		{
			return await command.ExecuteScalarAsync(Ct).ConfigureAwait(false);
		}
	}
}
