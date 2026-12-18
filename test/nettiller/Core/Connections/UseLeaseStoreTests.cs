// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Core.Connections;

/// <summary>
/// Tests of <see cref="LeaseStoreBuilderExtensions.UseLeaseStore{T}(INetTillerBuilder)"/> and its instance and factory overloads: the store replaces the lease coordinator by a coordinator that
/// keeps its leases in the store and the reverse, the client takes its leases through it, it is shared by every credential domain, the container disposes what it created and no more, and a selection from a second builder is a
/// problem of the features.
/// </summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class UseLeaseStoreTests : IDisposable
{
	private const string OWNER = "GoldBull.NetTiller.Core.Tests";

	private const string TWO_BUILDERS_TEXT = "The selection belongs to the whole container, but it was made from two different builders, so the later one replaced the earlier one. Make the selection from one builder only.";

	private static readonly DeviceTarget _target = new("device.example.com");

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
		options.DeviceType = "linux";
		options.Username = "netops";
		options.Password = TestSessions.PASSWORD;
		options.SessionAcquireTimeout = TimeSpan.Zero;
	}

	private ScriptedTransportFactory Scripted() => new("ssh", _time)
	{
		ConfigureLinux = static shell => shell.Outputs["uname -r"] = ["6.8.0-generic"],
	};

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

	private static List<FeatureFinding> LeaseFindings(ServiceProvider provider) =>
		[.. provider.GetRequiredService<FeatureCatalog>().Findings.Where(static finding => finding.Seam == FeatureSeams.LEASE_COORDINATOR)];

	#region The store replaces the coordinator

	/// <summary>
	/// Verifies that the generic overload registers the type as the only store and a coordinator that keeps its leases in it as the only coordinator, and that the client takes its lease from the store.
	/// </summary>
	/// <returns>A task that completes when the test has run.</returns>
	[Fact]
	public async Task UseLeaseStore_OfAType_RegistersTheStoreAndAStoreBackedCoordinator_AndTheClientUsesThem()
	{
		// Arrange
		ServiceCollection services = NewServices();
		_ = services.AddNetTillerWithDefaultDrivers(Domain).UseCustomProtocol(OWNER, TransportDescriptor.ForSshLike(), Scripted()).UseLeaseStore<CountingStore>();
		using ServiceProvider provider = Build(services);

		// Act
		_ = await provider.GetRequiredService<INetTillerClient>().SendCommandAsync(_target, "uname -r", cancellationToken: Ct);

		// Assert
		ServiceDescriptor store = Assert.Single(services, static candidate => candidate.ServiceType == typeof(IDeviceLeaseStore));
		Assert.Equal(typeof(CountingStore), store.ImplementationType);
		Assert.Equal(ServiceLifetime.Singleton, store.Lifetime);
		ServiceDescriptor coordinator = Assert.Single(services, static candidate => candidate.ServiceType == typeof(IDeviceLeaseCoordinator));
		Assert.NotNull(coordinator.ImplementationFactory);
		Assert.Equal(ServiceLifetime.Singleton, coordinator.Lifetime);
		_ = Assert.IsType<StoreBackedDeviceLeaseCoordinator>(provider.GetRequiredService<IDeviceLeaseCoordinator>());
		CountingStore created = Assert.IsType<CountingStore>(provider.GetRequiredService<IDeviceLeaseStore>());
		Assert.Equal(1, created.Acquisitions);
		Assert.Equal(1, created.Releases);
	}

	/// <summary>
	/// Verifies that the instance overload hands the container that instance, which the container does not dispose, and that the client takes its lease from it.
	/// </summary>
	/// <returns>A task that completes when the test has run.</returns>
	[Fact]
	public async Task UseLeaseStore_OfAnInstance_UsesThatInstance_AndTheContainerDoesNotDisposeIt()
	{
		// Arrange
		using DisposableStore store = new();
		ServiceCollection services = NewServices();
		_ = services.AddNetTillerWithDefaultDrivers(Domain).UseCustomProtocol(OWNER, TransportDescriptor.ForSshLike(), Scripted()).UseLeaseStore(store);
		ServiceProvider provider = Build(services);

		// Act
		_ = await provider.GetRequiredService<INetTillerClient>().SendCommandAsync(_target, "uname -r", cancellationToken: Ct);
		await provider.DisposeAsync();

		// Assert
		ServiceDescriptor descriptor = Assert.Single(services, static candidate => candidate.ServiceType == typeof(IDeviceLeaseStore));
		Assert.Same(store, descriptor.ImplementationInstance);
		Assert.False(store.Disposed);
	}

	/// <summary>
	/// Verifies that a coordinator selected after a store replaces the store: no store registration is left, and the container hands out that coordinator.
	/// </summary>
	[Fact]
	public void UseLeaseCoordinator_AfterAStore_ReplacesTheStoreAndItsCoordinator()
	{
		// Arrange
		RecordingLeaseCoordinator host = new(new InProcessDeviceLeaseCoordinator());
		ServiceCollection services = NewServices();

		// Act
		_ = services.AddNetTillerWithDefaultDrivers(Domain).UseLeaseStore<CountingStore>().UseLeaseCoordinator(host);
		using ServiceProvider provider = Build(services);

		// Assert
		Assert.DoesNotContain(services, static candidate => candidate.ServiceType == typeof(IDeviceLeaseStore));
		ServiceDescriptor descriptor = Assert.Single(services, static candidate => candidate.ServiceType == typeof(IDeviceLeaseCoordinator));
		Assert.Same(host, descriptor.ImplementationInstance);
		Assert.Same(host, provider.GetRequiredService<IDeviceLeaseCoordinator>());
		Assert.DoesNotContain(LeaseFindings(provider), static finding => finding.Severity == FeatureSeverity.Problem);
	}

	/// <summary>
	/// Verifies that a store selected after a coordinator replaces the coordinator: the container hands out a coordinator that keeps its leases in the store, in place of the coordinator that was registered.
	/// </summary>
	[Fact]
	public void UseLeaseStore_AfterACoordinator_ReplacesIt()
	{
		// Arrange
		RecordingLeaseCoordinator host = new(new InProcessDeviceLeaseCoordinator());
		ServiceCollection services = NewServices();

		// Act
		_ = services.AddNetTillerWithDefaultDrivers(Domain).UseLeaseCoordinator(host).UseLeaseStore<CountingStore>();
		using ServiceProvider provider = Build(services);

		// Assert
		_ = Assert.Single(services, static candidate => candidate.ServiceType == typeof(IDeviceLeaseCoordinator));
		_ = Assert.IsType<StoreBackedDeviceLeaseCoordinator>(provider.GetRequiredService<IDeviceLeaseCoordinator>());
		Assert.DoesNotContain(LeaseFindings(provider), static finding => finding.Severity == FeatureSeverity.Problem);
	}

	/// <summary>
	/// Verifies that a coordinator the host registered in the service collection before <c>AddNetTiller</c> is replaced by a store selected after it.
	/// </summary>
	[Fact]
	public void UseLeaseStore_AfterAHostRegisteredCoordinator_ReplacesIt()
	{
		// Arrange
		ServiceCollection services = NewServices();
		_ = services.AddSingleton<IDeviceLeaseCoordinator>(new InProcessDeviceLeaseCoordinator());

		// Act
		_ = services.AddNetTillerWithDefaultDrivers(Domain).UseLeaseStore<CountingStore>();
		using ServiceProvider provider = Build(services);

		// Assert
		_ = Assert.Single(services, static candidate => candidate.ServiceType == typeof(IDeviceLeaseCoordinator));
		_ = Assert.IsType<StoreBackedDeviceLeaseCoordinator>(provider.GetRequiredService<IDeviceLeaseCoordinator>());
	}

	/// <summary>
	/// Verifies that a second store selected from the same builder replaces the first with one registration of each kind left, and that this is information and not a problem.
	/// </summary>
	[Fact]
	public void UseLeaseStore_CalledTwiceOnOneBuilder_KeepsTheLastStore_AsInformation()
	{
		// Arrange
		ServiceCollection services = NewServices();

		// Act
		_ = services.AddNetTillerWithDefaultDrivers(Domain).UseLeaseStore<CountingStore>().UseLeaseStore<SimpleLeaseStore>();
		using ServiceProvider provider = Build(services);

		// Assert
		_ = Assert.Single(services, static candidate => candidate.ServiceType == typeof(IDeviceLeaseStore));
		_ = Assert.Single(services, static candidate => candidate.ServiceType == typeof(IDeviceLeaseCoordinator));
		_ = Assert.IsType<SimpleLeaseStore>(provider.GetRequiredService<IDeviceLeaseStore>());
		FeatureFinding finding = Assert.Single(LeaseFindings(provider));
		Assert.Equal(FeatureSeverity.Information, finding.Severity);
	}

	/// <summary>
	/// Verifies that the verbs return the builder they were given, for chaining.
	/// </summary>
	[Fact]
	public void UseLeaseStore_ReturnsTheBuilder()
	{
		// Arrange
		INetTillerBuilder builder = NewServices().AddNetTillerWithDefaultDrivers(Domain);

		// Act
		INetTillerBuilder ofType = builder.UseLeaseStore<CountingStore>();
		INetTillerBuilder ofInstance = builder.UseLeaseStore(new CountingStore());

		// Assert
		Assert.Same(builder, ofType);
		Assert.Same(builder, ofInstance);
	}

	#endregion

	#region Shared by every domain, and the container

	/// <summary>
	/// Verifies that a keyed builder registers the store and its coordinator for the whole container, not for its key, so the default domain and the keyed domain take their leases from the same store.
	/// </summary>
	/// <returns>A task that completes when the test has run.</returns>
	[Fact]
	public async Task UseLeaseStore_OnAKeyedBuilder_IsSharedByEveryDomain()
	{
		// Arrange
		CountingStore store = new();
		ScriptedTransportFactory ssh = Scripted();
		ServiceCollection services = NewServices();
		_ = services.AddNetTillerWithDefaultDrivers(Domain).UseCustomProtocol(OWNER, TransportDescriptor.ForSshLike(), ssh);
		_ = services.AddNetTiller(Domain, "lab").UseCustomProtocol(OWNER, TransportDescriptor.ForSshLike(), ssh).UseLeaseStore(store);
		using ServiceProvider provider = Build(services);

		// Act
		_ = await provider.GetRequiredService<INetTillerClient>().SendCommandAsync(_target, "uname -r", cancellationToken: Ct);
		_ = await provider.GetRequiredKeyedService<INetTillerClient>("lab").SendCommandAsync(_target, "uname -r", cancellationToken: Ct);

		// Assert
		Assert.DoesNotContain(services, static candidate => candidate.IsKeyedService && (candidate.ServiceType == typeof(IDeviceLeaseStore) || candidate.ServiceType == typeof(IDeviceLeaseCoordinator)));
		Assert.Equal(2, store.Acquisitions);
	}

	/// <summary>
	/// Verifies that a second call of <c>AddNetTiller</c>, for another credential domain, keeps the coordinator that the store verb registered.
	/// </summary>
	[Fact]
	public void AddNetTiller_CalledAgain_KeepsTheStoreBackedCoordinator()
	{
		// Arrange
		ServiceCollection services = NewServices();
		_ = services.AddNetTiller(Domain).UseLeaseStore<CountingStore>();

		// Act
		_ = services.AddNetTiller(Domain, "lab");
		using ServiceProvider provider = Build(services);

		// Assert
		_ = Assert.Single(services, static candidate => candidate.ServiceType == typeof(IDeviceLeaseCoordinator));
		_ = Assert.IsType<StoreBackedDeviceLeaseCoordinator>(provider.GetRequiredService<IDeviceLeaseCoordinator>());
	}

	/// <summary>
	/// Verifies that the container disposes the coordinator it created, which stops the heartbeat of a lease that is still held, and the store it created, but not a store that the host passed in.
	/// </summary>
	/// <returns>A task that completes when the test has run.</returns>
	[Fact]
	public async Task Container_WhenDisposed_StopsTheHeartbeatOfALeaseThatIsStillHeld()
	{
		// Arrange
		ServiceCollection services = NewServices();
		_ = services.AddNetTillerWithDefaultDrivers(Domain).UseLeaseStore<SimpleLeaseStore>();
		ServiceProvider provider = Build(services);
		DeviceLease lease = await provider.GetRequiredService<IDeviceLeaseCoordinator>().AcquireAsync(new DeviceLeaseRequest { Key = "DIRECT:22", Capacity = 1, WaitTimeout = TimeSpan.Zero }, Ct);
		Assert.Equal(1, _time.LiveTimerCount);

		// Act
		await provider.DisposeAsync();

		// Assert
		Assert.Equal(0, _time.LiveTimerCount);
		await lease.DisposeAsync();
	}

	#endregion

	#region Two builders

	/// <summary>
	/// Verifies that the same store selected from the builders of two domains leaves one registration of each kind and is reported as a problem of the features, with the fixed text, because the store belongs to the
	/// container and was selected from two builders.
	/// </summary>
	/// <param name="how">How the store is selected: the instance or the type.</param>
	[Theory]
	[InlineData("instance")]
	[InlineData("type")]
	public void UseLeaseStore_FromTwoDomains_LeavesOneRegistrationAndReportsAProblemOfTheFeatures(string how)
	{
		// Arrange
		CountingStore store = new();
		ServiceCollection services = NewServices();
		INetTillerBuilder first = services.AddNetTillerWithDefaultDrivers(Domain);
		INetTillerBuilder second = services.AddNetTiller(Domain, "lab");

		// Act
		Select(first, how, store);
		Select(second, how, store);
		using ServiceProvider provider = Build(services);

		// Assert
		_ = Assert.Single(services, static candidate => candidate.ServiceType == typeof(IDeviceLeaseStore));
		_ = Assert.Single(services, static candidate => candidate.ServiceType == typeof(IDeviceLeaseCoordinator));
		FeatureFinding finding = Assert.Single(LeaseFindings(provider));
		Assert.Equal(FeatureSeverity.Problem, finding.Severity);
		Assert.Equal("lab", finding.Domain);
		Assert.Equal(TWO_BUILDERS_TEXT, finding.Text);
		Assert.Equal(FeatureOwners.CORE, finding.Owner);
		OptionsValidationException failure = Assert.Throws<OptionsValidationException>(() => provider.GetRequiredService<IOptions<NetTillerOptions>>().Value);
		Assert.Contains(TWO_BUILDERS_TEXT, Assert.Single(failure.Failures), StringComparison.Ordinal);
	}

	/// <summary>
	/// Verifies that a store and a coordinator selected from two different builders are a problem too, in either order, because they are one choice of the container.
	/// </summary>
	/// <param name="storeFirst"><see langword="true"/> to select the store from the default builder and the coordinator from the keyed one; <see langword="false"/> for the reverse.</param>
	[Theory]
	[InlineData(true)]
	[InlineData(false)]
	public void UseLeaseStore_AndUseLeaseCoordinator_FromTwoDomains_ReportAProblemOfTheFeatures(bool storeFirst)
	{
		// Arrange
		RecordingLeaseCoordinator host = new(new InProcessDeviceLeaseCoordinator());
		ServiceCollection services = NewServices();
		INetTillerBuilder first = services.AddNetTillerWithDefaultDrivers(Domain);
		INetTillerBuilder second = services.AddNetTiller(Domain, "lab");

		// Act
		if (storeFirst)
		{
			_ = first.UseLeaseStore<CountingStore>();
			_ = second.UseLeaseCoordinator(host);
		}
		else
		{
			_ = first.UseLeaseCoordinator(host);
			_ = second.UseLeaseStore<CountingStore>();
		}

		using ServiceProvider provider = Build(services);

		// Assert
		FeatureFinding finding = Assert.Single(LeaseFindings(provider));
		Assert.Equal(FeatureSeverity.Problem, finding.Severity);
		Assert.Equal("lab", finding.Domain);
	}

	private static void Select(INetTillerBuilder builder, string how, CountingStore store)
	{
		switch (how)
		{
			case "instance":
				_ = builder.UseLeaseStore(store);
				break;
			case "type":
				_ = builder.UseLeaseStore<CountingStore>();
				break;
			default:
				throw new ArgumentOutOfRangeException(nameof(how), how, "Unknown way to select a store.");
		}
	}

	#endregion

	#region The wiring of the coordinator

	/// <summary>
	/// Verifies the promises of <see cref="LeaseStoreBuilderExtensions.AddStoreBackedCoordinator"/>: it returns the collection it was given, adds exactly one singleton registration of the lease coordinator, built by a
	/// factory, and removes nothing, neither an earlier registration of the coordinator nor one of the store nor any other; the coordinator the container then hands out keeps its leases in the store.
	/// </summary>
	[Fact]
	public void AddStoreBackedCoordinator_ReturnsTheSameCollection_AddsOneSingletonCoordinator_AndRemovesNothing()
	{
		// Arrange
		RecordingLeaseCoordinator host = new(new InProcessDeviceLeaseCoordinator());
		CountingStore store = new();
		ServiceCollection services = NewServices();
		_ = services.AddSingleton<IDeviceLeaseCoordinator>(host);
		_ = services.AddSingleton<IDeviceLeaseStore>(store);

		// Act
		IServiceCollection returned = services.AddStoreBackedCoordinator();
		using ServiceProvider provider = Build(services);

		// Assert
		Assert.Same(services, returned);
		Assert.Equal(4, services.Count);
		Assert.Equal([typeof(TimeProvider), typeof(IDeviceLeaseCoordinator), typeof(IDeviceLeaseStore), typeof(IDeviceLeaseCoordinator)], services.Select(static descriptor => descriptor.ServiceType));
		Assert.Same(host, services[1].ImplementationInstance);
		Assert.Same(store, services[2].ImplementationInstance);
		ServiceDescriptor added = services[3];
		Assert.Equal(ServiceLifetime.Singleton, added.Lifetime);
		Assert.NotNull(added.ImplementationFactory);
		_ = Assert.IsType<StoreBackedDeviceLeaseCoordinator>(provider.GetRequiredService<IDeviceLeaseCoordinator>());
	}

	#endregion

	#region The store of a factory

	/// <summary>
	/// Verifies that the factory overload creates the store once, from the provider of the container, registers a coordinator over it, and that the client takes its leases from it.
	/// </summary>
	/// <returns>A task that completes when the test has run.</returns>
	[Fact]
	public async Task UseLeaseStore_OfAFactory_CreatesTheStoreOnceFromTheContainer_AndTheClientUsesIt()
	{
		// Arrange
		ServiceCollection services = NewServices();
		List<TimeProvider> clocksSeen = [];
		_ = services.AddNetTillerWithDefaultDrivers(Domain).UseCustomProtocol(OWNER, TransportDescriptor.ForSshLike(), Scripted()).UseLeaseStore(OWNER, provider =>
		{
			clocksSeen.Add(provider.GetRequiredService<TimeProvider>());
			return new CountingStore();
		});
		using ServiceProvider provider = Build(services);

		// Act
		_ = await provider.GetRequiredService<INetTillerClient>().SendCommandAsync(_target, "uname -r", cancellationToken: Ct);
		_ = await provider.GetRequiredService<INetTillerClient>().SendCommandAsync(_target, "uname -r", cancellationToken: Ct);

		// Assert
		CountingStore created = Assert.IsType<CountingStore>(provider.GetRequiredService<IDeviceLeaseStore>());
		Assert.Same(_time, Assert.Single(clocksSeen));
		Assert.Equal(2, created.Acquisitions);
		ServiceDescriptor store = Assert.Single(services, static candidate => candidate.ServiceType == typeof(IDeviceLeaseStore));
		Assert.Equal(ServiceLifetime.Singleton, store.Lifetime);
		_ = Assert.Single(services, static candidate => candidate.ServiceType == typeof(IDeviceLeaseCoordinator));
		_ = Assert.IsType<StoreBackedDeviceLeaseCoordinator>(provider.GetRequiredService<IDeviceLeaseCoordinator>());
	}

	/// <summary>
	/// Verifies that the container disposes a store that the factory gave it.
	/// </summary>
	/// <returns>A task that completes when the test has run.</returns>
	[Fact]
	public async Task UseLeaseStore_OfAFactory_TheContainerDisposesTheStore()
	{
		// Arrange
		using DisposableStore store = new();
		ServiceCollection services = NewServices();
		_ = services.AddNetTillerWithDefaultDrivers(Domain).UseLeaseStore(OWNER, _ => store);
		ServiceProvider provider = Build(services);
		_ = provider.GetRequiredService<IDeviceLeaseStore>();

		// Act
		await provider.DisposeAsync();

		// Assert
		Assert.True(store.Disposed);
	}

	/// <summary>
	/// Verifies that the factory overload replaces the store and the coordinator that were there, a coordinator that the host registered included.
	/// </summary>
	[Fact]
	public void UseLeaseStore_OfAFactory_ReplacesTheEarlierRegistrations()
	{
		// Arrange
		ServiceCollection services = NewServices();
		_ = services.AddSingleton<IDeviceLeaseCoordinator>(static _ => throw new InvalidOperationException("The host coordinator was not replaced."));

		// Act
		_ = services.AddNetTillerWithDefaultDrivers(Domain).UseLeaseStore(new CountingStore()).UseLeaseStore(OWNER, static _ => new SimpleLeaseStore(TimeProvider.System));
		using ServiceProvider provider = Build(services);

		// Assert
		_ = Assert.Single(services, static candidate => candidate.ServiceType == typeof(IDeviceLeaseStore));
		_ = Assert.Single(services, static candidate => candidate.ServiceType == typeof(IDeviceLeaseCoordinator));
		_ = Assert.IsType<SimpleLeaseStore>(provider.GetRequiredService<IDeviceLeaseStore>());
		_ = Assert.IsType<StoreBackedDeviceLeaseCoordinator>(provider.GetRequiredService<IDeviceLeaseCoordinator>());
		Assert.Equal(FeatureSeverity.Information, Assert.Single(LeaseFindings(provider), static finding => finding.Owner == OWNER).Severity);
	}

	/// <summary>
	/// Verifies that the factory overload records the selection under the owner it is given, with the name of the type the factory returns as the key.
	/// </summary>
	[Fact]
	public void UseLeaseStore_OfAFactory_IsRecordedUnderTheGivenOwner()
	{
		// Arrange
		ServiceCollection services = NewServices();

		// Act
		_ = services.AddNetTillerWithDefaultDrivers(Domain).UseLeaseStore("Contoso.Leases", static _ => new CountingStore());
		using ServiceProvider provider = Build(services);

		// Assert
		FeatureRecord record = Assert.Single(provider.GetRequiredService<FeatureCatalog>().Effective, static candidate => candidate.Seam == FeatureSeams.LEASE_COORDINATOR);
		Assert.Equal((nameof(CountingStore), "Contoso.Leases"), (record.Key, record.Owner));
	}

	/// <summary>
	/// Verifies that the factory overload refuses an owner that is missing or is not a feature name before it changes anything, so the earlier store and coordinator stay.
	/// </summary>
	/// <param name="owner">The owner.</param>
	[Theory]
	[InlineData(null)]
	[InlineData("")]
	[InlineData("   ")]
	[InlineData("Contoso Leases")]
	[InlineData("aaaaaaaaaabbbbbbbbbbccccccccccddddddddddeeeeeeeeeeffffffffffggggg")]
	public void UseLeaseStore_OfAFactory_WithAnInvalidOwner_ThrowsAndChangesNothing(string? owner)
	{
		// Arrange
		ServiceCollection services = NewServices();
		INetTillerBuilder builder = services.AddNetTillerWithDefaultDrivers(Domain).UseLeaseStore(new CountingStore());
		ServiceDescriptor[] before = [.. services];

		// Act
		ArgumentException exception = Assert.ThrowsAny<ArgumentException>(() => builder.UseLeaseStore(owner!, static _ => new CountingStore()));

		// Assert
		Assert.Equal("owner", exception.ParamName);
		Assert.Equal(owner is null, exception is ArgumentNullException);
		Assert.Equal(before, services);
	}

	#endregion

	#region Arguments

	/// <summary>
	/// Verifies that the verbs refuse a missing builder and the instance overload refuses a missing store, before they change the collection, and that the wiring of the store-backed coordinator refuses a missing
	/// service collection.
	/// </summary>
	[Fact]
	public void UseLeaseStore_WithNullArguments_Throws()
	{
		// Arrange
		ServiceCollection services = NewServices();
		INetTillerBuilder builder = services.AddNetTillerWithDefaultDrivers(Domain);
		int before = services.Count;

		// Act and Assert
		_ = Assert.Throws<ArgumentNullException>(static () => LeaseStoreBuilderExtensions.UseLeaseStore<CountingStore>(null!));
		_ = Assert.Throws<ArgumentNullException>(static () => LeaseStoreBuilderExtensions.UseLeaseStore(null!, new CountingStore()));
		ArgumentNullException instance = Assert.Throws<ArgumentNullException>(() => builder.UseLeaseStore(null!));
		_ = Assert.Throws<ArgumentNullException>(static () => LeaseStoreBuilderExtensions.UseLeaseStore(null!, OWNER, static _ => new CountingStore()));
		ArgumentNullException factory = Assert.Throws<ArgumentNullException>(() => builder.UseLeaseStore(OWNER, (Func<IServiceProvider, CountingStore>)null!));
		_ = Assert.Throws<ArgumentNullException>(static () => LeaseStoreBuilderExtensions.AddStoreBackedCoordinator(null!));
		Assert.Equal(before, services.Count);

		// A bare null is the instance overload: the compiler cannot infer a store type from it.
		Assert.Equal("store", instance.ParamName);
		Assert.Equal("configureStore", factory.ParamName);
	}

	#endregion

	/// <summary>A store that grants every claim at once, counts the claims and the releases, and records whether it was disposed.</summary>
	[SuppressMessage("Performance", "CA1812:Avoid uninstantiated internal classes", Justification = "Instantiated by the dependency injection container under test.")]
	private sealed class CountingStore : IDeviceLeaseStore
	{
		private int _acquisitions;

		private int _releases;

		private long _fence;

		public int Acquisitions => Volatile.Read(ref _acquisitions);

		public int Releases => Volatile.Read(ref _releases);

		public ValueTask<DeviceLeaseAcquisition> TryAcquireAsync(DeviceLeaseClaim claim, CancellationToken cancellationToken = default)
		{
			_ = Interlocked.Increment(ref _acquisitions);
			DeviceLeaseGrant grant = new() { Key = claim.Key, Slots = claim.Slots, FenceToken = Interlocked.Increment(ref _fence), Ttl = claim.Ttl };
			return ValueTask.FromResult(new DeviceLeaseAcquisition { Status = DeviceLeaseAcquisitionStatus.Granted, Grant = grant });
		}

		public ValueTask<bool> RenewAsync(DeviceLeaseGrant grant, CancellationToken cancellationToken = default) => ValueTask.FromResult(true);

		public ValueTask ReleaseAsync(DeviceLeaseGrant grant, CancellationToken cancellationToken = default)
		{
			_ = Interlocked.Increment(ref _releases);
			return ValueTask.CompletedTask;
		}
	}

	/// <summary>A store that records whether it was disposed.</summary>
	private sealed class DisposableStore : IDeviceLeaseStore, IDisposable
	{
		public bool Disposed { get; private set; }

		public ValueTask<DeviceLeaseAcquisition> TryAcquireAsync(DeviceLeaseClaim claim, CancellationToken cancellationToken = default) =>
			ValueTask.FromResult(new DeviceLeaseAcquisition { Status = DeviceLeaseAcquisitionStatus.Granted, Grant = new DeviceLeaseGrant { Key = claim.Key, Slots = claim.Slots, FenceToken = 1, Ttl = claim.Ttl } });

		public ValueTask<bool> RenewAsync(DeviceLeaseGrant grant, CancellationToken cancellationToken = default) => ValueTask.FromResult(true);

		public ValueTask ReleaseAsync(DeviceLeaseGrant grant, CancellationToken cancellationToken = default) => ValueTask.CompletedTask;

		public void Dispose() => Disposed = true;
	}
}
