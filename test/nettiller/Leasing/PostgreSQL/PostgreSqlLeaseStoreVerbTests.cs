// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using GoldBull.NetTiller.TestKit.Contracts;

namespace GoldBull.NetTiller.Leasing.PostgreSQL;

/// <summary>
/// What <c>UsePostgreSqlLeaseStore</c> puts in the container: the store over the data source of the host, the coordinator over the store, and the record of the selection. No test connects to a database.
/// </summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
[SuppressMessage("Maintainability", "CA1515:Consider making public types internal", Justification = "xUnit test class; must be public for test discovery.")]
public sealed class PostgreSqlLeaseStoreVerbTests
{
	private const string PACKAGE = "GoldBull.NetTiller.Leasing.PostgreSQL";

	private const string USE_REPLACES = "Use_OnAnExclusiveSeam_ReplacesWhatThePreviousSelectionOwned";

	private static CancellationToken Ct => TestContext.Current.CancellationToken;

	// A data source opens nothing until it is used.
	private static NpgsqlDataSource UnusedDataSource() => NpgsqlDataSource.Create("Host=127.0.0.1;Port=1;Username=lease;Database=lease");

	private static ServiceCollection NewServices()
	{
		ServiceCollection services = new();
		_ = services.AddSingleton(static _ => UnusedDataSource());
		return services;
	}

	private static ServiceProvider Build(IServiceCollection services) => services.BuildServiceProvider(new ServiceProviderOptions { ValidateOnBuild = true, ValidateScopes = true });

	/// <summary>
	/// Verifies that the feature log records the selection under the assembly of the package and not under the core.
	/// </summary>
	[Fact]
	public void UsePostgreSqlLeaseStore_IsRecordedUnderTheOwnerOfThePackage()
	{
		ServiceCollection services = NewServices();
		_ = services.AddNetTiller().UsePostgreSqlLeaseStore();
		using ServiceProvider provider = Build(services);

		FeatureRecord record = Assert.Single(provider.GetRequiredService<FeatureCatalog>().Effective, static candidate => candidate.Seam == FeatureSeams.LEASE_COORDINATOR);

		Assert.Equal(PACKAGE, typeof(PostgreSqlLeaseStore).Assembly.GetName().Name);
		Assert.Equal(new FeatureRecord(FeatureSeams.LEASE_COORDINATOR, "PostgreSqlLeaseStore", FeatureAction.Replaced, FeatureScope.Container, null, PACKAGE), record);
	}

	/// <summary>
	/// Verifies that the verb leaves one store, its own, and one coordinator over it, and returns the builder.
	/// </summary>
	[Fact]
	public void UsePostgreSqlLeaseStore_ReplacesTheStoreAndTheCoordinatorThatWereThere()
	{
		ServiceCollection services = NewServices();
		HostStore host = new();

		INetTillerBuilder builder = services.AddNetTiller().UseLeaseStore(host);
		INetTillerBuilder returned = builder.UsePostgreSqlLeaseStore();
		using ServiceProvider provider = Build(services);

		Assert.Same(builder, returned);
		_ = Assert.Single(services, static candidate => candidate.ServiceType == typeof(IDeviceLeaseStore));
		_ = Assert.Single(services, static candidate => candidate.ServiceType == typeof(IDeviceLeaseCoordinator));
		_ = Assert.IsType<PostgreSqlLeaseStore>(provider.GetRequiredService<IDeviceLeaseStore>());
		_ = provider.GetRequiredService<IDeviceLeaseCoordinator>();
	}

	/// <summary>
	/// Verifies that a service key makes the store take the data source registered with that key and no other.
	/// </summary>
	[Fact]
	public void UsePostgreSqlLeaseStore_WithAKey_ReadsTheDataSourceOfThatKey()
	{
		ServiceCollection keyedOnly = new();
		_ = keyedOnly.AddKeyedSingleton("leases", static (_, _) => UnusedDataSource());
		_ = keyedOnly.AddNetTiller().UsePostgreSqlLeaseStore("leases");
		ServiceCollection unkeyedOnly = NewServices();
		_ = unkeyedOnly.AddNetTiller().UsePostgreSqlLeaseStore("leases");
		using ServiceProvider keyed = keyedOnly.BuildServiceProvider();
		using ServiceProvider unkeyed = unkeyedOnly.BuildServiceProvider();

		_ = Assert.IsType<PostgreSqlLeaseStore>(keyed.GetRequiredService<IDeviceLeaseStore>());
		_ = Assert.Throws<InvalidOperationException>(unkeyed.GetRequiredService<IDeviceLeaseStore>);
	}

