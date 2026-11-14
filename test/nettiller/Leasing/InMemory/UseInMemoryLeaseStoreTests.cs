// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Leasing.InMemory;

/// <summary>
/// Tests of <see cref="InMemoryLeaseStoreBuilderExtensions.UseInMemoryLeaseStore"/>: the owner it records in the feature log, which is the name of the assembly of the package; the store it registers, on the clock of the
/// container; the coordinator that keeps its leases in the store; the replacement of any earlier store or coordinator; and a selection from a second builder, which is a problem of the features.
/// </summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class UseInMemoryLeaseStoreTests : IDisposable
{
	private const string PACKAGE = "GoldBull.NetTiller.Leasing.InMemory";

	private const string TWO_BUILDERS_TEXT = "The selection belongs to the whole container, but it was made from two different builders, so the later one replaced the earlier one. Make the selection from one builder only.";

	private const string REPLACED_OF_ANOTHER_OWNER_TEXT = "The selection replaced an earlier selection of the same builder that another package made.";

	private readonly ManualTimeProvider _time = new();

	private readonly List<ServiceProvider> _providers = [];

	private static CancellationToken Ct => TestContext.Current.CancellationToken;

	/// <inheritdoc/>
	public void Dispose()
	{
		foreach (ServiceProvider provider in _providers)
		{
			provider.Dispose();
		}
	}

	private static void Domain(NetTillerOptions options)
	{
		options.Username = "netops";
		options.Password = "p4ssw0rd-of-the-domain";
		options.SessionAcquireTimeout = TimeSpan.Zero;
	}

	private ServiceCollection NewServices()
	{
		ServiceCollection services = new();
		_ = services.AddSingleton<TimeProvider>(_time);
		return services;
	}

	private ServiceProvider Build(IServiceCollection services)
	{
		ServiceProvider provider = services.BuildServiceProvider(new ServiceProviderOptions { ValidateOnBuild = true, ValidateScopes = true });
		_providers.Add(provider);
		return provider;
	}

	private static DeviceLeaseClaim Claim(TimeSpan ttl) => new() { Key = "DIRECT:22", Capacity = 1, Ttl = ttl };

	private static List<FeatureFinding> LeaseFindings(ServiceProvider provider) =>
		[.. provider.GetRequiredService<FeatureCatalog>().Findings.Where(static finding => finding.Seam == FeatureSeams.LEASE_COORDINATOR)];

	#region The owner

	/// <summary>
	/// Verifies that the store is defined in the assembly of the package, whose name is the owner that the verb records.
	/// </summary>
	[Fact]
	public void InMemoryLeaseStore_IsDefinedInTheAssemblyOfThePackage()
	{
		// Act
		string? assembly = typeof(InMemoryLeaseStore).Assembly.GetName().Name;

		// Assert
		Assert.Equal(PACKAGE, assembly);
	}

	/// <summary>
	/// Verifies that the verb records its selection of the lease coordinator seam under the owner of the package, with the name of the store as the key, for the whole container, in place of the in-process default.
	/// </summary>
	[Fact]
	public void UseInMemoryLeaseStore_RecordsTheSelectionUnderTheOwnerOfThePackage()
	{
		// Arrange
		ServiceCollection services = NewServices();
		_ = services.AddNetTillerWithDefaultDrivers(Domain).UseInMemoryLeaseStore();
		using ServiceProvider provider = Build(services);

		// Act
		FeatureRecord record = Assert.Single(provider.GetRequiredService<FeatureCatalog>().Effective, static candidate => candidate.Seam == FeatureSeams.LEASE_COORDINATOR);

		// Assert
		Assert.Equal(new FeatureRecord(FeatureSeams.LEASE_COORDINATOR, "InMemoryLeaseStore", FeatureAction.Replaced, FeatureScope.Container, null, PACKAGE), record);
		Assert.Empty(LeaseFindings(provider));
	}

	#endregion

	#region What it registers

	/// <summary>
	/// Verifies that the verb registers an in-memory store that keeps time on the clock of the container, so the store and the coordinator that renews a lease agree on the time: a grant that nobody renews lapses
	/// when the clock of the container passes its time-to-live.
	/// </summary>
	/// <returns>A task that completes when the test has run.</returns>
	[Fact]
	public async Task UseInMemoryLeaseStore_RegistersAnInMemoryStoreOnTheClockOfTheContainer()
	{
		// Arrange
		ServiceCollection services = NewServices();
		_ = services.AddNetTillerWithDefaultDrivers(Domain).UseInMemoryLeaseStore();
		using ServiceProvider provider = Build(services);
		IDeviceLeaseStore store = provider.GetRequiredService<IDeviceLeaseStore>();

		// Act
		DeviceLeaseAcquisition first = await store.TryAcquireAsync(Claim(TimeSpan.FromSeconds(30)), Ct);
		DeviceLeaseAcquisition whileHeld = await store.TryAcquireAsync(Claim(TimeSpan.FromSeconds(30)), Ct);
		_time.Advance(TimeSpan.FromSeconds(31));
		DeviceLeaseAcquisition afterTheTtl = await store.TryAcquireAsync(Claim(TimeSpan.FromSeconds(30)), Ct);

		// Assert
		_ = Assert.IsType<InMemoryLeaseStore>(store);
		Assert.Equal(DeviceLeaseAcquisitionStatus.Granted, first.Status);
		Assert.Equal(DeviceLeaseAcquisitionStatus.Busy, whileHeld.Status);
		Assert.Equal(DeviceLeaseAcquisitionStatus.Granted, afterTheTtl.Status);
	}

	/// <summary>
	/// Verifies that the coordinator of the container keeps its leases in the store that the container hands out, and in no other: a lease taken through the coordinator on a key makes that store answer busy for the same
	/// key, the heartbeat that renews the lease runs while it is held, and the release of the lease frees the key in the store.
	/// </summary>
	/// <returns>A task that completes when the test has run.</returns>
	[Fact]
	public async Task UseInMemoryLeaseStore_RegistersACoordinatorThatKeepsItsLeasesInTheStore()
	{
		// Arrange
		ServiceCollection services = NewServices();
		_ = services.AddNetTillerWithDefaultDrivers(Domain).UseInMemoryLeaseStore();
		using ServiceProvider provider = Build(services);
		IDeviceLeaseStore store = provider.GetRequiredService<IDeviceLeaseStore>();

		// Act
		DeviceLease lease = await provider.GetRequiredService<IDeviceLeaseCoordinator>().AcquireAsync(new DeviceLeaseRequest { Key = "DIRECT:22", Capacity = 1, WaitTimeout = TimeSpan.Zero }, Ct);
		DeviceLeaseAcquisition whileHeld = await store.TryAcquireAsync(Claim(TimeSpan.FromSeconds(30)), Ct);
		int heartbeats = _time.LiveTimerCount;
		await lease.DisposeAsync();
		DeviceLeaseAcquisition afterTheRelease = await store.TryAcquireAsync(Claim(TimeSpan.FromSeconds(30)), Ct);

		// Assert
		Assert.Equal(DeviceLeaseAcquisitionStatus.Busy, whileHeld.Status);
		Assert.Equal(1, heartbeats);
		Assert.Equal(DeviceLeaseAcquisitionStatus.Granted, afterTheRelease.Status);
	}

	/// <summary>
	/// Verifies that a lease the client holds through the in-memory verb is renewed for as long as the work runs, far past its time-to-live, and not lost.
	/// </summary>
	/// <returns>A task that completes when the test has run.</returns>
	[Fact]
	public async Task UseInMemoryLeaseStore_KeepsALeaseAliveForManyTtls_WhileTheWorkRuns()
	{
		// Arrange
		ServiceCollection services = NewServices();
		_ = services.AddNetTillerWithDefaultDrivers(Domain).UseInMemoryLeaseStore();
		using ServiceProvider provider = Build(services);
		IDeviceLeaseCoordinator coordinator = provider.GetRequiredService<IDeviceLeaseCoordinator>();
		DeviceLease lease = await coordinator.AcquireAsync(new DeviceLeaseRequest { Key = "DIRECT:22", Capacity = 1, Ttl = TimeSpan.FromSeconds(30), WaitTimeout = TimeSpan.Zero }, Ct);

		// Act
		_time.Advance(TimeSpan.FromHours(1));

		// Assert
		Assert.False(lease.LostToken.IsCancellationRequested);
		_ = await Assert.ThrowsAsync<DeviceBusyException>(async () => await coordinator.AcquireAsync(new DeviceLeaseRequest { Key = "direct:22", Capacity = 1, WaitTimeout = TimeSpan.Zero }, Ct));
		await lease.DisposeAsync();
	}

	/// <summary>
	/// Verifies that the verb returns the builder it was given, for chaining.
	/// </summary>
	[Fact]
	public void UseInMemoryLeaseStore_ReturnsTheBuilder()
	{
		// Arrange
		INetTillerBuilder builder = NewServices().AddNetTillerWithDefaultDrivers(Domain);

		// Act
		INetTillerBuilder returned = builder.UseInMemoryLeaseStore();

		// Assert
		Assert.Same(builder, returned);
	}

	/// <summary>
	/// Verifies that the verb refuses a missing builder.
	/// </summary>
	[Fact]
	public void UseInMemoryLeaseStore_WithANullBuilder_Throws()
	{
		// Act
		ArgumentNullException failure = Assert.Throws<ArgumentNullException>(static () => InMemoryLeaseStoreBuilderExtensions.UseInMemoryLeaseStore(null!));

		// Assert
		Assert.Equal("builder", failure.ParamName);
	}

	#endregion

	#region Replacing what was there

	/// <summary>
	/// Verifies that a store selected after a coordinator replaces the coordinator: one coordinator registration is left, and the coordinator the container hands out is not the one that was registered but the one that
	/// keeps its leases in the store, which a lease taken through it and the busy answer of the store for the same key show.
	/// </summary>
	/// <returns>A task that completes when the test has run.</returns>
	[Fact]
	public async Task UseInMemoryLeaseStore_AfterACoordinator_ReplacesIt()
	{
		// Arrange
		HostCoordinator host = new();
		ServiceCollection services = NewServices();

		// Act
		_ = services.AddNetTillerWithDefaultDrivers(Domain).UseLeaseCoordinator(host).UseInMemoryLeaseStore();
		using ServiceProvider provider = Build(services);
		await using DeviceLease lease = await provider.GetRequiredService<IDeviceLeaseCoordinator>().AcquireAsync(new DeviceLeaseRequest { Key = "DIRECT:22", Capacity = 1, WaitTimeout = TimeSpan.Zero }, Ct);
		DeviceLeaseAcquisition storeAnswer = await provider.GetRequiredService<IDeviceLeaseStore>().TryAcquireAsync(Claim(TimeSpan.FromSeconds(30)), Ct);

		// Assert
		_ = Assert.Single(services, static candidate => candidate.ServiceType == typeof(IDeviceLeaseCoordinator));
		Assert.Equal(DeviceLeaseAcquisitionStatus.Busy, storeAnswer.Status);
		Assert.Equal(1, _time.LiveTimerCount);
		Assert.DoesNotContain(LeaseFindings(provider), static finding => finding.Severity == FeatureSeverity.Problem);
	}

	/// <summary>
	/// Verifies that a store of another package, selected earlier from the same builder, is replaced with one registration of each kind left, and that this is information and not a problem, whose text says that another package
	/// made the earlier selection and which names this package as the owner.
	/// </summary>
	[Fact]
	public void UseInMemoryLeaseStore_AfterAStoreOfAnotherPackage_ReplacesItAsInformation()
	{
		// Arrange
		ServiceCollection services = NewServices();

		// Act
		_ = services.AddNetTillerWithDefaultDrivers(Domain).UseLeaseStore<OtherStore>().UseInMemoryLeaseStore();
		using ServiceProvider provider = Build(services);

		// Assert
		_ = Assert.Single(services, static candidate => candidate.ServiceType == typeof(IDeviceLeaseStore));
		_ = Assert.Single(services, static candidate => candidate.ServiceType == typeof(IDeviceLeaseCoordinator));
		_ = Assert.IsType<InMemoryLeaseStore>(provider.GetRequiredService<IDeviceLeaseStore>());
		FeatureFinding finding = Assert.Single(LeaseFindings(provider));
		Assert.Equal(FeatureSeverity.Information, finding.Severity);
		Assert.Equal(REPLACED_OF_ANOTHER_OWNER_TEXT, finding.Text);
		Assert.Equal(PACKAGE, finding.Owner);
	}

	#endregion

	#region Two builders

	/// <summary>
	/// Verifies that the verb selected from the builders of two domains leaves one registration of each kind and is reported as a problem of the features, with the fixed text and this package as the owner, because the store belongs
	/// to the container and was selected from two builders.
	/// </summary>
	[Fact]
	public void UseInMemoryLeaseStore_FromTwoDomains_LeavesOneRegistrationAndReportsAProblemOfTheFeatures()
	{
		// Arrange
		ServiceCollection services = NewServices();
		INetTillerBuilder first = services.AddNetTillerWithDefaultDrivers(Domain);
		INetTillerBuilder second = services.AddNetTiller(Domain, "lab");

		// Act
		_ = first.UseInMemoryLeaseStore();
		_ = second.UseInMemoryLeaseStore();
		using ServiceProvider provider = Build(services);

		// Assert
		_ = Assert.Single(services, static candidate => candidate.ServiceType == typeof(IDeviceLeaseStore));
		_ = Assert.Single(services, static candidate => candidate.ServiceType == typeof(IDeviceLeaseCoordinator));
		FeatureFinding finding = Assert.Single(LeaseFindings(provider));
		Assert.Equal(FeatureSeverity.Problem, finding.Severity);
		Assert.Equal("lab", finding.Domain);
		Assert.Equal(TWO_BUILDERS_TEXT, finding.Text);
		Assert.Equal(PACKAGE, finding.Owner);
		OptionsValidationException failure = Assert.Throws<OptionsValidationException>(() => provider.GetRequiredService<IOptions<NetTillerOptions>>().Value);
		Assert.Contains(TWO_BUILDERS_TEXT, Assert.Single(failure.Failures), StringComparison.Ordinal);
	}

	#endregion

	/// <summary>A lease coordinator that a host registers; it is never asked for a lease.</summary>
	private sealed class HostCoordinator : IDeviceLeaseCoordinator
	{
		public ValueTask<DeviceLease> AcquireAsync(DeviceLeaseRequest request, CancellationToken cancellationToken = default) => throw new NotSupportedException();
	}

	/// <summary>A store of another package, created by the container; it is never asked for a grant.</summary>
	[SuppressMessage("Performance", "CA1812:Avoid uninstantiated internal classes", Justification = "Instantiated by the dependency injection container under test.")]
	private sealed class OtherStore : IDeviceLeaseStore
	{
		public ValueTask<DeviceLeaseAcquisition> TryAcquireAsync(DeviceLeaseClaim claim, CancellationToken cancellationToken = default) => throw new NotSupportedException();

		public ValueTask<bool> RenewAsync(DeviceLeaseGrant grant, CancellationToken cancellationToken = default) => throw new NotSupportedException();

		public ValueTask ReleaseAsync(DeviceLeaseGrant grant, CancellationToken cancellationToken = default) => throw new NotSupportedException();
	}
}
