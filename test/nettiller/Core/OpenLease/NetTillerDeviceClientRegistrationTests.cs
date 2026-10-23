// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Diagnostics.Metrics;

using Microsoft.Extensions.Configuration;

namespace GoldBull.NetTiller.Core;

/// <summary>
/// Tests of how <c>AddNetTiller</c> registers <see cref="INetTillerDeviceClient"/>: it is the client of the credential domain, a replacement of <see cref="INetTillerClient"/> is tolerated, and the capability providers of a package
/// reach the leases of every domain.
/// </summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
[SuppressMessage("Reliability", "CA2000:Dispose objects before losing scope", Justification = "The providers are disposed by the test class; the leases are disposed by the tests.")]
public sealed class NetTillerDeviceClientRegistrationTests : IDisposable
{
	private const string OWNER = "GoldBull.NetTiller.Core.Tests";

	private static CancellationToken Ct => TestContext.Current.CancellationToken;

	private readonly ManualTimeProvider _time = new();

	private readonly TelemetryMeterFactory _meters = new();

	private readonly List<ServiceProvider> _providers = [];

	/// <inheritdoc/>
	public void Dispose()
	{
		foreach (ServiceProvider provider in _providers)
		{
			provider.Dispose();
		}

		_meters.Dispose();
	}

	private ServiceProvider Build(Action<IServiceCollection> register)
	{
		ServiceCollection services = new();
		_ = services.AddSingleton<TimeProvider>(_time);
		_ = services.AddSingleton<IMeterFactory>(_meters);
		_ = services.AddSingleton<IConfiguration>(new ConfigurationBuilder().Build());
		register(services);
		ServiceProvider provider = services.BuildServiceProvider(new ServiceProviderOptions { ValidateOnBuild = true, ValidateScopes = true });
		_providers.Add(provider);
		return provider;
	}

	private ScriptedTransportFactory Scripted() => new("ssh", _time)
	{
		ConfigureLinux = static shell => shell.Outputs["uname -r"] = ["6.8.0-generic"],
	};

	private static void Domain(NetTillerOptions options)
	{
		options.DeviceType = "linux";
		options.Username = "netops";
		options.Password = TestSessions.PASSWORD;
		options.Port = 22;
		options.SessionAcquireTimeout = TimeSpan.Zero;
	}

	/// <summary>The facility of the test package.</summary>
	private interface IAcmeFacility
	{
		/// <summary>Gets the device type the facility was provided for.</summary>
		string DeviceType { get; }
	}

	private sealed class AcmeFacility(string deviceType, List<string> log) : IAcmeFacility, IAsyncDisposable
	{
		public string DeviceType { get; } = deviceType;

		public ValueTask DisposeAsync()
		{
			log.Add("acme:dispose");
			return ValueTask.CompletedTask;
		}
	}

	/// <summary>The provider of the test package: the container creates it, so it reads what it needs from the container.</summary>
	[SuppressMessage("Performance", "CA1812:Avoid uninstantiated internal classes", Justification = "The container creates the provider.")]
	private sealed class AcmeProvider(AcmeLog log) : IDeviceCapabilityProvider<IAcmeFacility>
	{
		public ValueTask<IAcmeFacility?> TryProvideAsync(DeviceCapabilityContext context, CancellationToken cancellationToken = default)
		{
			log.Entries.Add($"acme:provide:{context.DeviceType}");
			return ValueTask.FromResult<IAcmeFacility?>(new AcmeFacility(context.DeviceType, log.Entries));
		}
	}

	/// <summary>What the test package records.</summary>
	[SuppressMessage("Performance", "CA1812:Avoid uninstantiated internal classes", Justification = "The container creates the log.")]
	private sealed class AcmeLog
	{
		public List<string> Entries { get; } = [];
	}

