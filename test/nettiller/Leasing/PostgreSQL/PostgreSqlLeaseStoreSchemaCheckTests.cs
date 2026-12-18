// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Leasing.PostgreSQL;

/// <summary>What the first use of the store does with a database whose <c>nettiller</c> schema is missing, too old or current.</summary>
/// <param name="fixture">The shared container fixture, injected by xUnit via <see cref="NetTillerPostgreSqlCollection"/>.</param>
[Collection(nameof(NetTillerPostgreSqlCollection))]
[Trait("Category", "Docker")]
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
[SuppressMessage("Maintainability", "CA1515:Consider making public types internal", Justification = "xUnit test class; must be public for test discovery.")]
public sealed class PostgreSqlLeaseStoreSchemaCheckTests(NetTillerPostgreSqlContainerFixture fixture)
{
	private static CancellationToken Ct => TestContext.Current.CancellationToken;

	private static DeviceLeaseClaim Claim => new() { Key = "DIRECT:22", Capacity = 2, Ttl = TimeSpan.FromMinutes(1) };

	/// <summary>A database without the schema, with nothing at all or with the core scripts only, fails the first use with the folders of the scripts to run.</summary>
	/// <param name="installed">The schema folder whose scripts ran, or <see langword="null"/> for none.</param>
	[Theory]
	[InlineData(null)]
	[InlineData("core")]
	public async Task TryAcquire_WithoutTheSchema_FailsAndNamesTheScripts(string? installed)
	{
		await using ScratchDatabase database = await ScratchDatabase.CreateAsync(fixture.ConnectionString, Ct);
		if (installed is not null)
		{
			await SchemaScripts.ReapplyAsync(database.DataSource, installed, Ct);
		}

		PostgreSqlLeaseStore store = new(database.DataSource);

		DeviceLeaseStoreException failure = await Assert.ThrowsAsync<DeviceLeaseStoreException>(async () => await store.TryAcquireAsync(Claim, Ct));

		AssertNamesTheScripts(failure);
		_ = Assert.IsType<PostgresException>(failure.InnerException);
	}

	/// <summary>A schema that records no version is too old; the store asks again at its next use, so it works once the scripts ran, without a restart.</summary>
	[Fact]
	public async Task TryAcquire_WithAnOlderSchema_FailsUntilTheScriptsRan()
	{
		await using ScratchDatabase database = await CreateInstalledAsync();
		await SchemaScripts.RunAsync(database.DataSource, "DELETE FROM core.schema_versions WHERE schema_name = 'nettiller'", Ct);
		PostgreSqlLeaseStore store = new(database.DataSource);

		DeviceLeaseStoreException failure = await Assert.ThrowsAsync<DeviceLeaseStoreException>(async () => await store.TryAcquireAsync(Claim, Ct));
		await SchemaScripts.ReapplyAsync(database.DataSource, "nettiller", Ct);
		DeviceLeaseAcquisition answer = await store.TryAcquireAsync(Claim, Ct);

		AssertNamesTheScripts(failure);
		Assert.Null(failure.InnerException);
		Assert.Equal(DeviceLeaseAcquisitionStatus.Granted, answer.Status);
	}

	/// <summary>A role that lacks a right on the schema or on a routine gets a message that names every right the store needs, whether the version check or the call itself meets the refusal.</summary>
	/// <param name="grants">The statements that grant the role what it has, with <c>{0}</c> for its name.</param>
	[Theory]
	[InlineData("")]
	[InlineData("GRANT USAGE ON SCHEMA nettiller TO {0}")]
	[InlineData("GRANT USAGE ON SCHEMA nettiller TO {0}; GRANT EXECUTE ON FUNCTION nettiller.get_version() TO {0}")]
	public async Task TryAcquire_WithoutARight_FailsAndNamesTheRights(string grants)
	{
		await using ScratchDatabase database = await CreateInstalledAsync();
		string role = "app_" + Guid.NewGuid().ToString("N");
		string password = Guid.NewGuid().ToString("N");
		string setup = $"CREATE ROLE {role} LOGIN PASSWORD '{password}'; " + string.Format(CultureInfo.InvariantCulture, grants, role);
		await SchemaScripts.RunAsync(database.DataSource, setup, Ct);
		try
		{
			NpgsqlConnectionStringBuilder builder = new(fixture.ConnectionString)
			{
				Database = new NpgsqlConnectionStringBuilder(database.DataSource.ConnectionString).Database,
				Username = role,
				Password = password,
				Pooling = false,
			};
			await using NpgsqlDataSource restricted = NpgsqlDataSource.Create(builder.ConnectionString);
			PostgreSqlLeaseStore store = new(restricted);

			DeviceLeaseStoreException failure = await Assert.ThrowsAsync<DeviceLeaseStoreException>(async () => await store.TryAcquireAsync(Claim, Ct));

			Assert.Equal(PostgresErrorCodes.InsufficientPrivilege, Assert.IsType<PostgresException>(failure.InnerException).SqlState);
			Assert.All(
				["USAGE", "EXECUTE", "nettiller.get_version", "nettiller.fn_try_acquire_lease", "nettiller.fn_renew_lease", "nettiller.sp_release_lease", "docs/guide/database-setup.md"],
				part => Assert.Contains(part, failure.Message, StringComparison.Ordinal));
		}
		finally
		{
			// A role belongs to the server, not to the scratch database, and it cannot be dropped while it holds a grant.
			await SchemaScripts.RunAsync(database.DataSource, $"DROP OWNED BY {role}; DROP ROLE {role}", CancellationToken.None);
		}
	}

