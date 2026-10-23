// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Core.Connections;

/// <summary>
/// Tests of <see cref="NetTillerBuilderExtensions.UseLeaseCoordinator{T}"/> and its instance overload: the registered coordinator replaces the default, the client reaches it through the health wrapper, it is shared by every
/// credential domain, and a coordinator that is registered before <c>AddNetTiller</c> and one that the verb registers after it end in the same state.
/// </summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class UseLeaseCoordinatorTests : IDisposable
{
	private const string OWNER = "GoldBull.NetTiller.Core.Tests";

	private static readonly DeviceTarget _target = new("device.example.com");

	private readonly ManualTimeProvider _time = new();

	private readonly List<ServiceProvider> _providers = [];

	private const string HOST_BEFORE = "host-before-AddNetTiller";

	private const string HOST_REPLACES = "host-replaces-after-AddNetTiller";

	private const string VERB_AFTER = "verb-after-AddNetTiller";

	private const string BUILDER_BEFORE = "builder-before-AddNetTiller";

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

	private static NetTillerLeaseCounts CountsOf(ServiceProvider provider) => provider.GetRequiredService<NetTillerTelemetry>().HealthCounters.Leases.Read(TimeSpan.FromMinutes(5));

	#region The default is replaced

	/// <summary>
	/// Verifies that a coordinator the verb registers replaces the default: no default registration is left, the container hands out that coordinator, and the client takes its lease from it.
	/// </summary>
	[Fact]
	public async Task UseLeaseCoordinator_AfterAddNetTiller_ReplacesTheDefault_AndTheClientUsesIt()
	{
		// Arrange
		CountingCoordinator coordinator = new();
		ServiceCollection services = NewServices();
		_ = services.AddNetTillerWithDefaultDrivers(Domain).UseCustomProtocol(OWNER, TransportDescriptor.ForSshLike(), Scripted()).UseLeaseCoordinator(coordinator);
		using ServiceProvider provider = Build(services);

		// Act
		_ = await provider.GetRequiredService<INetTillerClient>().SendCommandAsync(_target, "uname -r", cancellationToken: Ct);

		// Assert
		ServiceDescriptor descriptor = Assert.Single(services, static candidate => candidate.ServiceType == typeof(IDeviceLeaseCoordinator));
		Assert.Same(coordinator, descriptor.ImplementationInstance);
		Assert.Same(coordinator, provider.GetRequiredService<IDeviceLeaseCoordinator>());
		Assert.Equal(1, coordinator.Acquisitions);
	}

	/// <summary>
	/// Verifies that the client still reaches a replaced coordinator through the health wrapper: the grant is counted, the slot is held while the work runs, and nothing is held after it.
	/// </summary>
	[Fact]
	public async Task UseLeaseCoordinator_AfterAddNetTiller_KeepsTheHealthWrapperCountingTheSlots()
	{
		// Arrange
		CountingCoordinator coordinator = new();
		ServiceCollection services = NewServices();
		_ = services.AddNetTillerWithDefaultDrivers(Domain).UseCustomProtocol(OWNER, TransportDescriptor.ForSshLike(), Scripted()).UseLeaseCoordinator(coordinator);
		using ServiceProvider provider = Build(services);
		NetTillerLeaseCounts whileHeld = default;

		// Act
		_ = await provider.GetRequiredService<INetTillerClient>().ExecuteAsync(_target, (_, _) =>
		{
			whileHeld = CountsOf(provider);
			return Task.FromResult(1);
		}, Ct);

		// Assert
		NetTillerLeaseCounts after = CountsOf(provider);
		Assert.Equal(1, whileHeld.HeldSlots);
		Assert.Equal(1, whileHeld.Devices);
		Assert.Equal(1, after.Granted);
		Assert.Equal(0, after.HeldSlots);
		Assert.Equal(0, after.Devices);
		Assert.Equal(1, coordinator.Acquisitions);
	}

	/// <summary>
	/// Verifies that the generic overload registers the type, so the container creates the coordinator, and that the client uses the instance the container created.
	/// </summary>
	[Fact]
	public async Task UseLeaseCoordinator_OfAType_RegistersTheTypeAsTheOnlyCoordinator()
	{
		// Arrange
		ServiceCollection services = NewServices();
		_ = services.AddNetTillerWithDefaultDrivers(Domain).UseCustomProtocol(OWNER, TransportDescriptor.ForSshLike(), Scripted()).UseLeaseCoordinator<CountingCoordinator>();
		using ServiceProvider provider = Build(services);

		// Act
		_ = await provider.GetRequiredService<INetTillerClient>().SendCommandAsync(_target, "uname -r", cancellationToken: Ct);

		// Assert
		ServiceDescriptor descriptor = Assert.Single(services, static candidate => candidate.ServiceType == typeof(IDeviceLeaseCoordinator));
		Assert.Equal(typeof(CountingCoordinator), descriptor.ImplementationType);
		Assert.Equal(ServiceLifetime.Singleton, descriptor.Lifetime);
		CountingCoordinator created = Assert.IsType<CountingCoordinator>(provider.GetRequiredService<IDeviceLeaseCoordinator>());
		Assert.Same(created, provider.GetRequiredService<IDeviceLeaseCoordinator>());
		Assert.Equal(1, created.Acquisitions);
	}

	/// <summary>
	/// Verifies that the last registration wins inside one container, whichever overload made it, and that only that one is left.
	/// </summary>
	[Fact]
	public void UseLeaseCoordinator_CalledTwice_KeepsTheLastRegistrationOnly()
	{
		// Arrange
		CountingCoordinator first = new();
		CountingCoordinator second = new();
		ServiceCollection services = NewServices();

		// Act
		_ = services.AddNetTillerWithDefaultDrivers(Domain).UseLeaseCoordinator(first).UseLeaseCoordinator<CountingCoordinator>().UseLeaseCoordinator(second);
		using ServiceProvider provider = Build(services);

		// Assert
		_ = Assert.Single(services, static candidate => candidate.ServiceType == typeof(IDeviceLeaseCoordinator));
		Assert.Same(second, provider.GetRequiredService<IDeviceLeaseCoordinator>());
	}

	/// <summary>
	/// Verifies that both overloads return the builder they were given, for chaining.
	/// </summary>
	[Fact]
	public void UseLeaseCoordinator_ReturnsTheBuilder()
	{
		// Arrange
		INetTillerBuilder builder = NewServices().AddNetTillerWithDefaultDrivers(Domain);

		// Act
		INetTillerBuilder ofType = builder.UseLeaseCoordinator<CountingCoordinator>();
		INetTillerBuilder ofInstance = builder.UseLeaseCoordinator(new CountingCoordinator());

		// Assert
		Assert.Same(builder, ofType);
		Assert.Same(builder, ofInstance);
	}

	/// <summary>
	/// Verifies that a registration without a coordinator keeps the default: it is the in-process coordinator, one for every domain.
	/// </summary>
	[Fact]
	public void AddNetTiller_WithoutAReplacement_KeepsTheInProcessDefault()
	{
		// Arrange
		ServiceCollection services = NewServices();
		_ = services.AddNetTiller(Domain);
		_ = services.AddNetTiller(Domain, "lab");

		// Act
		using ServiceProvider provider = Build(services);

		// Assert
		_ = Assert.Single(services, static candidate => candidate.ServiceType == typeof(IDeviceLeaseCoordinator));
		Assert.IsType<InProcessDeviceLeaseCoordinator>(provider.GetRequiredService<IDeviceLeaseCoordinator>());
	}

	#endregion

	#region Shared by every domain

	/// <summary>
	/// Verifies that a keyed builder registers the coordinator for the whole container, not for its key, so the default domain and the keyed domain take their leases from the same coordinator.
	/// </summary>
	[Fact]
	public async Task UseLeaseCoordinator_OnAKeyedBuilder_IsSharedByEveryDomain()
	{
		// Arrange
		CountingCoordinator coordinator = new();
		ScriptedTransportFactory ssh = Scripted();
		ServiceCollection services = NewServices();
		_ = services.AddNetTillerWithDefaultDrivers(Domain).UseCustomProtocol(OWNER, TransportDescriptor.ForSshLike(), ssh);
		_ = services.AddNetTiller(Domain, "lab").UseCustomProtocol(OWNER, TransportDescriptor.ForSshLike(), ssh).UseLeaseCoordinator(coordinator);
		using ServiceProvider provider = Build(services);

		// Act
		_ = await provider.GetRequiredService<INetTillerClient>().SendCommandAsync(_target, "uname -r", cancellationToken: Ct);
		_ = await provider.GetRequiredKeyedService<INetTillerClient>("lab").SendCommandAsync(_target, "uname -r", cancellationToken: Ct);

		// Assert
		Assert.DoesNotContain(services, static candidate => candidate.ServiceType == typeof(IDeviceLeaseCoordinator) && candidate.IsKeyedService);
		Assert.Equal(2, coordinator.Acquisitions);
		Assert.Equal(2, CountsOf(provider).Granted);
	}

	/// <summary>
	/// Verifies that a coordinator selected from the builders of two domains leaves one registration and is reported as a problem of the features, because the coordinator belongs to the container and was
	/// selected from two builders.
	/// </summary>
	[Fact]
	public void UseLeaseCoordinator_FromTwoDomains_LeavesOneRegistrationAndReportsAProblemOfTheFeatures()
	{
		// Arrange
		CountingCoordinator coordinator = new();
		ServiceCollection services = NewServices();

		// Act
		_ = services.AddNetTillerWithDefaultDrivers(Domain).UseLeaseCoordinator(coordinator);
		_ = services.AddNetTiller(Domain, "lab").UseLeaseCoordinator(coordinator);
		using ServiceProvider provider = Build(services);

		// Assert
		_ = Assert.Single(services, static candidate => candidate.ServiceType == typeof(IDeviceLeaseCoordinator));
		Assert.Same(coordinator, provider.GetRequiredService<IDeviceLeaseCoordinator>());
		FeatureFinding finding = Assert.Single(provider.GetRequiredService<FeatureCatalog>().Findings);
		Assert.Equal(FeatureSeverity.Problem, finding.Severity);
		Assert.Equal("lab", finding.Domain);
	}

	#endregion

	#region Before and after AddNetTiller

	/// <summary>
	/// Verifies that a coordinator reaches the client in the same state however it was registered: the host before <c>AddNetTiller</c>, the host after it, the verb after it, or a builder before it. The container holds one
	/// registration, which is the instance itself (no default is left behind), hands it out, and the client takes its lease from it through the health wrapper.
	/// </summary>
	/// <param name="style">How the coordinator is registered (one of the constants of this class).</param>
	/// <returns>A task that completes when the test has run.</returns>
	[Theory]
	[InlineData(HOST_BEFORE)]
	[InlineData(HOST_REPLACES)]
	[InlineData(VERB_AFTER)]
	[InlineData(BUILDER_BEFORE)]
	public async Task ACoordinator_HoweverItIsRegistered_ReachesTheClientInTheSameState(string style)
	{
		// Arrange
		CountingCoordinator coordinator = new();
		ServiceCollection services = NewServices();
		ScriptedTransportFactory ssh = Scripted();
		switch (style)
		{
			case HOST_BEFORE:
				_ = services.AddSingleton<IDeviceLeaseCoordinator>(coordinator);
				_ = services.AddNetTillerWithDefaultDrivers(Domain).UseCustomProtocol(OWNER, TransportDescriptor.ForSshLike(), ssh);
				break;
			case HOST_REPLACES:
				_ = services.AddNetTillerWithDefaultDrivers(Domain).UseCustomProtocol(OWNER, TransportDescriptor.ForSshLike(), ssh);
				_ = services.RemoveAll<IDeviceLeaseCoordinator>().AddSingleton<IDeviceLeaseCoordinator>(coordinator);
				break;
			case VERB_AFTER:
				_ = services.AddNetTillerWithDefaultDrivers(Domain).UseCustomProtocol(OWNER, TransportDescriptor.ForSshLike(), ssh).UseLeaseCoordinator(coordinator);
				break;
			case BUILDER_BEFORE:
				_ = new DetachedBuilder(services).UseLeaseCoordinator(coordinator);
				_ = services.AddNetTillerWithDefaultDrivers(Domain).UseCustomProtocol(OWNER, TransportDescriptor.ForSshLike(), ssh);
				break;
			default:
				throw new ArgumentOutOfRangeException(nameof(style), style, "Unknown way to register a coordinator.");
		}

		using ServiceProvider provider = Build(services);

		// Act
		_ = await provider.GetRequiredService<INetTillerClient>().SendCommandAsync(_target, "uname -r", cancellationToken: Ct);

		// Assert
		ServiceDescriptor descriptor = Assert.Single(services, static candidate => candidate.ServiceType == typeof(IDeviceLeaseCoordinator));
		Assert.Same(coordinator, descriptor.ImplementationInstance);
		Assert.Same(coordinator, provider.GetRequiredService<IDeviceLeaseCoordinator>());
		Assert.Equal(1, coordinator.Acquisitions);
		Assert.Equal(1, CountsOf(provider).Granted);
	}

	/// <summary>
	/// Verifies that a coordinator that the host registered is kept when <c>AddNetTiller</c> is called again for another credential domain, and that the second call does not bring the default back: once with the
	/// coordinator registered in the service collection before the first <c>AddNetTiller</c>, and once registered with <c>UseLeaseCoordinator</c> after it.
	/// </summary>
	/// <param name="beforeAddNetTiller"><see langword="true"/> to register the coordinator in the service collection before the first call of <c>AddNetTiller</c>; <see langword="false"/> to register it with the builder after it.</param>
	[Theory]
	[InlineData(true)]
	[InlineData(false)]
	public void AddNetTiller_CalledAgain_KeepsTheCoordinatorThatWasRegistered(bool beforeAddNetTiller)
	{
		// Arrange
		CountingCoordinator coordinator = new();
		ServiceCollection services = NewServices();
		if (beforeAddNetTiller)
		{
			_ = services.AddSingleton<IDeviceLeaseCoordinator>(coordinator);
			_ = services.AddNetTiller(Domain);
		}
		else
		{
			_ = services.AddNetTiller(Domain).UseLeaseCoordinator(coordinator);
		}

		// Act
		_ = services.AddNetTiller(Domain, "lab");
		using ServiceProvider provider = Build(services);

		// Assert
		ServiceDescriptor descriptor = Assert.Single(services, static candidate => candidate.ServiceType == typeof(IDeviceLeaseCoordinator));
		Assert.Same(coordinator, descriptor.ImplementationInstance);
		Assert.Same(coordinator, provider.GetRequiredService<IDeviceLeaseCoordinator>());
	}

	/// <summary>
	/// Verifies that a host that registered its own coordinator before <c>AddNetTiller</c> loses it to the verb called afterwards: the last registration wins, as for the credential provider.
	/// </summary>
	[Fact]
	public void UseLeaseCoordinator_AfterAHostRegistration_ReplacesIt()
	{
		// Arrange
		CountingCoordinator host = new();
		CountingCoordinator verbCoordinator = new();
		ServiceCollection services = NewServices();
		_ = services.AddSingleton<IDeviceLeaseCoordinator>(host);

		// Act
		_ = services.AddNetTillerWithDefaultDrivers(Domain).UseLeaseCoordinator(verbCoordinator);
		using ServiceProvider provider = Build(services);

		// Assert
		_ = Assert.Single(services, static candidate => candidate.ServiceType == typeof(IDeviceLeaseCoordinator));
		Assert.Same(verbCoordinator, provider.GetRequiredService<IDeviceLeaseCoordinator>());
	}

	#endregion

	#region Arguments

	/// <summary>
	/// Verifies that both overloads refuse a missing builder and the instance overload refuses a missing coordinator, before they change the collection.
	/// </summary>
	[Fact]
	public void UseLeaseCoordinator_WithNullArguments_Throws()
	{
		// Arrange
		ServiceCollection services = NewServices();
		INetTillerBuilder builder = services.AddNetTillerWithDefaultDrivers(Domain);
		int before = services.Count;

		// Act and Assert
		_ = Assert.Throws<ArgumentNullException>(static () => NetTillerBuilderExtensions.UseLeaseCoordinator<CountingCoordinator>(null!));
		_ = Assert.Throws<ArgumentNullException>(static () => NetTillerBuilderExtensions.UseLeaseCoordinator(null!, new CountingCoordinator()));
		_ = Assert.Throws<ArgumentNullException>(() => builder.UseLeaseCoordinator(null!));
		Assert.Equal(before, services.Count);
	}

	#endregion

	/// <summary>A builder over a service collection that no <c>AddNetTiller</c> call has returned.</summary>
	private sealed class DetachedBuilder(IServiceCollection services) : INetTillerBuilder
	{
		public IServiceCollection Services => services;

		public string? Name => null;
	}

	/// <summary>A coordinator that grants every request at once and counts the requests.</summary>
	[SuppressMessage("Performance", "CA1812:Avoid uninstantiated internal classes", Justification = "Instantiated by the dependency injection container under test.")]
	private sealed class CountingCoordinator : IDeviceLeaseCoordinator
	{
		private int _acquisitions;

		public int Acquisitions => Volatile.Read(ref _acquisitions);

		[SuppressMessage("Reliability", "CA2000:Dispose objects before losing scope", Justification = "The caller owns the lease and disposes it.")]
		public ValueTask<DeviceLease> AcquireAsync(DeviceLeaseRequest request, CancellationToken cancellationToken = default)
		{
			_ = Interlocked.Increment(ref _acquisitions);
			return ValueTask.FromResult(new DeviceLease(request.Key, 1, 1, static () => ValueTask.CompletedTask));
		}
	}
}