	/// <summary>Adds the capability provider of the test package and selects its transport as the session protocol of the credential domain of the builder.</summary>
	private static INetTillerBuilder AddAcme(INetTillerBuilder builder, ScriptedTransportFactory transport)
	{
		builder.Services.TryAddSingleton<AcmeLog>();
		return builder.ConfigureCapabilities(static capabilities => capabilities.AddCapabilityProvider<IAcmeFacility, AcmeProvider>()).UseCustomProtocol(OWNER, TransportDescriptor.ForSshLike(), transport);
	}

	/// <summary>A client that is not the client of NetTiller: every member is unsupported.</summary>
	private sealed class FakeClient : INetTillerClient
	{
		public Task<T> ExecuteAsync<T>(DeviceTarget target, Func<DeviceSession, CancellationToken, Task<T>> operation, CancellationToken cancellationToken = default) => throw new NotSupportedException();

		public Task<CommandResult> SendCommandAsync(DeviceTarget target, string command, CommandOptions? options = null, CancellationToken cancellationToken = default) => throw new NotSupportedException();

		public Task<IReadOnlyList<CommandResult>> SendCommandsAsync(DeviceTarget target, IReadOnlyList<string> commands, CommandOptions? options = null, CancellationToken cancellationToken = default) => throw new NotSupportedException();

		public Task<ConfigResult> SendConfigAsync(DeviceTarget target, IReadOnlyList<string> commands, ConfigOptions? options = null, CancellationToken cancellationToken = default) => throw new NotSupportedException();

		public Task<ConfigSnapshot> GetConfigAsync(DeviceTarget target, ConfigSource source = ConfigSource.Running, CancellationToken cancellationToken = default) => throw new NotSupportedException();

		public Task<ConfigSnapshot> GetConfigAsync(DeviceTarget target, ConfigSource source, ConfigRetrievalOptions options, CancellationToken cancellationToken = default) => throw new NotSupportedException();

		public Task<DeviceProbeResult> TestConnectionAsync(DeviceTarget target, CancellationToken cancellationToken = default) => throw new NotSupportedException();

		public Task<FileTransferResult> TransferFileAsync(DeviceTarget target, FileTransferRequest request, CancellationToken cancellationToken = default) => throw new NotSupportedException();
	}

	/// <summary>An implementation of <see cref="INetTillerDeviceClient"/> that an application registers itself.</summary>
	private sealed class OwnDeviceClient : INetTillerDeviceClient
	{
		public Task<DeviceSessionLease> OpenAsync(DeviceTarget target, DeviceOpenOptions? options = null, CancellationToken cancellationToken = default) => throw new NotSupportedException();
	}

	#region The registration

	/// <summary>
	/// Verifies that the device client of the default domain is the client of the domain: one instance, so a lease and a one-shot call count against the same limit.
	/// </summary>
	[Fact]
	public void AddNetTiller_RegistersTheClientAsTheDeviceClient_OfTheDefaultDomain()
	{
		// Arrange
		using ServiceProvider provider = Build(static services => services.AddNetTiller(Domain).UseSshLikeProtocol());

		// Act
		INetTillerDeviceClient deviceClient = provider.GetRequiredService<INetTillerDeviceClient>();

		// Assert
		Assert.Same(provider.GetRequiredService<INetTillerClient>(), deviceClient);
		Assert.Same(deviceClient, provider.GetRequiredService<INetTillerDeviceClient>());
		Assert.IsType<NetTillerClient>(deviceClient);
	}