	/// <summary>Once the schema was found good enough, no later call asks for its version again, whether the check ran by itself or at the start of the host.</summary>
	/// <param name="checkedAtStart">Whether the host called <see cref="PostgreSqlLeaseStore.EnsureSchemaAsync"/> first.</param>
	[Theory]
	[InlineData(false)]
	[InlineData(true)]
	public async Task EveryCall_AfterTheFirst_DoesNotCheckTheSchemaAgain(bool checkedAtStart)
	{
		await using ScratchDatabase database = await CreateInstalledAsync();

		// The version function of this database counts how often it is asked.
		await SchemaScripts.RunAsync(
			database.DataSource,
			"CREATE SEQUENCE nettiller.version_questions; CREATE OR REPLACE FUNCTION nettiller.get_version() RETURNS integer LANGUAGE sql AS $$ SELECT nextval('nettiller.version_questions')::integer $$;",
			Ct);
		PostgreSqlLeaseStore store = new(database.DataSource);
		if (checkedAtStart)
		{
			await store.EnsureSchemaAsync(Ct);
			await store.EnsureSchemaAsync(Ct);
		}

		DeviceLeaseAcquisition first = await store.TryAcquireAsync(Claim, Ct);
		_ = await store.RenewAsync(first.Grant!, Ct);
		await store.ReleaseAsync(first.Grant!, Ct);
		_ = await store.TryAcquireAsync(Claim, Ct);
		await store.EnsureSchemaAsync(Ct);

		NpgsqlCommand count = database.DataSource.CreateCommand("SELECT last_value FROM nettiller.version_questions");
		await using (count.ConfigureAwait(true))
		{
			Assert.Equal(1L, await count.ExecuteScalarAsync(Ct));
		}
	}

	/// <summary>The coordinator of the container keeps its leases in the database: a lease it holds takes a slot that a store over the same database sees.</summary>
	[Fact]
	public async Task UsePostgreSqlLeaseStore_KeepsTheLeasesOfTheCoordinatorInTheDatabase()
	{
		ServiceCollection services = new();
		_ = services.AddSingleton(fixture.DataSource);
		_ = services.AddNetTiller().UsePostgreSqlLeaseStore();
		await using ServiceProvider provider = services.BuildServiceProvider();
		PostgreSqlLeaseStore other = new(fixture.DataSource);
		string key = "VERB-" + Guid.NewGuid().ToString("N").ToUpperInvariant() + ":22";
		DeviceLeaseClaim claim = new() { Key = key, Capacity = 1, Ttl = TimeSpan.FromMinutes(1) };

		DeviceLease lease = await provider.GetRequiredService<IDeviceLeaseCoordinator>().AcquireAsync(new DeviceLeaseRequest { Key = key, Capacity = 1, WaitTimeout = TimeSpan.Zero }, Ct);
		DeviceLeaseAcquisition whileHeld = await other.TryAcquireAsync(claim, Ct);
		await lease.DisposeAsync();
		DeviceLeaseAcquisition afterTheRelease = await other.TryAcquireAsync(claim, Ct);

		Assert.Equal(DeviceLeaseAcquisitionStatus.Busy, whileHeld.Status);
		Assert.Equal(DeviceLeaseAcquisitionStatus.Granted, afterTheRelease.Status);
		await other.ReleaseAsync(afterTheRelease.Grant!, Ct);
	}

	private static void AssertNamesTheScripts(DeviceLeaseStoreException failure) =>
		Assert.Equal(
			"The 'nettiller' schema of the PostgreSQL database is at version 0; the lease store requires version 1. Run the scripts of database/postgresql/core and then of database/postgresql/nettiller "
				+ "that are numbered above the version each schema reports (every script where it reports none), in number order, as docs/guide/database-setup.md says.",
			failure.Message);

	private async Task<ScratchDatabase> CreateInstalledAsync()
	{
		ScratchDatabase database = await ScratchDatabase.CreateAsync(fixture.ConnectionString, Ct);
		await SchemaScripts.ReapplyAsync(database.DataSource, "core", Ct);
		await SchemaScripts.ReapplyAsync(database.DataSource, "nettiller", Ct);

		return database;
	}
}
