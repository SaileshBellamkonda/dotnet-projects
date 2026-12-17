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
public sealed partial class CoreNetTillerServiceCollectionExtensionsTests : IDisposable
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