	/// <summary>
	/// Verifies that every keyed domain has a device client of its own, which is the keyed client of the domain and not the client of another domain.
	/// </summary>
	[Fact]
	public void AddNetTiller_RegistersTheKeyedClientAsTheKeyedDeviceClient()
	{
		// Arrange
		using ServiceProvider provider = Build(static services =>
		{
			_ = services.AddNetTiller(Domain).UseSshLikeProtocol();
			_ = services.AddNetTiller(Domain, serviceKey: "lab").UseSshLikeProtocol();
			_ = services.AddNetTiller(Domain, serviceKey: "prod").UseSshLikeProtocol();
		});

		// Act
		INetTillerDeviceClient lab = provider.GetRequiredKeyedService<INetTillerDeviceClient>("lab");
		INetTillerDeviceClient prod = provider.GetRequiredKeyedService<INetTillerDeviceClient>("prod");

		// Assert
		Assert.Same(provider.GetRequiredKeyedService<INetTillerClient>("lab"), lab);
		Assert.Same(provider.GetRequiredKeyedService<INetTillerClient>("prod"), prod);
		Assert.NotSame(lab, prod);
		Assert.NotSame(lab, provider.GetRequiredService<INetTillerDeviceClient>());
		Assert.Same(lab, provider.GetRequiredKeyedService<INetTillerDeviceClient>("lab"));
	}

	/// <summary>
	/// Verifies that registering NetTiller again, for the same or another domain, does not register a second device client.
	/// </summary>
	[Fact]
	public void AddNetTiller_Twice_RegistersOneDeviceClientPerDomain()
	{
		// Arrange
		ServiceCollection services = new();
		_ = services.AddNetTiller(Domain).UseSshLikeProtocol();
		_ = services.AddNetTiller(Domain).UseSshLikeProtocol();
		_ = services.AddNetTiller(Domain, serviceKey: "lab").UseSshLikeProtocol();
		_ = services.AddNetTiller(Domain, serviceKey: "lab").UseSshLikeProtocol();

		// Act
		int unkeyed = services.Count(static descriptor => descriptor.ServiceType == typeof(INetTillerDeviceClient) && !descriptor.IsKeyedService);
		int keyed = services.Count(static descriptor => descriptor.ServiceType == typeof(INetTillerDeviceClient) && descriptor.IsKeyedService);

		// Assert
		Assert.Equal((1, 1), (unkeyed, keyed));
	}

	/// <summary>
	/// Verifies that a replacement of the client (a fake) is kept and that registering NetTiller does not fail because of it: only a request for the device client fails, with fixed text.
	/// </summary>
	[Fact]
	public void AddNetTiller_WithAFakeClient_KeepsIt_AndFailsOnlyWhenTheDeviceClientIsRequested()
	{
		// Arrange
		FakeClient fake = new();
		using ServiceProvider provider = Build(services =>
		{
			_ = services.AddSingleton<INetTillerClient>(fake);
			_ = services.AddNetTiller(Domain).UseSshLikeProtocol();
		});

		// Act
		INetTillerClient client = provider.GetRequiredService<INetTillerClient>();
		InvalidOperationException failure = Assert.Throws<InvalidOperationException>(provider.GetRequiredService<INetTillerDeviceClient>);

		// Assert
		Assert.Same(fake, client);
		Assert.Equal(CoreNetTillerServiceCollectionExtensions.NOT_A_DEVICE_CLIENT_MESSAGE, failure.Message);
	}

	/// <summary>
	/// Verifies that the same holds for a keyed fake.
	/// </summary>
	[Fact]
	public void AddNetTiller_WithAFakeKeyedClient_FailsOnlyWhenTheKeyedDeviceClientIsRequested()
	{
		// Arrange
		FakeClient fake = new();
		using ServiceProvider provider = Build(services =>
		{
			_ = services.AddKeyedSingleton<INetTillerClient>("lab", fake);
			_ = services.AddNetTiller(Domain, serviceKey: "lab").UseSshLikeProtocol();
		});

		// Act and Assert
		Assert.Same(fake, provider.GetRequiredKeyedService<INetTillerClient>("lab"));
		InvalidOperationException failure = Assert.Throws<InvalidOperationException>(() => provider.GetRequiredKeyedService<INetTillerDeviceClient>("lab"));
		Assert.Equal(CoreNetTillerServiceCollectionExtensions.NOT_A_DEVICE_CLIENT_MESSAGE, failure.Message);
	}

