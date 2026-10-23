// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging.Abstractions;

namespace GoldBull.NetTiller.Core;

/// <summary>
/// Tests of <c>AddNetTiller</c> and the builder extensions: default and keyed registrations, options naming, shared
/// singletons, <c>TryAdd</c> idempotence, optional services, argument validation, configuration binding, start-up validation, and the redaction of a retrieved configuration
/// according to the options of the credential domain of the client.
/// </summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class CoreNetTillerServiceCollectionExtensionsTests : IDisposable
{
	private const string HOST = "device.example.com";

	private readonly ManualTimeProvider _time = new();

	private readonly ScriptedDeviceFarm _farm;

	private readonly List<ServiceProvider> _providers = [];

	/// <summary>Initializes a new instance of the <see cref="CoreNetTillerServiceCollectionExtensionsTests"/> class.</summary>
	public CoreNetTillerServiceCollectionExtensionsTests()
	{
		_farm = new ScriptedDeviceFarm(_time);
	}

	/// <inheritdoc/>
	public void Dispose()
	{
		foreach (ServiceProvider provider in _providers)
		{
			provider.Dispose();
		}
	}

	/// <summary>Creates a service collection whose device connections go to the scripted farm on the fake clock.</summary>
	private ServiceCollection NewServices()
	{
		ServiceCollection services = new();

		// Registered before AddNetTiller on purpose: the TryAdd registrations keep the test doubles.
		services.AddSingleton<TimeProvider>(_time);
		services.AddSingleton<IDeviceSessionFactory>(_farm.Factory);
		return services;
	}

	private ServiceProvider Build(IServiceCollection services)
	{
		ServiceProvider provider = services.BuildServiceProvider(new ServiceProviderOptions { ValidateOnBuild = true, ValidateScopes = true });
		_providers.Add(provider);
		return provider;
	}

	private static Action<NetTillerOptions> Domain(string username, string? password = "pw") => o =>
	{
		o.DeviceType = "linux";
		o.Username = username;
		o.Password = password;
		o.Port = 22;
	};

	private static IConfiguration Config(params (string Key, string Value)[] values) =>
		new ConfigurationBuilder().AddInMemoryCollection(values.Select(static v => new KeyValuePair<string, string?>(v.Key, v.Value))).Build();

	private static int Count<TService>(IServiceCollection services) => services.Count(static d => d.ServiceType == typeof(TService) && !d.IsKeyedService);

	private static IHostBuilder HostWith(Action<IServiceCollection> register, params (string Key, string Value)[] configuration) =>
		new HostBuilder()
			.ConfigureAppConfiguration(builder => builder.AddInMemoryCollection(configuration.Select(static v => new KeyValuePair<string, string?>(v.Key, v.Value))))
			.ConfigureServices((_, services) => register(services));

	private static CancellationToken Ct => TestContext.Current.CancellationToken;

	#region Default and keyed registrations

	/// <summary>
	/// Verifies that the default registration resolves one shared client.
	/// </summary>
	[Fact]
	public void AddNetTiller_WithoutKey_RegistersASingletonClient()
	{
		// Arrange
		ServiceCollection services = NewServices();
		services.AddNetTiller(Domain("default-user")).UseSshLikeProtocol();
		ServiceProvider provider = Build(services);

		// Act
		INetTillerClient first = provider.GetRequiredService<INetTillerClient>();
		INetTillerClient second = provider.GetRequiredService<INetTillerClient>();

		// Assert
		Assert.IsType<NetTillerClient>(first);
		Assert.Same(first, second);
		Assert.Same(_farm.Factory, provider.GetRequiredService<IDeviceSessionFactory>());
	}

	/// <summary>
	/// Verifies that a keyed registration resolves a keyed client and does not register an unkeyed one.
	/// </summary>
	[Fact]
	public void AddNetTiller_WithKey_RegistersAKeyedSingletonClientOnly()
	{
		// Arrange
		ServiceCollection services = NewServices();
		services.AddNetTiller(Domain("lab-user"), "lab").UseSshLikeProtocol();
		ServiceProvider provider = Build(services);

		// Act
		INetTillerClient first = provider.GetRequiredKeyedService<INetTillerClient>("lab");
		INetTillerClient second = provider.GetRequiredKeyedService<INetTillerClient>("lab");

		// Assert
		Assert.Same(first, second);
		Assert.Null(provider.GetService<INetTillerClient>());
		Assert.Null(provider.GetKeyedService<INetTillerClient>("other"));
	}

	/// <summary>
	/// Verifies that a blank service key means the default registration.
	/// </summary>
	/// <param name="key">The blank key.</param>
	[Theory]
	[InlineData("")]
	[InlineData("   ")]
	public void AddNetTiller_WithBlankKey_IsTheDefaultRegistration(string key)
	{
		// Arrange
		ServiceCollection services = NewServices();

		// Act
		INetTillerBuilder builder = services.AddNetTiller(Domain("default-user"), key).UseSshLikeProtocol();
		ServiceProvider provider = Build(services);

		// Assert
		Assert.Null(builder.Name);
		Assert.NotNull(provider.GetService<INetTillerClient>());
	}

	/// <summary>
	/// Verifies that the builder exposes the collection and the service key.
	/// </summary>
	[Fact]
	public void AddNetTiller_ReturnsABuilderWithTheServicesAndTheKey()
	{
		// Arrange
		ServiceCollection services = NewServices();

		// Act
		INetTillerBuilder unkeyed = services.AddNetTiller().UseSshLikeProtocol();
		INetTillerBuilder keyed = services.AddNetTiller(serviceKey: "lab").UseSshLikeProtocol();

		// Assert
		Assert.Same(services, unkeyed.Services);
		Assert.Null(unkeyed.Name);
		Assert.Same(services, keyed.Services);
		Assert.Equal("lab", keyed.Name);
	}

	/// <summary>
	/// Verifies that the options name equals the service key: each domain has its own options.
	/// </summary>
	[Fact]
	public void AddNetTiller_OptionsNameEqualsTheServiceKey()
	{
		// Arrange
		ServiceCollection services = NewServices();
		services.AddNetTiller(Domain("default-user")).UseSshLikeProtocol();
		services.AddNetTiller(Domain("lab-user"), "lab").UseSshLikeProtocol();
		ServiceProvider provider = Build(services);

		// Act
		NetTillerOptions defaults = provider.GetRequiredService<IOptions<NetTillerOptions>>().Value;
		NetTillerOptions lab = provider.GetRequiredService<IOptionsMonitor<NetTillerOptions>>().Get("lab");

		// Assert
		Assert.Equal("default-user", defaults.Username);
		Assert.Equal("lab-user", lab.Username);
	}

	/// <summary>
	/// Verifies end to end that each client connects with the options of its own credential domain.
	/// </summary>
	[Fact]
	public async Task Clients_ConnectWithTheOptionsOfTheirOwnCredentialDomain()
	{
		// Arrange
		ServiceCollection services = NewServices();
		services.AddNetTillerWithDefaultDrivers(Domain("default-user", "default-pw")).UseSshLikeProtocol();
		services.AddNetTiller(Domain("lab-user", "lab-pw"), "lab").UseSshLikeProtocol();
		ServiceProvider provider = Build(services);
		DeviceTarget target = new(HOST);

		// Act
		await provider.GetRequiredService<INetTillerClient>().SendCommandAsync(target, "uname -r", cancellationToken: Ct);
		await provider.GetRequiredKeyedService<INetTillerClient>("lab").SendCommandAsync(target, "uname -r", cancellationToken: Ct);

		// Assert
		Assert.Equal("default-user", _farm.Factory.Connections[0].Username);
		Assert.Equal("default-pw", _farm.Factory.Connections[0].Password);
		Assert.Equal("lab-user", _farm.Factory.Connections[1].Username);
		Assert.Equal("lab-pw", _farm.Factory.Connections[1].Password);
	}

	/// <summary>
	/// Verifies that the keyed session factory forwards to the shared one.
	/// </summary>
	[Fact]
	public void AddNetTiller_WithKey_RegistersAKeyedSessionFactoryThatForwardsToTheSharedOne()
	{
		// Arrange
		ServiceCollection services = NewServices();
		services.AddNetTiller(Domain("lab-user"), "lab").UseSshLikeProtocol();
		ServiceProvider provider = Build(services);

		// Act
		IDeviceSessionFactory keyed = provider.GetRequiredKeyedService<IDeviceSessionFactory>("lab");

		// Assert
		Assert.Same(_farm.Factory, keyed);
	}

	/// <summary>
	/// Verifies that the lease coordinator, the driver registry, and the instruments are one instance shared by every credential domain.
	/// </summary>
	[Fact]
	public void AddNetTiller_SharesTheGateRegistryAndMetricsAcrossDomains()
	{
		// Arrange
		ServiceCollection services = NewServices();
		services.AddNetTiller(Domain("default-user")).UseSshLikeProtocol();
		services.AddNetTiller(Domain("lab-user"), "lab").UseSshLikeProtocol();
		services.AddNetTiller(Domain("prod-user"), "prod").UseSshLikeProtocol();
		ServiceProvider provider = Build(services);

		// Act
		_ = provider.GetRequiredService<INetTillerClient>();
		_ = provider.GetRequiredKeyedService<INetTillerClient>("lab");

		// Assert
		Assert.Same(provider.GetRequiredService<IDeviceLeaseCoordinator>(), provider.GetRequiredService<IDeviceLeaseCoordinator>());
		Assert.Same(provider.GetRequiredService<DeviceDriverRegistry>(), provider.GetRequiredService<DeviceDriverRegistry>());
		Assert.Equal(DeviceDriverRegistry.Default.DeviceTypes, provider.GetRequiredService<DeviceDriverRegistry>().DeviceTypes);
		Assert.Same(provider.GetRequiredService<NetTillerMetrics>(), provider.GetRequiredService<NetTillerMetrics>());
		Assert.Same(_time, provider.GetRequiredService<TimeProvider>());
	}

	/// <summary>
	/// Verifies that the system clock is registered when the application supplies none.
	/// </summary>
	[Fact]
	public void AddNetTiller_WithoutATimeProvider_RegistersTheSystemClock()
	{
		// Arrange
		ServiceCollection services = new();
		services.AddNetTiller().UseSshLikeProtocol();
		ServiceProvider provider = Build(services);

		// Act
		TimeProvider time = provider.GetRequiredService<TimeProvider>();

		// Assert
		Assert.Same(TimeProvider.System, time);
	}

	#endregion

	#region Idempotence

	/// <summary>
	/// Verifies that calling the default registration twice adds no duplicate registrations.
	/// </summary>
	[Fact]
	public void AddNetTiller_CalledTwice_DoesNotDuplicateRegistrations()
	{
		// Arrange
		ServiceCollection services = new();

		// Act
		services.AddNetTiller(Domain("first")).UseSshLikeProtocol();
		services.AddNetTiller(Domain("second")).UseSshLikeProtocol();

		// Assert
		Assert.Equal(1, Count<INetTillerClient>(services));
		Assert.Equal(1, Count<IDeviceSessionFactory>(services));
		Assert.Equal(1, Count<IDeviceLeaseCoordinator>(services));
		Assert.Equal(1, Count<DeviceDriverRegistry>(services));
		Assert.Equal(1, Count<NetTillerMetrics>(services));
		Assert.Equal(1, Count<TimeProvider>(services));
		Assert.Equal(1, services.Count(static d => d.ServiceType == typeof(IValidateOptions<NetTillerOptions>) && d.ImplementationType == typeof(NetTillerOptionsValidator)));
	}

	/// <summary>
	/// Verifies that calling a keyed registration twice adds no duplicate keyed registrations, and that the shared ones stay single across keys.
	/// </summary>
	[Fact]
	public void AddNetTiller_WithKeyCalledTwice_DoesNotDuplicateKeyedRegistrations()
	{
		// Arrange
		ServiceCollection services = new();

		// Act
		services.AddNetTiller(Domain("first"), "lab").UseSshLikeProtocol();
		services.AddNetTiller(Domain("second"), "lab").UseSshLikeProtocol();
		services.AddNetTiller(Domain("third"), "prod").UseSshLikeProtocol();

		// Assert
		Assert.Equal(1, services.Count(static d => d.IsKeyedService && d.ServiceType == typeof(INetTillerClient) && Equals(d.ServiceKey, "lab")));
		Assert.Equal(1, services.Count(static d => d.IsKeyedService && d.ServiceType == typeof(INetTillerClient) && Equals(d.ServiceKey, "prod")));
		Assert.Equal(1, Count<IDeviceLeaseCoordinator>(services));
		Assert.Equal(1, services.Count(static d => d.ServiceType == typeof(IValidateOptions<NetTillerOptions>) && d.ImplementationType == typeof(NetTillerOptionsValidator)));
		Assert.Equal(1, services.Count(static d => d.ServiceType == typeof(IValidateOptions<NetTillerOptions>) && d.ImplementationType == typeof(DriverExtensionValidator)));
		Assert.Equal(1, services.Count(static d => d.ServiceType == typeof(IValidateOptions<NetTillerOptions>) && d.ImplementationType == typeof(FeatureValidator)));
		Assert.Equal(1, services.Count(static d => d.ServiceType == typeof(IValidateOptions<NetTillerOptions>) && d.ImplementationType == typeof(AuditFailureModeValidator)));
		Assert.Equal(4, services.Count(static d => d.ServiceType == typeof(IValidateOptions<NetTillerOptions>)));
	}

	/// <summary>
	/// Verifies that both configuration callbacks of a repeated registration are applied, in order.
	/// </summary>
	[Fact]
	public void AddNetTiller_CalledTwiceForTheSameKey_AppliesBothConfigureCallbacksInOrder()
	{
		// Arrange
		ServiceCollection services = NewServices();
		services.AddNetTiller(o =>
		{
			Domain("first")(o);
			o.Port = 2200;
		}).UseSshLikeProtocol();
		services.AddNetTiller(o => o.Username = "second").UseSshLikeProtocol();
		ServiceProvider provider = Build(services);

		// Act
		NetTillerOptions options = provider.GetRequiredService<IOptions<NetTillerOptions>>().Value;

		// Assert
		Assert.Equal("second", options.Username);
		Assert.Equal(2200, options.Port);
	}

	#endregion

	#region Optional services

	/// <summary>
	/// Verifies that the client works with no logger, meter factory, parser, or credential provider registered.
	/// </summary>
	[Fact]
	public async Task AddNetTiller_WithNoOptionalServices_StillWorks()
	{
		// Arrange
		ServiceCollection services = NewServices();
		services.AddNetTillerWithDefaultDrivers(Domain("default-user")).UseSshLikeProtocol();
		ServiceProvider provider = Build(services);
		INetTillerClient client = provider.GetRequiredService<INetTillerClient>();

		// Act
		CommandResult result = await client.SendCommandAsync(new DeviceTarget(HOST), "uname -r", cancellationToken: Ct);

		// Assert
		Assert.NotNull(result);
		DeviceConnectionOptions connection = Assert.Single(_farm.Factory.Connections);
		Assert.Null(connection.OutputParser);
		Assert.Same(NullLogger.Instance, connection.Logger);
		Assert.Null(connection.MeterFactory);
		Assert.Equal("default-user", connection.Username);
	}

	/// <summary>
	/// Verifies that a registered logger factory, meter factory, parser, and credential provider are picked up.
	/// </summary>
	[Fact]
	public async Task AddNetTiller_WithOptionalServices_UsesThem()
	{
		// Arrange
		using TestMeterFactory meters = new();
		FakeParser parser = new();
		RecordingCredentialProvider provider = new(new DeviceCredentials("vault-user", "vault-pw"));
		ServiceCollection services = NewServices();
		services.AddLogging();
		services.AddSingleton<IMeterFactory>(meters);
		services.AddSingleton<ICliOutputParser>(parser);
		services.AddSingleton<IDeviceCredentialProvider>(provider);
		services.AddNetTillerWithDefaultDrivers(Domain("default-user")).UseSshLikeProtocol();
		ServiceProvider serviceProvider = Build(services);
		INetTillerClient client = serviceProvider.GetRequiredService<INetTillerClient>();

		// Act
		await client.SendCommandAsync(new DeviceTarget(HOST), "uname -r", cancellationToken: Ct);

		// Assert
		DeviceConnectionOptions connection = Assert.Single(_farm.Factory.Connections);
		Assert.Same(parser, connection.OutputParser);
		Assert.NotNull(connection.Logger);
		Assert.NotSame(NullLogger.Instance, connection.Logger);
		Assert.Same(meters, connection.MeterFactory);
		Assert.Equal("vault-user", connection.Username);
		Assert.Single(provider.Requests);
		Assert.Single(meters.Meters);
	}

	/// <summary>
	/// Verifies that a keyed client prefers the parser registered for its key and otherwise falls back to the default parser.
	/// </summary>
	[Fact]
	public async Task KeyedClient_PrefersTheKeyedParserAndFallsBackToTheDefaultOne()
	{
		// Arrange
		FakeParser defaultParser = new();
		FakeParser labParser = new();
		ServiceCollection services = NewServices();
		services.AddSingleton<ICliOutputParser>(defaultParser);
		services.AddKeyedSingleton<ICliOutputParser>("lab", labParser);
		services.AddNetTillerWithDefaultDrivers(Domain("lab-user"), "lab").UseSshLikeProtocol();
		services.AddNetTiller(Domain("prod-user"), "prod").UseSshLikeProtocol();
		ServiceProvider provider = Build(services);
		DeviceTarget target = new(HOST);

		// Act
		await provider.GetRequiredKeyedService<INetTillerClient>("lab").SendCommandAsync(target, "uname -r", cancellationToken: Ct);
		await provider.GetRequiredKeyedService<INetTillerClient>("prod").SendCommandAsync(target, "uname -r", cancellationToken: Ct);

		// Assert
		Assert.Same(labParser, _farm.Factory.Connections[0].OutputParser);
		Assert.Same(defaultParser, _farm.Factory.Connections[1].OutputParser);
	}

	/// <summary>
	/// Verifies that a keyed client never falls back to the default credential provider, so credential domains stay separate.
	/// </summary>
	[Fact]
	public async Task KeyedClient_DoesNotUseTheDefaultCredentialProvider()
	{
		// Arrange
		RecordingCredentialProvider defaultProvider = new(new DeviceCredentials("default-vault-user", "default-vault-pw"));
		RecordingCredentialProvider labProvider = new(new DeviceCredentials("lab-vault-user", "lab-vault-pw"));
		ServiceCollection services = NewServices();
		services.AddSingleton<IDeviceCredentialProvider>(defaultProvider);
		services.AddKeyedSingleton<IDeviceCredentialProvider>("lab", labProvider);
		services.AddNetTillerWithDefaultDrivers(Domain("lab-user"), "lab").UseSshLikeProtocol();
		services.AddNetTiller(Domain("prod-user"), "prod").UseSshLikeProtocol();
		ServiceProvider provider = Build(services);
		DeviceTarget target = new(HOST);

		// Act
		await provider.GetRequiredKeyedService<INetTillerClient>("lab").SendCommandAsync(target, "uname -r", cancellationToken: Ct);
		await provider.GetRequiredKeyedService<INetTillerClient>("prod").SendCommandAsync(target, "uname -r", cancellationToken: Ct);

		// Assert
		Assert.Equal("lab-vault-user", _farm.Factory.Connections[0].Username);
		Assert.Equal("prod-user", _farm.Factory.Connections[1].Username);
		Assert.Empty(defaultProvider.Requests);
		Assert.Single(labProvider.Requests);
	}

	#endregion

	#region Builder extensions

	/// <summary>
	/// Verifies that without customization the registry holds the built-in drivers: it is built from the model that <c>AddNetTiller</c> seeded, key for key as the frozen default registry is, and it is not that registry.
	/// </summary>
	[Fact]
	public void ConfigureDrivers_WithoutAnyCall_ResolvesARegistryOfTheBuiltInDrivers()
	{
		// Arrange
		ServiceCollection services = NewServices();
		services.AddNetTiller().UseSshLikeProtocol();
		ServiceProvider provider = Build(services);

		// Act
		DeviceDriverRegistry registry = provider.GetRequiredService<DeviceDriverRegistry>();

		// Assert
		Assert.NotSame(DeviceDriverRegistry.Default, registry);
		Assert.Equal(DeviceDriverRegistry.Default.DeviceTypes, registry.DeviceTypes);
		Assert.Equal(3, registry.DeviceTypes.Count);
		Assert.All((string[])["generic", "generic_termserver", "terminal_server"], key => Assert.True(registry.IsSupported(key), key));
		Assert.False(registry.IsSupported("linux"));
		Assert.False(registry.IsSupported("frr"));
		Assert.All((string[])["vyos", "vyatta_vyos", "brocade_vyos"], key => Assert.False(registry.IsSupported(key), key));
		Assert.All((string[])["cisco_ios", "cisco_xe", "cisco_ioswlc", "cisco_xr", "cisco_nxos", "cisco_asa"], key => Assert.False(registry.IsSupported(key), key));
	}

	/// <summary>
	/// Verifies that a container with <c>AddNetTiller</c> alone holds no Linux driver: a command to a <c>linux</c> device is refused as an unsupported device type before anything connects, and a transfer of a file to one is refused the same way before the
	/// scripted farm is asked for a connection.
	/// </summary>
	/// <returns>A task that completes when the test has run.</returns>
	[Fact]
	public async Task AddNetTiller_WithoutTheLinuxDriver_RefusesACommandAndAFileTransferToALinuxDevice()
	{
		// Arrange
		ServiceCollection services = NewServices();
		services.AddNetTiller(Domain("default-user")).UseSshLikeProtocol();
		ServiceProvider provider = Build(services);
		INetTillerClient client = provider.GetRequiredService<INetTillerClient>();
		DeviceTarget target = new(HOST, DeviceType: "linux");
		FileTransferRequest upload = new() { Direction = FileTransferDirection.Put, RemotePath = "/var/tmp/backup.tgz", Content = Encoding.ASCII.GetBytes("archive bytes") };

		// Act
		DeviceUnsupportedException command = await Assert.ThrowsAsync<DeviceUnsupportedException>(() => client.SendCommandAsync(target, "uname -r", cancellationToken: Ct));
		DeviceUnsupportedException transfer = await Assert.ThrowsAsync<DeviceUnsupportedException>(() => client.TransferFileAsync(target, upload, Ct));

		// Assert
		Assert.Equal("Unsupported device type 'linux'. See DeviceDriverRegistry.DeviceTypes for the supported device types. Drivers beyond the generic one are registered with ConfigureDrivers, with the Add...Driver verbs or with AddDefaultDrivers. AddDefaultDrivers does not add the experimental drivers, which have Add verbs of their own.", command.Message);
		Assert.Equal(command.Message, transfer.Message);
		Assert.Empty(_farm.Factory.Connections);
	}

	/// <summary>
	/// Verifies that the verb of the Linux package puts the driver into the container, and with it the device type <c>linux</c> and the command set of its file transfer: the command that was refused without the driver reaches the device.
	/// </summary>
	/// <returns>A task that completes when the test has run.</returns>
	[Fact]
	public async Task AddLinuxDriver_OnTheDriversScope_MakesTheLinuxDeviceTypeAndItsCommandSetAvailable()
	{
		// Arrange
		ServiceCollection services = NewServices();
		services.AddNetTiller(Domain("default-user")).UseSshLikeProtocol().ConfigureDrivers(static drivers => drivers.AddLinuxDriver());
		ServiceProvider provider = Build(services);

		// Act
		CommandResult result = await provider.GetRequiredService<INetTillerClient>().SendCommandAsync(new DeviceTarget(HOST, DeviceType: "linux"), "uname -r", cancellationToken: Ct);
		DeviceDriverRegistry registry = provider.GetRequiredService<DeviceDriverRegistry>();

		// Assert
		Assert.NotNull(result);
		Assert.Equal("linux", Assert.Single(_farm.Factory.Connections).DeviceType);
		Assert.Equal(4, registry.DeviceTypes.Count);
		Assert.True(registry.IsSupported("linux"));
		Assert.True(registry.TryGetFileTransferCommandSet("linux", out _));
		Assert.False(DeviceDriverRegistry.Default.IsSupported("linux"));
		Assert.False(registry.IsSupported("frr"));
	}

	/// <summary>
	/// Verifies that a container with <c>AddNetTiller</c> alone holds no FRR driver: a command to a <c>frr</c> device is refused as an unsupported device type before anything connects.
	/// </summary>
	/// <returns>A task that completes when the test has run.</returns>
	[Fact]
	public async Task AddNetTiller_WithoutTheFrrDriver_RefusesACommandToAFrrDevice()
	{
		// Arrange
		ServiceCollection services = NewServices();
		services.AddNetTiller(Domain("default-user")).UseSshLikeProtocol();
		ServiceProvider provider = Build(services);
		INetTillerClient client = provider.GetRequiredService<INetTillerClient>();
		DeviceTarget target = new(HOST, DeviceType: "frr");

		// Act
		DeviceUnsupportedException command = await Assert.ThrowsAsync<DeviceUnsupportedException>(() => client.SendCommandAsync(target, "show version", cancellationToken: Ct));

		// Assert
		Assert.Equal("Unsupported device type 'frr'. See DeviceDriverRegistry.DeviceTypes for the supported device types. Drivers beyond the generic one are registered with ConfigureDrivers, with the Add...Driver verbs or with AddDefaultDrivers. AddDefaultDrivers does not add the experimental drivers, which have Add verbs of their own.", command.Message);
		Assert.Empty(_farm.Factory.Connections);
	}

	/// <summary>
	/// Verifies that the verb of the Frr package puts the driver into the container, and with it the device type <c>frr</c>: the command that was refused without the driver reaches the scripted device, which answers it, and the driver adds no command set for file
	/// transfer.
	/// </summary>
	/// <returns>A task that completes when the test has run.</returns>
	[Fact]
	public async Task AddFrrDriver_OnTheDriversScope_MakesTheFrrDeviceTypeAvailable()
	{
		// Arrange
		_farm.ConfigureFrr = static device => device.ShowOutputs["show version"] = ["FRRouting 10.7.1_git (n1) on Linux(6.8.0)."];
		ServiceCollection services = NewServices();
		services.AddNetTiller(Domain("default-user")).UseSshLikeProtocol().ConfigureDrivers(static drivers => drivers.AddFrrDriver());
		ServiceProvider provider = Build(services);

		// Act
		CommandResult result = await provider.GetRequiredService<INetTillerClient>().SendCommandAsync(new DeviceTarget(HOST, DeviceType: "frr"), "show version", cancellationToken: Ct);
		DeviceDriverRegistry registry = provider.GetRequiredService<DeviceDriverRegistry>();

		// Assert
		Assert.Contains("FRRouting 10.7.1_git", result.Output, StringComparison.Ordinal);
		Assert.Equal("frr", Assert.Single(_farm.Factory.Connections).DeviceType);
		Assert.Equal(4, registry.DeviceTypes.Count);
		Assert.True(registry.IsSupported("frr"));
		Assert.False(registry.IsSupported("linux"));
		Assert.False(registry.TryGetFileTransferCommandSet("frr", out _));
		Assert.False(DeviceDriverRegistry.Default.IsSupported("frr"));
	}

	/// <summary>
	/// Verifies that a container with <c>AddNetTiller</c> alone holds no VyOS driver: a command to a <c>vyos</c> device, and to a device of each of its two aliases, is refused as an unsupported device type before anything connects.
	/// </summary>
	/// <param name="deviceType">The device type.</param>
	/// <returns>A task that completes when the test has run.</returns>
	[Theory]
	[InlineData("vyos")]
	[InlineData("vyatta_vyos")]
	[InlineData("brocade_vyos")]
	public async Task AddNetTiller_WithoutTheVyosDriver_RefusesACommandToAVyosDevice(string deviceType)
	{
		// Arrange
		ServiceCollection services = NewServices();
		services.AddNetTiller(Domain("default-user")).UseSshLikeProtocol();
		ServiceProvider provider = Build(services);
		INetTillerClient client = provider.GetRequiredService<INetTillerClient>();
		DeviceTarget target = new(HOST, DeviceType: deviceType);

		// Act
		DeviceUnsupportedException command = await Assert.ThrowsAsync<DeviceUnsupportedException>(() => client.SendCommandAsync(target, "show version", cancellationToken: Ct));

		// Assert
		Assert.Equal($"Unsupported device type '{deviceType}'. See DeviceDriverRegistry.DeviceTypes for the supported device types. Drivers beyond the generic one are registered with ConfigureDrivers, with the Add...Driver verbs or with AddDefaultDrivers. AddDefaultDrivers does not add the experimental drivers, which have Add verbs of their own.", command.Message);
		Assert.Empty(_farm.Factory.Connections);
	}

	/// <summary>
	/// Verifies that the verb of the Vyos package puts the driver into the container, and with it the device types <c>vyos</c>, <c>vyatta_vyos</c> and <c>brocade_vyos</c>: the command that was refused without the driver reaches the scripted device, which answers it,
	/// and the driver adds no command set for file transfer.
	/// </summary>
	/// <param name="deviceType">The device type.</param>
	/// <returns>A task that completes when the test has run.</returns>
	[Theory]
	[InlineData("vyos")]
	[InlineData("vyatta_vyos")]
	[InlineData("brocade_vyos")]
	public async Task AddVyosDriver_OnTheDriversScope_MakesTheThreeVyosDeviceTypesAvailable(string deviceType)
	{
		// Arrange
		_farm.ConfigureVyos = static device => device.ShowOutputs["show version"] = ["Version:          VyOS 2026.03"];
		ServiceCollection services = NewServices();
		services.AddNetTiller(Domain("default-user")).UseSshLikeProtocol().ConfigureDrivers(static drivers => drivers.AddVyosDriver());
		ServiceProvider provider = Build(services);

		// Act
		CommandResult result = await provider.GetRequiredService<INetTillerClient>().SendCommandAsync(new DeviceTarget(HOST, DeviceType: deviceType), "show version", cancellationToken: Ct);
		DeviceDriverRegistry registry = provider.GetRequiredService<DeviceDriverRegistry>();

		// Assert
		Assert.Contains("VyOS 2026.03", result.Output, StringComparison.Ordinal);
		Assert.Equal(deviceType, Assert.Single(_farm.Factory.Connections).DeviceType);
		Assert.Single(_farm.VyosDevices);
		Assert.Equal(6, registry.DeviceTypes.Count);
		Assert.All((string[])["vyos", "vyatta_vyos", "brocade_vyos"], key => Assert.True(registry.IsSupported(key), key));
		Assert.False(registry.IsSupported("linux"));
		Assert.False(registry.TryGetFileTransferCommandSet("vyos", out _));
		Assert.All((string[])["vyos", "vyatta_vyos", "brocade_vyos"], static key => Assert.False(DeviceDriverRegistry.Default.IsSupported(key), key));
	}

	/// <summary>
	/// Verifies that ConfigureDrivers adds a device type on a copy of the built-in set and leaves the shared default untouched.
	/// </summary>
	[Fact]
	public void ConfigureDrivers_AddsADeviceTypeWithoutChangingTheDefaultRegistry()
	{
		// Arrange
		ServiceCollection services = NewServices();
		services.AddNetTiller().UseSshLikeProtocol().ConfigureDrivers(static drivers => drivers.AddDriver("custom_linux", static () => new TerminalServerDriver()));
		ServiceProvider provider = Build(services);

		// Act
		DeviceDriverRegistry registry = provider.GetRequiredService<DeviceDriverRegistry>();

		// Assert
		Assert.NotSame(DeviceDriverRegistry.Default, registry);
		Assert.True(registry.IsSupported("custom_linux"));
		Assert.False(registry.IsSupported("custom_linux_ssh"));
		Assert.True(registry.IsSupported("generic"));
		Assert.False(DeviceDriverRegistry.Default.IsSupported("custom_linux"));
	}

	/// <summary>
	/// Verifies that customizations from every builder, keyed or not, apply to the one shared registry, in registration order.
	/// </summary>
	[Fact]
	public void ConfigureDrivers_FromSeveralBuilders_AppliesToTheSharedRegistryInOrder()
	{
		// Arrange
		ServiceCollection services = NewServices();
		services.AddNetTillerWithDefaultDrivers().UseSshLikeProtocol().ConfigureDrivers(static drivers => drivers.AddDriver("shared_type", static () => new TerminalServerDriver()));
		services.AddNetTiller(serviceKey: "lab").UseSshLikeProtocol().ConfigureDrivers(static drivers =>
		{
			drivers.RemoveDriver("shared_type");
			drivers.AddDriver("lab_type", static () => new TerminalServerDriver());
		});
		ServiceProvider provider = Build(services);

		// Act
		DeviceDriverRegistry registry = provider.GetRequiredService<DeviceDriverRegistry>();

		// Assert
		Assert.False(registry.IsSupported("shared_type"));
		Assert.True(registry.IsSupported("lab_type"));
	}

	/// <summary>
	/// Verifies that a custom device type is usable through the client end to end.
	/// </summary>
	[Fact]
	public async Task ConfigureDrivers_CustomDeviceType_IsUsableThroughTheClient()
	{
		// Arrange
		ServiceCollection services = NewServices();
		services.AddNetTillerWithDefaultDrivers(Domain("default-user")).UseSshLikeProtocol().ConfigureDrivers(static drivers => drivers.AddDriver("custom_linux", static () => AllDrivers.Registry.Resolve("linux")));
		ServiceProvider provider = Build(services);

		// Act
		CommandResult result = await provider.GetRequiredService<INetTillerClient>().SendCommandAsync(new DeviceTarget(HOST, DeviceType: "custom_linux"), "uname -r", cancellationToken: Ct);

		// Assert
		Assert.NotNull(result);
		Assert.Equal("custom_linux", _farm.Factory.Connections[0].DeviceType);
	}

	/// <summary>
	/// Verifies that a registry registered by the application before AddNetTiller is kept and the customizations are ignored.
	/// </summary>
	[Fact]
	public void ConfigureDrivers_WithAPreRegisteredRegistry_KeepsTheApplicationsRegistry()
	{
		// Arrange
		DeviceDriverRegistry own = DeviceDriverRegistry.CreateEmptyBuilder().Add("only_type", static () => new TerminalServerDriver()).Build();
		ServiceCollection services = NewServices();
		services.AddSingleton(own);
		services.AddNetTiller().UseSshLikeProtocol().ConfigureDrivers(static drivers => drivers.AddDriver("ignored_type", static () => new TerminalServerDriver()));
		ServiceProvider provider = Build(services);

		// Act
		DeviceDriverRegistry registry = provider.GetRequiredService<DeviceDriverRegistry>();

		// Assert
		Assert.Same(own, registry);
		Assert.False(registry.IsSupported("ignored_type"));
	}

	/// <summary>
	/// Verifies that UseOutputParser registers the parser as a singleton, replaces an earlier registration, and returns the builder.
	/// </summary>
	[Fact]
	public void UseOutputParser_ReplacesAnEarlierParserAndReturnsTheBuilder()
	{
		// Arrange
		ServiceCollection services = NewServices();
		services.AddSingleton<ICliOutputParser>(new FakeParser());
		INetTillerBuilder builder = services.AddNetTillerWithDefaultDrivers().UseSshLikeProtocol();

		// Act
		INetTillerBuilder returned = builder.UseOutputParser<OtherParser>();
		ServiceProvider provider = Build(services);

		// Assert
		Assert.Same(builder, returned);
		ICliOutputParser parser = provider.GetRequiredService<ICliOutputParser>();
		Assert.IsType<OtherParser>(parser);
		Assert.Same(parser, provider.GetRequiredService<ICliOutputParser>());
		Assert.Equal(1, Count<ICliOutputParser>(services));
	}

	/// <summary>
	/// Verifies that a keyed UseOutputParser registers for its own key only.
	/// </summary>
	[Fact]
	public void UseOutputParser_OnAKeyedBuilder_RegistersForThatKeyOnly()
	{
		// Arrange
		ServiceCollection services = NewServices();
		services.AddNetTillerWithDefaultDrivers(serviceKey: "lab").UseSshLikeProtocol().UseOutputParser<OtherParser>();
		ServiceProvider provider = Build(services);

		// Act & Assert
		Assert.IsType<OtherParser>(provider.GetRequiredKeyedService<ICliOutputParser>("lab"));
		Assert.Null(provider.GetService<ICliOutputParser>());
	}

	/// <summary>
	/// Verifies that UseCredentialProvider registers a singleton provider for the credential domain and replaces an earlier one.
	/// </summary>
	[Fact]
	public void UseCredentialProvider_ReplacesAnEarlierProviderPerDomain()
	{
		// Arrange
		ServiceCollection services = NewServices();
		services.AddSingleton<IDeviceCredentialProvider>(new RecordingCredentialProvider(null));
		services.AddNetTillerWithDefaultDrivers().UseSshLikeProtocol().UseCredentialProvider<StaticCredentialProvider>();
		services.AddNetTiller(serviceKey: "lab").UseSshLikeProtocol().UseCredentialProvider<StaticCredentialProvider>();
		ServiceProvider provider = Build(services);

		// Act
		IDeviceCredentialProvider defaultProvider = provider.GetRequiredService<IDeviceCredentialProvider>();
		IDeviceCredentialProvider labProvider = provider.GetRequiredKeyedService<IDeviceCredentialProvider>("lab");

		// Assert
		Assert.IsType<StaticCredentialProvider>(defaultProvider);
		Assert.IsType<StaticCredentialProvider>(labProvider);
		Assert.NotSame(defaultProvider, labProvider);
		Assert.Equal(1, Count<IDeviceCredentialProvider>(services));
	}

	/// <summary>
	/// Verifies that the credential provider registered with UseCredentialProvider supplies the credentials.
	/// </summary>
	[Fact]
	public async Task UseCredentialProvider_SuppliesTheCredentialsOfTheClient()
	{
		// Arrange
		ServiceCollection services = NewServices();
		services.AddNetTillerWithDefaultDrivers(Domain("options-user")).UseSshLikeProtocol().UseCredentialProvider<StaticCredentialProvider>();
		ServiceProvider provider = Build(services);

		// Act
		await provider.GetRequiredService<INetTillerClient>().SendCommandAsync(new DeviceTarget(HOST), "uname -r", cancellationToken: Ct);

		// Assert
		Assert.Equal("static-user", _farm.Factory.Connections[0].Username);
	}

	#endregion

	#region Argument validation

	/// <summary>
	/// Verifies argument validation of the registration and builder extensions.
	/// </summary>
	[Fact]
	public void Extensions_WithInvalidArguments_Throw()
	{
		// Arrange
		ServiceCollection services = new();
		INetTillerBuilder builder = services.AddNetTillerWithDefaultDrivers().UseSshLikeProtocol();

		// Act & Assert
		Assert.Throws<ArgumentNullException>(() => CoreNetTillerServiceCollectionExtensions.AddNetTiller(null!).UseSshLikeProtocol());
		Assert.Throws<ArgumentNullException>(() => CoreNetTillerServiceCollectionExtensions.AddNetTiller(null!, "NetTiller").UseSshLikeProtocol());
		Assert.Throws<ArgumentException>(() => services.AddNetTiller(" ").UseSshLikeProtocol());
		Assert.Throws<ArgumentNullException>(() => NetTillerBuilderExtensions.ConfigureDrivers(null!, static _ => { }));
		Assert.Throws<ArgumentNullException>(() => builder.ConfigureDrivers(null!));
		Assert.Throws<ArgumentNullException>(() => NetTillerBuilderExtensions.UseOutputParser<FakeParser>(null!));
		Assert.Throws<ArgumentNullException>(() => NetTillerBuilderExtensions.UseCredentialProvider<StaticCredentialProvider>(null!));
	}

	#endregion

	#region Options validation

	/// <summary>
	/// Verifies that the validator is registered exactly once and rejects invalid options when they are first read.
	/// </summary>
	[Fact]
	public void AddNetTiller_WithInvalidOptions_FailsWhenTheClientIsResolved()
	{
		// Arrange
		ServiceCollection services = NewServices();
		services.AddNetTiller(o => o.Port = 0).UseSshLikeProtocol();
		ServiceProvider provider = Build(services);

		// Act
		OptionsValidationException exception = Assert.Throws<OptionsValidationException>(provider.GetRequiredService<INetTillerClient>);

		// Assert
		Assert.Single(provider.GetServices<IValidateOptions<NetTillerOptions>>().OfType<NetTillerOptionsValidator>());
		Assert.Contains("Port", Assert.Single(exception.Failures), StringComparison.Ordinal);
	}

	/// <summary>
	/// Verifies that the failure of a keyed domain names the key.
	/// </summary>
	[Fact]
	public void AddNetTiller_WithKeyAndInvalidOptions_NamesTheKeyInTheFailure()
	{
		// Arrange
		ServiceCollection services = NewServices();
		services.AddNetTiller(o => o.MaxConcurrentSessionsPerDevice = 0, "lab").UseSshLikeProtocol();
		ServiceProvider provider = Build(services);

		// Act
		OptionsValidationException exception = Assert.Throws<OptionsValidationException>(() => provider.GetRequiredKeyedService<INetTillerClient>("lab"));

		// Assert
		Assert.StartsWith("[lab] ", Assert.Single(exception.Failures), StringComparison.Ordinal);
	}

	#endregion

	#region Configuration binding

	/// <summary>
	/// Verifies that the section overload binds every kind of option of the core: scalars, time spans and the pattern list.
	/// </summary>
	[Fact]
	public void AddNetTiller_WithSectionName_BindsTheOptionsFromConfiguration()
	{
		// Arrange
		ServiceCollection services = NewServices();
		services.AddSingleton(Config(
			("NetTiller:Host", HOST),
			("NetTiller:Port", "2222"),
			("NetTiller:DeviceType", "linux"),
			("NetTiller:Username", "netops"),
			("NetTiller:Password", "pw"),
			("NetTiller:ConnectionTimeout", "00:00:12"),
			("NetTiller:SessionCloseTimeout", "00:00:20"),
			("NetTiller:MaxConcurrentSessionsPerDevice", "3"),
			("NetTiller:SessionAcquireTimeout", "00:00:07"),
			("NetTiller:SecretLinePatterns:0", @"^\s*snmp-server community \S+")));
		services.AddNetTiller("NetTiller").UseSshLikeProtocol();
		ServiceProvider provider = Build(services);

		// Act
		NetTillerOptions options = provider.GetRequiredService<IOptions<NetTillerOptions>>().Value;

		// Assert
		Assert.Equal(HOST, options.Host);
		Assert.Equal(2222, options.Port);
		Assert.Equal("linux", options.DeviceType);
		Assert.Equal("netops", options.Username);
		Assert.Equal(TimeSpan.FromSeconds(12), options.ConnectionTimeout);
		Assert.Equal(TimeSpan.FromSeconds(20), options.SessionCloseTimeout);
		Assert.Equal(3, options.MaxConcurrentSessionsPerDevice);
		Assert.Equal(TimeSpan.FromSeconds(7), options.SessionAcquireTimeout);
		Assert.Equal([@"^\s*snmp-server community \S+"], options.SecretLinePatterns);
	}

	/// <summary>
	/// Verifies that a keyed section registration binds into the named options and stays separate from the default ones.
	/// </summary>
	[Fact]
	public async Task AddNetTiller_WithSectionNameAndKey_BindsTheNamedOptionsAndConnectsWithThem()
	{
		// Arrange
		ServiceCollection services = NewServices();
		services.AddSingleton(Config(
			("NetTiller:Username", "default-user"),
			("NetTiller:Password", "default-pw"),
			("NetTiller:DeviceType", "linux"),
			("NetTiller:Lab:Username", "lab-user"),
			("NetTiller:Lab:Password", "lab-pw"),
			("NetTiller:Lab:DeviceType", "linux"),
			("NetTiller:Lab:Port", "22")));
		services.AddNetTillerWithDefaultDrivers("NetTiller").UseSshLikeProtocol();
		services.AddNetTiller("NetTiller:Lab", "lab").UseSshLikeProtocol();
		ServiceProvider provider = Build(services);

		// Act
		await provider.GetRequiredKeyedService<INetTillerClient>("lab").SendCommandAsync(new DeviceTarget(HOST), "uname -r", cancellationToken: Ct);
		NetTillerOptions defaults = provider.GetRequiredService<IOptions<NetTillerOptions>>().Value;

		// Assert
		Assert.Equal("lab-user", _farm.Factory.Connections[0].Username);
		Assert.Equal("lab-pw", _farm.Factory.Connections[0].Password);
		Assert.Equal("default-user", defaults.Username);
	}

	#endregion

	#region ValidateOnStart

	/// <summary>
	/// Verifies that the start-up validator can also be run directly, without any host.
	/// </summary>
	[Fact]
	public void AddNetTiller_WithValidateOnStart_ExposesAStartupValidator()
	{
		// Arrange
		ServiceCollection services = NewServices();
		services.AddSingleton(Config(("NetTiller:Port", "0")));
		services.AddNetTiller("NetTiller", validateOptionsOnStart: true).UseSshLikeProtocol();
		ServiceProvider provider = Build(services);

		// Act & Assert
		IStartupValidator validator = provider.GetRequiredService<IStartupValidator>();
		Assert.Throws<OptionsValidationException>(validator.Validate);
	}

	/// <summary>
	/// Verifies that invalid options fail the start of a Generic Host when start-up validation is requested, listing every problem.
	/// </summary>
	[Fact]
	public async Task AddNetTiller_WithValidateOnStartAndInvalidConfiguration_FailsHostStart()
	{
		// Arrange
		using IHost host = HostWith(
			static services => services.AddNetTiller("NetTiller", validateOptionsOnStart: true).UseSshLikeProtocol(),
			("NetTiller:Port", "0"),
			("NetTiller:MaxConcurrentSessionsPerDevice", "0")).Build();

		// Act
		OptionsValidationException exception = await Assert.ThrowsAsync<OptionsValidationException>(() => host.StartAsync(Ct));

		// Assert
		Assert.Equal(2, exception.Failures.Count());
	}

	/// <summary>
	/// Verifies that the keyed variant fails host start too, and names the key.
	/// </summary>
	[Fact]
	public async Task AddNetTiller_WithKeyAndValidateOnStartAndInvalidConfiguration_FailsHostStartNamingTheKey()
	{
		// Arrange
		using IHost host = HostWith(
			static services => services.AddNetTiller("NetTiller:Lab", "lab", validateOptionsOnStart: true).UseSshLikeProtocol(),
			("NetTiller:Lab:Port", "70000")).Build();

		// Act
		OptionsValidationException exception = await Assert.ThrowsAsync<OptionsValidationException>(() => host.StartAsync(Ct));

		// Assert
		Assert.StartsWith("[lab] ", Assert.Single(exception.Failures), StringComparison.Ordinal);
	}

	/// <summary>
	/// Verifies that valid options let the host start and stop.
	/// </summary>
	[Fact]
	public async Task AddNetTiller_WithValidateOnStartAndValidConfiguration_StartsTheHost()
	{
		// Arrange
		using IHost host = HostWith(
			static services => services.AddNetTiller("NetTiller", validateOptionsOnStart: true).UseSshLikeProtocol(),
			("NetTiller:Port", "2222"),
			("NetTiller:HostKeyVerification", "AcceptAny")).Build();

		// Act
		await host.StartAsync(Ct);
		INetTillerClient client = host.Services.GetRequiredService<INetTillerClient>();
		await host.StopAsync(Ct);

		// Assert
		Assert.NotNull(client);
	}

	/// <summary>
	/// Verifies that without start-up validation the host starts and the error surfaces when the options are first used.
	/// </summary>
	[Fact]
	public async Task AddNetTiller_WithoutValidateOnStart_StartsTheHostAndFailsOnFirstUse()
	{
		// Arrange
		using IHost host = HostWith(
			static services => services.AddNetTiller("NetTiller").UseSshLikeProtocol(),
			("NetTiller:Port", "0")).Build();

		// Act
		await host.StartAsync(Ct);

		// Assert
		Assert.Throws<OptionsValidationException>(host.Services.GetRequiredService<INetTillerClient>);
		await host.StopAsync(Ct);
	}

	#endregion

	#region Configuration retrieval

	/// <summary>
	/// Verifies end to end that a snapshot is redacted according to the options of the credential domain of the client that read it: the default domain
	/// masks, and a keyed domain that turned redaction off returns the text as the device printed it, with the same hash.
	/// </summary>
	[Fact]
	public async Task GetConfigAsync_RedactsAccordingToTheOptionsOfTheClientsCredentialDomain()
	{
		// Arrange
		_farm.ConfigureLinux = static shell => shell.Outputs["cat /etc/app.conf"] = ["mode = fast", "monitoring-token abc123def"];
		ServiceCollection services = NewServices();
		services.AddNetTillerWithDefaultDrivers(o =>
		{
			Domain("default-user")(o);
			o.SecretLinePatterns.Add(@"^monitoring-token\s+(?<secret>\S+)");
		}).UseSshLikeProtocol();
		services.AddNetTiller(
			o =>
			{
				Domain("lab-user")(o);
				o.RedactConfigSecrets = false;
				o.SecretLinePatterns.Add(@"^monitoring-token\s+(?<secret>\S+)");
			},
			"lab").UseSshLikeProtocol();
		ServiceProvider provider = Build(services);
		DeviceTarget target = new(HOST);
		ConfigRetrievalOptions retrieval = new() { Command = "cat /etc/app.conf" };

		// Act
		ConfigSnapshot masked = await provider.GetRequiredService<INetTillerClient>().GetConfigAsync(target, ConfigSource.Running, retrieval, Ct);
		ConfigSnapshot raw = await provider.GetRequiredKeyedService<INetTillerClient>("lab").GetConfigAsync(target, ConfigSource.Running, retrieval, Ct);

		// Assert
		Assert.True(masked.IsRedacted);
		Assert.DoesNotContain("abc123def", masked.Text, StringComparison.Ordinal);
		Assert.Contains("mode = fast", masked.Text, StringComparison.Ordinal);
		Assert.False(raw.IsRedacted);
		Assert.Contains("monitoring-token abc123def", raw.Text, StringComparison.Ordinal);
		Assert.Equal(raw.Sha256, masked.Sha256);
	}

	#endregion

	[SuppressMessage("Performance", "CA1812:Avoid uninstantiated internal classes", Justification = "Instantiated by the dependency injection container under test.")]
	private sealed class OtherParser : ICliOutputParser
	{
		public ParseOutcome TryParse(string platform, string command, string rawOutput, string? hostname = null, string? templateName = null, CancellationToken cancellationToken = default) =>
			new(ParseStatus.TemplateNotFound, []);
	}

	private sealed class FakeParser : ICliOutputParser
	{
		public ParseOutcome TryParse(string platform, string command, string rawOutput, string? hostname = null, string? templateName = null, CancellationToken cancellationToken = default) =>
			new(ParseStatus.TemplateNotFound, []);
	}

	[SuppressMessage("Performance", "CA1812:Avoid uninstantiated internal classes", Justification = "Instantiated by the dependency injection container under test.")]
	private sealed class StaticCredentialProvider : IDeviceCredentialProvider
	{
		public ValueTask<DeviceCredentials?> GetCredentialsAsync(DeviceTarget target, CancellationToken cancellationToken = default) =>
			ValueTask.FromResult<DeviceCredentials?>(new DeviceCredentials("static-user", "static-pw"));
	}
}