	/// <summary>
	/// Verifies that a key of white space means the data source registered without a key.
	/// </summary>
	[Fact]
	public void UsePostgreSqlLeaseStore_WithABlankKey_ReadsTheDefaultDataSource()
	{
		ServiceCollection services = NewServices();
		_ = services.AddNetTiller().UsePostgreSqlLeaseStore("  ");
		using ServiceProvider provider = Build(services);

		_ = Assert.IsType<PostgreSqlLeaseStore>(provider.GetRequiredService<IDeviceLeaseStore>());
	}

	/// <summary>
	/// Verifies that the verb refuses a missing builder.
	/// </summary>
	[Fact]
	public void UsePostgreSqlLeaseStore_WithANullBuilder_Throws()
	{
		ArgumentNullException failure = Assert.Throws<ArgumentNullException>(static () => PostgreSqlLeaseStoreBuilderExtensions.UsePostgreSqlLeaseStore(null!));

		Assert.Equal("builder", failure.ParamName);
	}

	/// <summary>
	/// Verifies that the verb of the package replaces a store of the host, and the reverse, with the registrations each owned.
	/// </summary>
	/// <returns>A task that completes when the scenario has passed.</returns>
	[Fact]
	public Task Use_OfThePostgreSqlStoreAndAnInstance_EachReplacesWhatThePreviousSelectionOwned() =>
		FeatureVerbContractScenarios.Find(USE_REPLACES).RunAsync(new StoreHarness(), Ct);

	private sealed class StoreHarness : IFeatureVerbContractHarness
	{
		public IReadOnlyList<FeatureVerbSet> VerbSets { get; } =
		[
			new()
			{
				Seam = FeatureSeams.LEASE_COORDINATOR,
				Scope = FeatureScope.Container,
				Keys = [nameof(PostgreSqlLeaseStore), nameof(HostStore)],
				Use = static (builder, key) => _ = key switch
				{
					nameof(PostgreSqlLeaseStore) => builder.UsePostgreSqlLeaseStore(),
					nameof(HostStore) => builder.UseLeaseStore(new HostStore()),
					_ => throw new ArgumentOutOfRangeException(nameof(key), key, "Unknown store."),
				},

				// The verb of this package registers a factory, which has no implementation type; the other registers an instance.
				Owns = static (services, key, _) => services.Any(descriptor => descriptor.ServiceType == typeof(IDeviceLeaseStore)
					&& !descriptor.IsKeyedService
					&& (key == nameof(PostgreSqlLeaseStore) ? descriptor.ImplementationFactory is not null : descriptor.ImplementationInstance is HostStore)),
			},
		];

		public INetTillerBuilder CreateBuilder(IServiceCollection services, string? domain) => services.AddNetTiller(serviceKey: domain);

		public FeatureCatalog ReadCatalog(IServiceCollection services)
		{
			using ServiceProvider provider = services.BuildServiceProvider();
			return provider.GetRequiredService<FeatureCatalog>();
		}
	}

	private sealed class HostStore : IDeviceLeaseStore
	{
		public ValueTask<DeviceLeaseAcquisition> TryAcquireAsync(DeviceLeaseClaim claim, CancellationToken cancellationToken = default) => throw new NotSupportedException();

		public ValueTask<bool> RenewAsync(DeviceLeaseGrant grant, CancellationToken cancellationToken = default) => throw new NotSupportedException();

		public ValueTask ReleaseAsync(DeviceLeaseGrant grant, CancellationToken cancellationToken = default) => throw new NotSupportedException();
	}
}