	/// <summary>
	/// Verifies that an application that registered its own device client keeps it, with or without a fake client next to it.
	/// </summary>
	[Fact]
	public void AddNetTiller_KeepsTheDeviceClientTheApplicationRegistered()
	{
		// Arrange
		OwnDeviceClient own = new();
		using ServiceProvider provider = Build(services =>
		{
			_ = services.AddSingleton<INetTillerClient>(new FakeClient());
			_ = services.AddSingleton<INetTillerDeviceClient>(own);
			_ = services.AddNetTiller(Domain).UseSshLikeProtocol();
		});

		// Act and Assert
		Assert.Same(own, provider.GetRequiredService<INetTillerDeviceClient>());
	}

	/// <summary>
	/// Verifies that a provider that resolved the client and the device client disposes the one instance twice without failing, and closes what the pool kept.
	/// </summary>
	[Fact]
	public async Task DisposingTheContainer_AfterResolvingBothServices_ClosesThePooledSession()
	{
		// Arrange
		ScriptedTransportFactory transport = Scripted();
		ServiceProvider provider = Build(services =>
		{
			_ = services.AddSingleton<IDeviceTransportFactory>(transport);
			_ = services.AddNetTillerWithDefaultDrivers(options =>
			{
				Domain(options);
				options.SessionPoolEnabled = true;
			}).UseSshLikeProtocol();
		});
		_ = provider.GetRequiredService<INetTillerDeviceClient>();
		_ = await provider.GetRequiredService<INetTillerClient>().SendCommandAsync(new DeviceTarget("device.example.com"), "uname -r", cancellationToken: Ct);
		ScriptedDeviceTransport pooled = Assert.Single(transport.Transports);

		// Act
		await provider.DisposeAsync();

		// Assert
		Assert.True(pooled.Disposed);
	}

	#endregion

	#region The health of the leases

	/// <summary>
	/// Verifies that a lease opened through the container goes through the coordinator that the health checks observe: it counts as a held slot until it is disposed, and a lease the coordinator loses is counted as lost.
	/// </summary>
	[Fact]
	public async Task OpenAsync_ThroughTheContainer_FeedsTheLeaseCountersOfTheHealthChecks()
	{
		// Arrange
		ScriptedTransportFactory transport = Scripted();
		LosableLeaseCoordinator coordinator = new(new InProcessDeviceLeaseCoordinator(_time));
		using ServiceProvider provider = Build(services =>
		{
			_ = services.AddSingleton<IDeviceLeaseCoordinator>(coordinator);
			_ = services.AddSingleton<IDeviceTransportFactory>(transport);
			_ = services.AddNetTillerWithDefaultDrivers(Domain).UseSshLikeProtocol();
		});
		NetTillerLeaseCounters counters = provider.GetRequiredService<NetTillerTelemetry>().HealthCounters.Leases;
		TimeSpan window = TimeSpan.FromMinutes(5);

		// Act
		DeviceSessionLease lease = await provider.GetRequiredService<INetTillerDeviceClient>().OpenAsync(new DeviceTarget("device.example.com"), cancellationToken: Ct);
		NetTillerLeaseCounts whileHeld = counters.Read(window);
		coordinator.Lose();
		NetTillerLeaseCounts afterLoss = counters.Read(window);
		await lease.DisposeAsync();
		NetTillerLeaseCounts afterDispose = counters.Read(window);

		// Assert
		Assert.Equal((1L, 1L, 0L), (whileHeld.HeldSlots, whileHeld.Granted, whileHeld.LostLeases));
		Assert.Equal(1L, afterLoss.LostLeases);
		Assert.Equal(1L, afterLoss.HeldSlots);
		Assert.Equal((0L, 1L), (afterDispose.HeldSlots, afterDispose.LostLeases));
	}

	#endregion

	#region The capability providers through the container

	/// <summary>
	/// Verifies the whole path of a capability provider through the container: the provider is added, it is created by the container, a lease asks for the facility and gets it for the device type of the lease, and the end of the
	/// lease disposes the facility.
	/// </summary>
	[Fact]
	public async Task OpenAsync_ServesTheFacilityOfAProvider_AndDisposesItWithTheLease()
	{
		// Arrange
		ScriptedTransportFactory transport = Scripted();
		using ServiceProvider provider = Build(services => AddAcme(services.AddNetTillerWithDefaultDrivers(Domain).UseSshLikeProtocol(), transport));
		INetTillerDeviceClient client = provider.GetRequiredService<INetTillerDeviceClient>();

		// Act
		DeviceSessionLease lease = await client.OpenAsync(new DeviceTarget("device.example.com"), cancellationToken: Ct);
		IAcmeFacility? facility = await lease.GetCapabilityAsync<IAcmeFacility>(Ct);
		IAcmeFacility? again = await lease.GetCapabilityAsync<IAcmeFacility>(Ct);
		await lease.DisposeAsync();

		// Assert
		Assert.NotNull(facility);
		Assert.Equal("linux", facility.DeviceType);
		Assert.Same(facility, again);
		Assert.Equal(["acme:provide:linux", "acme:dispose"], provider.GetRequiredService<AcmeLog>().Entries);
	}

	/// <summary>
	/// Verifies that a lease asks for a facility nobody provides and gets null, not a failure.
	/// </summary>
	[Fact]
	public async Task OpenAsync_WithoutAProviderForTheFacility_ReturnsNull()
	{
		// Arrange
		ScriptedTransportFactory transport = Scripted();
		using ServiceProvider provider = Build(services =>
		{
			_ = services.AddSingleton<IDeviceTransportFactory>(transport);
			_ = services.AddNetTillerWithDefaultDrivers(Domain).UseSshLikeProtocol();
		});
		await using DeviceSessionLease lease = await provider.GetRequiredService<INetTillerDeviceClient>().OpenAsync(new DeviceTarget("device.example.com"), cancellationToken: Ct);

		// Act
		IAcmeFacility? facility = await lease.GetCapabilityAsync<IAcmeFacility>(Ct);

		// Assert
		Assert.Null(facility);
	}

	/// <summary>
	/// Verifies that the providers added from one domain serve the leases of every domain: the providers are shared, and adding the provider from a second domain registers it once.
	/// </summary>
	[Fact]
	public async Task AddCapabilityProvider_FromTwoDomains_RegistersTheProviderOnce_AndServesBothDomains()
	{
		// Arrange
		ScriptedTransportFactory defaultTransport = Scripted();
		ScriptedTransportFactory labTransport = Scripted();
		using ServiceProvider provider = Build(services =>
		{
			_ = AddAcme(services.AddNetTillerWithDefaultDrivers(Domain).UseSshLikeProtocol(), defaultTransport);
			_ = AddAcme(services.AddNetTiller(Domain, serviceKey: "lab").UseSshLikeProtocol(), labTransport);
		});

		// Act
		await using DeviceSessionLease first = await provider.GetRequiredService<INetTillerDeviceClient>().OpenAsync(new DeviceTarget("a.example.com"), cancellationToken: Ct);
		await using DeviceSessionLease second = await provider.GetRequiredKeyedService<INetTillerDeviceClient>("lab").OpenAsync(new DeviceTarget("b.example.com"), cancellationToken: Ct);
		IAcmeFacility? one = await first.GetCapabilityAsync<IAcmeFacility>(Ct);
		IAcmeFacility? two = await second.GetCapabilityAsync<IAcmeFacility>(Ct);

		// Assert
		Assert.Single(provider.GetServices<IDeviceCapabilityProvider<IAcmeFacility>>());
		Assert.NotNull(one);
		Assert.NotNull(two);
		Assert.NotSame(one, two);
		Assert.Single(defaultTransport.Requests);
		Assert.Single(labTransport.Requests);
	}

	#endregion
}
