// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Core;

/// <summary>
/// Pins the whole set of registrations that <c>AddNetTiller</c> makes, so that a change of what the call registers, by the default groups or by anything else, is a deliberate change of this test.
/// </summary>
/// <remarks>
/// <para>
/// The sets are compared as multisets of lifetime, service type, service key and implementation kind (see <see cref="RegistrationSet"/>). The latch of the default groups is an internal registration of its own, and one test
/// asserts it by name; the pinned sets leave it out, because it is not a service of NetTiller.
/// </para>
/// <para>
/// The default groups record themselves in the feature log, so every set holds the log, the validator that fails the options while the log holds a problem, the start check of a host and the registry of the configuration rules;
/// a collection whose defaults record nothing would not hold them. The rest of every set is the set of a plain <c>AddNetTiller</c> without the machinery of the log, which <see cref="QuietDefaultsTests"/> keeps equal to what the quiet helper registers,
/// so the pins below are those registrations plus that machinery and nothing else.
/// </para>
/// </remarks>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class CoreRegistrationSetTests
{
	private const string SERVICE_KEY = "lab";

	private const string DEVICE = "device.example.com";

	private static readonly DateTimeOffset _hostClockStart = new(2031, 5, 17, 9, 30, 0, TimeSpan.Zero);

	/// <summary>The registrations of <c>AddNetTiller()</c> on an empty collection, sorted by <see cref="RegistrationSet.Of"/>.</summary>
	private static readonly string[] _defaultDomain =
	[
		"Scoped Microsoft.Extensions.Options.IOptionsSnapshot`1[TOptions] => type Microsoft.Extensions.Options.OptionsManager`1[TOptions]",
		"Singleton GoldBull.NetTiller.Core.Configuration.ConfigNormalizer => factory",
		"Singleton GoldBull.NetTiller.Core.Configuration.ConfigRuleRegistry => instance GoldBull.NetTiller.Core.Configuration.ConfigRuleRegistry",
		"Singleton GoldBull.NetTiller.Core.Connections.BuiltInSessionFactoryFlag => type GoldBull.NetTiller.Core.Connections.BuiltInSessionFactoryFlag",
		"Singleton GoldBull.NetTiller.Core.Connections.IConnectRetryPolicy => factory",
		"Singleton GoldBull.NetTiller.Core.Connections.IDeviceEndpointResolver => factory",
		"Singleton GoldBull.NetTiller.Core.Connections.IDeviceLeaseCoordinator => factory",
		"Singleton GoldBull.NetTiller.Core.Detection.IDeviceTypeDetector => factory",
		"Singleton GoldBull.NetTiller.Core.Drivers.DeviceDriverRegistry => factory",
		"Singleton GoldBull.NetTiller.Core.Exceptions.FailureClassifierChain => factory",
		"Singleton GoldBull.NetTiller.Core.Features.DriverModel => instance GoldBull.NetTiller.Core.Features.DriverModel",
		"Singleton GoldBull.NetTiller.Core.Features.FeatureCatalog => factory",
		"Singleton GoldBull.NetTiller.Core.Features.FeatureLog => instance GoldBull.NetTiller.Core.Features.FeatureLog",
		"Singleton GoldBull.NetTiller.Core.FleetRunner => factory",
		"Singleton GoldBull.NetTiller.Core.Governance.AuditSequence => type GoldBull.NetTiller.Core.Governance.AuditSequence",
		"Singleton GoldBull.NetTiller.Core.Health.NetTillerHealth => factory",
		"Singleton GoldBull.NetTiller.Core.INetTillerClient => factory",
		"Singleton GoldBull.NetTiller.Core.INetTillerDeviceClient => factory",
		"Singleton GoldBull.NetTiller.Core.NetTillerMetrics => factory",
		"Singleton GoldBull.NetTiller.Core.Parsing.StructuredOutputParserChain => factory",
		"Singleton GoldBull.NetTiller.Core.Sessions.IDeviceSessionFactory => factory",
		"Singleton GoldBull.NetTiller.Core.State.InventorySourceRegistry => factory",
		"Singleton GoldBull.NetTiller.Core.State.StateSourceRegistry => factory",
		"Singleton GoldBull.NetTiller.Core.Telemetry.NetTillerTelemetry => factory",
		"Singleton Microsoft.Extensions.Options.IOptionsMonitorCache`1[TOptions] => type Microsoft.Extensions.Options.OptionsCache`1[TOptions]",
		"Singleton Microsoft.Extensions.Options.IOptionsMonitor`1[TOptions] => type Microsoft.Extensions.Options.OptionsMonitor`1[TOptions]",
		"Singleton Microsoft.Extensions.Options.IOptions`1[TOptions] => type Microsoft.Extensions.Options.UnnamedOptionsManager`1[TOptions]",
		"Singleton Microsoft.Extensions.Options.IValidateOptions`1[GoldBull.NetTiller.Core.Features.FeatureStartupOptions] => factory",
		"Singleton Microsoft.Extensions.Options.IValidateOptions`1[GoldBull.NetTiller.Core.Features.FeatureValidationOptions] => type GoldBull.NetTiller.Core.Features.FeatureValidator",
		"Singleton Microsoft.Extensions.Options.IValidateOptions`1[GoldBull.NetTiller.Core.NetTillerOptions] => type GoldBull.NetTiller.Core.Drivers.DriverExtensionValidator",
		"Singleton Microsoft.Extensions.Options.IValidateOptions`1[GoldBull.NetTiller.Core.NetTillerOptions] => type GoldBull.NetTiller.Core.Features.FeatureValidator",
		"Singleton Microsoft.Extensions.Options.IValidateOptions`1[GoldBull.NetTiller.Core.NetTillerOptions] => type GoldBull.NetTiller.Core.Governance.AuditFailureModeValidator",
		"Singleton Microsoft.Extensions.Options.IValidateOptions`1[GoldBull.NetTiller.Core.NetTillerOptions] => type GoldBull.NetTiller.Core.NetTillerOptionsValidator",
		"Singleton System.TimeProvider => instance System.TimeProvider+SystemTimeProvider",
		"Transient Microsoft.Extensions.Options.IConfigureOptions`1[Microsoft.Extensions.Options.StartupValidatorOptions] => factory",
		"Transient Microsoft.Extensions.Options.IConfigureOptions`1[Microsoft.Extensions.Options.StartupValidatorOptions] => factory",
		"Transient Microsoft.Extensions.Options.IOptionsFactory`1[TOptions] => type Microsoft.Extensions.Options.OptionsFactory`1[TOptions]",
		"Transient Microsoft.Extensions.Options.IStartupValidator => type Microsoft.Extensions.Options.StartupValidator",
	];

	/// <summary>The registrations of <c>AddNetTiller</c> with a service key on an empty collection.</summary>
	private static readonly string[] _keyedDomain =
	[
		"Scoped Microsoft.Extensions.Options.IOptionsSnapshot`1[TOptions] => type Microsoft.Extensions.Options.OptionsManager`1[TOptions]",
		"Singleton GoldBull.NetTiller.Core.Configuration.ConfigNormalizer => factory",
		"Singleton GoldBull.NetTiller.Core.Configuration.ConfigRuleRegistry => instance GoldBull.NetTiller.Core.Configuration.ConfigRuleRegistry",
		"Singleton GoldBull.NetTiller.Core.Connections.BuiltInSessionFactoryFlag => type GoldBull.NetTiller.Core.Connections.BuiltInSessionFactoryFlag",
		"Singleton GoldBull.NetTiller.Core.Connections.IConnectRetryPolicy key=lab => factory",
		"Singleton GoldBull.NetTiller.Core.Connections.IDeviceEndpointResolver key=lab => factory",
		"Singleton GoldBull.NetTiller.Core.Connections.IDeviceLeaseCoordinator => factory",
		"Singleton GoldBull.NetTiller.Core.Detection.IDeviceTypeDetector => factory",
		"Singleton GoldBull.NetTiller.Core.Drivers.DeviceDriverRegistry => factory",
		"Singleton GoldBull.NetTiller.Core.Exceptions.FailureClassifierChain => factory",
		"Singleton GoldBull.NetTiller.Core.Features.DriverModel => instance GoldBull.NetTiller.Core.Features.DriverModel",
		"Singleton GoldBull.NetTiller.Core.Features.FeatureCatalog => factory",
		"Singleton GoldBull.NetTiller.Core.Features.FeatureLog => instance GoldBull.NetTiller.Core.Features.FeatureLog",
		"Singleton GoldBull.NetTiller.Core.FleetRunner key=lab => factory",
		"Singleton GoldBull.NetTiller.Core.Governance.AuditSequence => type GoldBull.NetTiller.Core.Governance.AuditSequence",
		"Singleton GoldBull.NetTiller.Core.Health.NetTillerHealth => factory",
		"Singleton GoldBull.NetTiller.Core.INetTillerClient key=lab => factory",
		"Singleton GoldBull.NetTiller.Core.INetTillerDeviceClient key=lab => factory",
		"Singleton GoldBull.NetTiller.Core.NetTillerMetrics => factory",
		"Singleton GoldBull.NetTiller.Core.Parsing.StructuredOutputParserChain key=lab => factory",
		"Singleton GoldBull.NetTiller.Core.Sessions.IDeviceSessionFactory => factory",
		"Singleton GoldBull.NetTiller.Core.Sessions.IDeviceSessionFactory key=lab => factory",
		"Singleton GoldBull.NetTiller.Core.State.InventorySourceRegistry => factory",
		"Singleton GoldBull.NetTiller.Core.State.StateSourceRegistry => factory",
		"Singleton GoldBull.NetTiller.Core.Telemetry.NetTillerTelemetry => factory",
		"Singleton Microsoft.Extensions.Options.IOptionsMonitorCache`1[TOptions] => type Microsoft.Extensions.Options.OptionsCache`1[TOptions]",
		"Singleton Microsoft.Extensions.Options.IOptionsMonitor`1[TOptions] => type Microsoft.Extensions.Options.OptionsMonitor`1[TOptions]",
		"Singleton Microsoft.Extensions.Options.IOptions`1[TOptions] => type Microsoft.Extensions.Options.UnnamedOptionsManager`1[TOptions]",
		"Singleton Microsoft.Extensions.Options.IValidateOptions`1[GoldBull.NetTiller.Core.Features.FeatureStartupOptions] => factory",
		"Singleton Microsoft.Extensions.Options.IValidateOptions`1[GoldBull.NetTiller.Core.Features.FeatureValidationOptions] => type GoldBull.NetTiller.Core.Features.FeatureValidator",
		"Singleton Microsoft.Extensions.Options.IValidateOptions`1[GoldBull.NetTiller.Core.NetTillerOptions] => type GoldBull.NetTiller.Core.Drivers.DriverExtensionValidator",
		"Singleton Microsoft.Extensions.Options.IValidateOptions`1[GoldBull.NetTiller.Core.NetTillerOptions] => type GoldBull.NetTiller.Core.Features.FeatureValidator",
		"Singleton Microsoft.Extensions.Options.IValidateOptions`1[GoldBull.NetTiller.Core.NetTillerOptions] => type GoldBull.NetTiller.Core.Governance.AuditFailureModeValidator",
		"Singleton Microsoft.Extensions.Options.IValidateOptions`1[GoldBull.NetTiller.Core.NetTillerOptions] => type GoldBull.NetTiller.Core.NetTillerOptionsValidator",
		"Singleton System.TimeProvider => instance System.TimeProvider+SystemTimeProvider",
		"Transient Microsoft.Extensions.Options.IConfigureOptions`1[Microsoft.Extensions.Options.StartupValidatorOptions] => factory",
		"Transient Microsoft.Extensions.Options.IConfigureOptions`1[Microsoft.Extensions.Options.StartupValidatorOptions] => factory",
		"Transient Microsoft.Extensions.Options.IOptionsFactory`1[TOptions] => type Microsoft.Extensions.Options.OptionsFactory`1[TOptions]",
		"Transient Microsoft.Extensions.Options.IStartupValidator => type Microsoft.Extensions.Options.StartupValidator",
	];

	/// <summary>The registrations of <c>AddNetTiller</c> that binds a configuration section, on an empty collection.</summary>
	private static readonly string[] _configurationSection =
	[
		"Scoped Microsoft.Extensions.Options.IOptionsSnapshot`1[TOptions] => type Microsoft.Extensions.Options.OptionsManager`1[TOptions]",
		"Singleton GoldBull.NetTiller.Core.Configuration.ConfigNormalizer => factory",
		"Singleton GoldBull.NetTiller.Core.Configuration.ConfigRuleRegistry => instance GoldBull.NetTiller.Core.Configuration.ConfigRuleRegistry",
		"Singleton GoldBull.NetTiller.Core.Connections.BuiltInSessionFactoryFlag => type GoldBull.NetTiller.Core.Connections.BuiltInSessionFactoryFlag",
		"Singleton GoldBull.NetTiller.Core.Connections.IConnectRetryPolicy => factory",
		"Singleton GoldBull.NetTiller.Core.Connections.IDeviceEndpointResolver => factory",
		"Singleton GoldBull.NetTiller.Core.Connections.IDeviceLeaseCoordinator => factory",
		"Singleton GoldBull.NetTiller.Core.Detection.IDeviceTypeDetector => factory",
		"Singleton GoldBull.NetTiller.Core.Drivers.DeviceDriverRegistry => factory",
		"Singleton GoldBull.NetTiller.Core.Exceptions.FailureClassifierChain => factory",
		"Singleton GoldBull.NetTiller.Core.Features.DriverModel => instance GoldBull.NetTiller.Core.Features.DriverModel",
		"Singleton GoldBull.NetTiller.Core.Features.FeatureCatalog => factory",
		"Singleton GoldBull.NetTiller.Core.Features.FeatureLog => instance GoldBull.NetTiller.Core.Features.FeatureLog",
		"Singleton GoldBull.NetTiller.Core.FleetRunner => factory",
		"Singleton GoldBull.NetTiller.Core.Governance.AuditSequence => type GoldBull.NetTiller.Core.Governance.AuditSequence",
		"Singleton GoldBull.NetTiller.Core.Health.NetTillerHealth => factory",
		"Singleton GoldBull.NetTiller.Core.INetTillerClient => factory",
		"Singleton GoldBull.NetTiller.Core.INetTillerDeviceClient => factory",
		"Singleton GoldBull.NetTiller.Core.NetTillerMetrics => factory",
		"Singleton GoldBull.NetTiller.Core.Parsing.StructuredOutputParserChain => factory",
		"Singleton GoldBull.NetTiller.Core.Sessions.IDeviceSessionFactory => factory",
		"Singleton GoldBull.NetTiller.Core.State.InventorySourceRegistry => factory",
		"Singleton GoldBull.NetTiller.Core.State.StateSourceRegistry => factory",
		"Singleton GoldBull.NetTiller.Core.Telemetry.NetTillerTelemetry => factory",
		"Singleton Microsoft.Extensions.Options.IOptionsChangeTokenSource`1[GoldBull.NetTiller.Core.NetTillerOptions] => factory",
		"Singleton Microsoft.Extensions.Options.IOptionsMonitorCache`1[TOptions] => type Microsoft.Extensions.Options.OptionsCache`1[TOptions]",
		"Singleton Microsoft.Extensions.Options.IOptionsMonitor`1[TOptions] => type Microsoft.Extensions.Options.OptionsMonitor`1[TOptions]",
		"Singleton Microsoft.Extensions.Options.IOptions`1[TOptions] => type Microsoft.Extensions.Options.UnnamedOptionsManager`1[TOptions]",
		"Singleton Microsoft.Extensions.Options.IValidateOptions`1[GoldBull.NetTiller.Core.Features.FeatureStartupOptions] => factory",
		"Singleton Microsoft.Extensions.Options.IValidateOptions`1[GoldBull.NetTiller.Core.Features.FeatureValidationOptions] => type GoldBull.NetTiller.Core.Features.FeatureValidator",
		"Singleton Microsoft.Extensions.Options.IValidateOptions`1[GoldBull.NetTiller.Core.NetTillerOptions] => type GoldBull.NetTiller.Core.Drivers.DriverExtensionValidator",
		"Singleton Microsoft.Extensions.Options.IValidateOptions`1[GoldBull.NetTiller.Core.NetTillerOptions] => type GoldBull.NetTiller.Core.Features.FeatureValidator",
		"Singleton Microsoft.Extensions.Options.IValidateOptions`1[GoldBull.NetTiller.Core.NetTillerOptions] => type GoldBull.NetTiller.Core.Governance.AuditFailureModeValidator",
		"Singleton Microsoft.Extensions.Options.IValidateOptions`1[GoldBull.NetTiller.Core.NetTillerOptions] => type GoldBull.NetTiller.Core.NetTillerOptionsValidator",
		"Singleton System.TimeProvider => instance System.TimeProvider+SystemTimeProvider",
		"Transient Microsoft.Extensions.Options.IConfigureOptions`1[GoldBull.NetTiller.Core.NetTillerOptions] => factory",
		"Transient Microsoft.Extensions.Options.IConfigureOptions`1[Microsoft.Extensions.Options.StartupValidatorOptions] => factory",
		"Transient Microsoft.Extensions.Options.IConfigureOptions`1[Microsoft.Extensions.Options.StartupValidatorOptions] => factory",
		"Transient Microsoft.Extensions.Options.IOptionsFactory`1[TOptions] => type Microsoft.Extensions.Options.OptionsFactory`1[TOptions]",
		"Transient Microsoft.Extensions.Options.IStartupValidator => type Microsoft.Extensions.Options.StartupValidator",
	];

	/// <summary>The registrations of the default domain followed by a keyed domain on one collection.</summary>
	private static readonly string[] _defaultAndKeyedDomain =
	[
		"Scoped Microsoft.Extensions.Options.IOptionsSnapshot`1[TOptions] => type Microsoft.Extensions.Options.OptionsManager`1[TOptions]",
		"Singleton GoldBull.NetTiller.Core.Configuration.ConfigNormalizer => factory",
		"Singleton GoldBull.NetTiller.Core.Configuration.ConfigRuleRegistry => instance GoldBull.NetTiller.Core.Configuration.ConfigRuleRegistry",
		"Singleton GoldBull.NetTiller.Core.Connections.BuiltInSessionFactoryFlag => type GoldBull.NetTiller.Core.Connections.BuiltInSessionFactoryFlag",
		"Singleton GoldBull.NetTiller.Core.Connections.IConnectRetryPolicy => factory",
		"Singleton GoldBull.NetTiller.Core.Connections.IConnectRetryPolicy key=lab => factory",
		"Singleton GoldBull.NetTiller.Core.Connections.IDeviceEndpointResolver => factory",
		"Singleton GoldBull.NetTiller.Core.Connections.IDeviceEndpointResolver key=lab => factory",
		"Singleton GoldBull.NetTiller.Core.Connections.IDeviceLeaseCoordinator => factory",
		"Singleton GoldBull.NetTiller.Core.Detection.IDeviceTypeDetector => factory",
		"Singleton GoldBull.NetTiller.Core.Drivers.DeviceDriverRegistry => factory",
		"Singleton GoldBull.NetTiller.Core.Exceptions.FailureClassifierChain => factory",
		"Singleton GoldBull.NetTiller.Core.Features.DriverModel => instance GoldBull.NetTiller.Core.Features.DriverModel",
		"Singleton GoldBull.NetTiller.Core.Features.FeatureCatalog => factory",
		"Singleton GoldBull.NetTiller.Core.Features.FeatureLog => instance GoldBull.NetTiller.Core.Features.FeatureLog",
		"Singleton GoldBull.NetTiller.Core.FleetRunner => factory",
		"Singleton GoldBull.NetTiller.Core.FleetRunner key=lab => factory",
		"Singleton GoldBull.NetTiller.Core.Governance.AuditSequence => type GoldBull.NetTiller.Core.Governance.AuditSequence",
		"Singleton GoldBull.NetTiller.Core.Health.NetTillerHealth => factory",
		"Singleton GoldBull.NetTiller.Core.INetTillerClient => factory",
		"Singleton GoldBull.NetTiller.Core.INetTillerClient key=lab => factory",
		"Singleton GoldBull.NetTiller.Core.INetTillerDeviceClient => factory",
		"Singleton GoldBull.NetTiller.Core.INetTillerDeviceClient key=lab => factory",
		"Singleton GoldBull.NetTiller.Core.NetTillerMetrics => factory",
		"Singleton GoldBull.NetTiller.Core.Parsing.StructuredOutputParserChain => factory",
		"Singleton GoldBull.NetTiller.Core.Parsing.StructuredOutputParserChain key=lab => factory",
		"Singleton GoldBull.NetTiller.Core.Sessions.IDeviceSessionFactory => factory",
		"Singleton GoldBull.NetTiller.Core.Sessions.IDeviceSessionFactory key=lab => factory",
		"Singleton GoldBull.NetTiller.Core.State.InventorySourceRegistry => factory",
		"Singleton GoldBull.NetTiller.Core.State.StateSourceRegistry => factory",
		"Singleton GoldBull.NetTiller.Core.Telemetry.NetTillerTelemetry => factory",
		"Singleton Microsoft.Extensions.Options.IOptionsMonitorCache`1[TOptions] => type Microsoft.Extensions.Options.OptionsCache`1[TOptions]",
		"Singleton Microsoft.Extensions.Options.IOptionsMonitor`1[TOptions] => type Microsoft.Extensions.Options.OptionsMonitor`1[TOptions]",
		"Singleton Microsoft.Extensions.Options.IOptions`1[TOptions] => type Microsoft.Extensions.Options.UnnamedOptionsManager`1[TOptions]",
		"Singleton Microsoft.Extensions.Options.IValidateOptions`1[GoldBull.NetTiller.Core.Features.FeatureStartupOptions] => factory",
		"Singleton Microsoft.Extensions.Options.IValidateOptions`1[GoldBull.NetTiller.Core.Features.FeatureValidationOptions] => type GoldBull.NetTiller.Core.Features.FeatureValidator",
		"Singleton Microsoft.Extensions.Options.IValidateOptions`1[GoldBull.NetTiller.Core.NetTillerOptions] => type GoldBull.NetTiller.Core.Drivers.DriverExtensionValidator",
		"Singleton Microsoft.Extensions.Options.IValidateOptions`1[GoldBull.NetTiller.Core.NetTillerOptions] => type GoldBull.NetTiller.Core.Features.FeatureValidator",
		"Singleton Microsoft.Extensions.Options.IValidateOptions`1[GoldBull.NetTiller.Core.NetTillerOptions] => type GoldBull.NetTiller.Core.Governance.AuditFailureModeValidator",
		"Singleton Microsoft.Extensions.Options.IValidateOptions`1[GoldBull.NetTiller.Core.NetTillerOptions] => type GoldBull.NetTiller.Core.NetTillerOptionsValidator",
		"Singleton System.TimeProvider => instance System.TimeProvider+SystemTimeProvider",
		"Transient Microsoft.Extensions.Options.IConfigureOptions`1[Microsoft.Extensions.Options.StartupValidatorOptions] => factory",
		"Transient Microsoft.Extensions.Options.IConfigureOptions`1[Microsoft.Extensions.Options.StartupValidatorOptions] => factory",
		"Transient Microsoft.Extensions.Options.IOptionsFactory`1[TOptions] => type Microsoft.Extensions.Options.OptionsFactory`1[TOptions]",
		"Transient Microsoft.Extensions.Options.IStartupValidator => type Microsoft.Extensions.Options.StartupValidator",
	];

	/// <summary>
	/// Verifies that the default registration on an empty collection makes exactly the known registrations.
	/// </summary>
	[Fact]
	public void AddNetTiller_ToAnEmptyCollection_RegistersTheKnownSet()
	{
		// Arrange
		ServiceCollection services = new();

		// Act
		_ = services.AddNetTiller();

		// Assert
		Assert.Equal(_defaultDomain, RegistrationSet.Of(services));
	}

	/// <summary>
	/// Verifies that a keyed registration on an empty collection makes exactly the known registrations.
	/// </summary>
	[Fact]
	public void AddNetTiller_WithAServiceKey_RegistersTheKnownSet()
	{
		// Arrange
		ServiceCollection services = new();

		// Act
		_ = services.AddNetTiller(serviceKey: "lab");

		// Assert
		Assert.Equal(_keyedDomain, RegistrationSet.Of(services));
	}

	/// <summary>
	/// Verifies that the registration that binds a configuration section makes exactly the known registrations.
	/// </summary>
	[Fact]
	public void AddNetTiller_WithAConfigurationSection_RegistersTheKnownSet()
	{
		// Arrange
		ServiceCollection services = new();

		// Act
		_ = services.AddNetTiller("NetTiller");

		// Assert
		Assert.Equal(_configurationSection, RegistrationSet.Of(services));
	}

	/// <summary>
	/// Verifies that the default domain and a keyed domain on one collection make exactly the known registrations, each shared service once.
	/// </summary>
	[Fact]
	public void AddNetTiller_ForTheDefaultAndAKeyedDomain_RegistersTheKnownSet()
	{
		// Arrange
		ServiceCollection services = new();

		// Act
		_ = services.AddNetTiller();
		_ = services.AddNetTiller(serviceKey: "lab");

		// Assert
		Assert.Equal(_defaultAndKeyedDomain, RegistrationSet.Of(services));
	}

	/// <summary>
	/// Verifies that calling the default registration twice makes the same registrations as calling it once, which is what lets the step layers call it again.
	/// </summary>
	[Fact]
	public void AddNetTiller_CalledTwice_RegistersTheSameSetAsOnce()
	{
		// Arrange
		ServiceCollection services = new();

		// Act
		_ = services.AddNetTiller();
		_ = services.AddNetTiller();

		// Assert
		Assert.Equal(_defaultDomain, RegistrationSet.Of(services));
	}

	/// <summary>
	/// Verifies that <c>AddNetTiller</c> makes a fleet runner over the client of the container, one for the container, and that the runner sends its targets through that client.
	/// </summary>
	/// <returns>A task that completes when the test has run.</returns>
	[Fact]
	public async Task AddNetTiller_ToAnEmptyCollection_MakesOneFleetRunnerOverTheClientOfTheContainer()
	{
		// Arrange
		FleetClientDouble client = new();
		ServiceCollection services = new();
		_ = services.AddSingleton<INetTillerClient>(client);
		_ = services.AddNetTillerWithDefaultDrivers();
		using ServiceProvider provider = services.BuildServiceProvider();

		// Act
		FleetRunner runner = provider.GetRequiredService<FleetRunner>();
		IReadOnlyList<FleetResult<int>> results = await runner.RunAsync([new DeviceTarget(DEVICE)], static (target, session, cancellationToken) => Task.FromResult(7), cancellationToken: TestContext.Current.CancellationToken);

		// Assert
		Assert.Same(runner, provider.GetRequiredService<FleetRunner>());
		FleetResult<int> result = Assert.Single(results);
		Assert.Equal(FleetOutcome.Succeeded, result.Outcome);
		Assert.Equal(7, result.Value);
		Assert.Equal(DEVICE, Assert.Single(client.Calls).Host);
	}

	/// <summary>
	/// Verifies that a credential domain with a service key has a fleet runner of its own over the client of that key, and that a collection that only has keyed domains has no fleet runner without a key.
	/// </summary>
	/// <returns>A task that completes when the test has run.</returns>
	[Fact]
	public async Task AddNetTiller_WithAServiceKey_MakesAKeyedFleetRunnerOverTheKeyedClient()
	{
		// Arrange
		FleetClientDouble client = new();
		ServiceCollection services = new();
		_ = services.AddKeyedSingleton<INetTillerClient>(SERVICE_KEY, client);
		_ = services.AddNetTillerWithDefaultDrivers(serviceKey: SERVICE_KEY);
		using ServiceProvider provider = services.BuildServiceProvider(new ServiceProviderOptions { ValidateOnBuild = true, ValidateScopes = true });

		// Act
		FleetRunner runner = provider.GetRequiredKeyedService<FleetRunner>(SERVICE_KEY);
		IReadOnlyList<FleetResult<int>> results = await runner.RunAsync([new DeviceTarget(DEVICE)], static (target, session, cancellationToken) => Task.FromResult(7), cancellationToken: TestContext.Current.CancellationToken);

		// Assert
		Assert.Null(provider.GetService<FleetRunner>());
		Assert.Same(runner, provider.GetRequiredKeyedService<FleetRunner>(SERVICE_KEY));
		Assert.Equal(FleetOutcome.Succeeded, Assert.Single(results).Outcome);
		Assert.Equal(DEVICE, Assert.Single(client.Calls).Host);
	}

	/// <summary>
	/// Verifies that the fleet runner of the default domain is made over the clock of the container: a clock that the host registered before <c>AddNetTiller</c> stamps the start of the target, and the system clock does not.
	/// </summary>
	/// <returns>A task that completes when the test has run.</returns>
	[Fact]
	public async Task AddNetTiller_WithAClockOfTheHost_MakesTheFleetRunnerOverThatClock()
	{
		// Arrange
		ManualTimeProvider clock = new(_hostClockStart);
		ServiceCollection services = new();
		_ = services.AddSingleton<TimeProvider>(clock);
		_ = services.AddSingleton<INetTillerClient>(new FleetClientDouble());
		_ = services.AddNetTillerWithDefaultDrivers();
		using ServiceProvider provider = services.BuildServiceProvider();

		// Act
		IReadOnlyList<FleetResult<int>> results = await provider.GetRequiredService<FleetRunner>().RunAsync([new DeviceTarget(DEVICE)], static (target, session, cancellationToken) => Task.FromResult(7), cancellationToken: TestContext.Current.CancellationToken);

		// Assert
		Assert.Equal(_hostClockStart, Assert.Single(results).StartedAt);
	}

	/// <summary>
	/// Verifies that the fleet runner of a keyed domain is made over the clock of the container as well: a clock that the host registered before <c>AddNetTiller</c> stamps the start of the target, and the system clock does not.
	/// </summary>
	/// <returns>A task that completes when the test has run.</returns>
	[Fact]
	public async Task AddNetTiller_WithAClockOfTheHostAndAServiceKey_MakesTheKeyedFleetRunnerOverThatClock()
	{
		// Arrange
		ManualTimeProvider clock = new(_hostClockStart);
		ServiceCollection services = new();
		_ = services.AddSingleton<TimeProvider>(clock);
		_ = services.AddKeyedSingleton<INetTillerClient>(SERVICE_KEY, new FleetClientDouble());
		_ = services.AddNetTillerWithDefaultDrivers(serviceKey: SERVICE_KEY);
		using ServiceProvider provider = services.BuildServiceProvider();

		// Act
		IReadOnlyList<FleetResult<int>> results = await provider.GetRequiredKeyedService<FleetRunner>(SERVICE_KEY).RunAsync([new DeviceTarget(DEVICE)], static (target, session, cancellationToken) => Task.FromResult(7), cancellationToken: TestContext.Current.CancellationToken);

		// Assert
		Assert.Equal(_hostClockStart, Assert.Single(results).StartedAt);
	}

	/// <summary>
	/// Verifies that the registration of the fleet runner does not look at its dependencies when the container is built: the container builds with validation of every registration even where the client that the runner
	/// would be made over is not registered, and the runner is still registered for the host that asks for it, so a host that never resolves the runner is not affected by it.
	/// </summary>
	/// <param name="serviceKey">The service key of the credential domain, or <see langword="null"/> for the default domain.</param>
	[Theory]
	[InlineData(null)]
	[InlineData(SERVICE_KEY)]
	public void AddNetTiller_WithoutTheClientTheRunnerWouldUse_BuildsWithValidationAndKeepsTheFleetRunnerRegistered(string? serviceKey)
	{
		// Arrange
		ServiceCollection services = new();
		if (serviceKey is null)
		{
			_ = services.AddNetTiller(Credentials);
			services.RemoveAll<INetTillerClient>();
		}
		else
		{
			_ = services.AddNetTiller(Credentials, serviceKey);
			services.RemoveAllKeyed<INetTillerClient>(serviceKey);
		}

		// Act
		using ServiceProvider provider = services.BuildServiceProvider(new ServiceProviderOptions { ValidateOnBuild = true, ValidateScopes = true });

		// Assert
		Assert.Equal(1, FleetRunnerRegistrations(services, serviceKey));
		Assert.Null(serviceKey is null ? provider.GetService<INetTillerClient>() : provider.GetKeyedService<INetTillerClient>(serviceKey));
	}

	/// <summary>
	/// Verifies that <c>RemoveDefaults</c> removes the fleet runner: it is registered after <c>AddNetTiller</c>, gone after the removal, and not resolvable.
	/// </summary>
	[Fact]
	public void RemoveDefaults_AfterAddNetTiller_RemovesTheFleetRunner()
	{
		// Arrange
		ServiceCollection services = new();
		INetTillerBuilder builder = services.AddNetTiller();
		int before = FleetRunnerRegistrations(services, null);

		// Act
		_ = builder.RemoveDefaults();

		// Assert
		Assert.Equal(1, before);
		Assert.Equal(0, FleetRunnerRegistrations(services, null));
		using ServiceProvider provider = services.BuildServiceProvider();
		Assert.Null(provider.GetService<FleetRunner>());
	}

	/// <summary>
	/// Verifies that a second <c>RemoveDefaults</c> changes nothing, and that a later <c>AddNetTiller</c>, such as the one the step layers make, does not bring the fleet runner back.
	/// </summary>
	[Fact]
	public void RemoveDefaults_CalledTwiceAndFollowedByAddNetTiller_KeepsTheFleetRunnerOut()
	{
		// Arrange
		ServiceCollection services = new();
		INetTillerBuilder builder = services.AddNetTiller().RemoveDefaults();

		// Act
		_ = builder.RemoveDefaults();
		_ = services.AddNetTiller();

		// Assert
		Assert.Equal(0, FleetRunnerRegistrations(services, null));
	}

	/// <summary>
	/// Verifies that the removal is made for the credential domain of the builder, as for the other groups of a credential domain: the default builder leaves the runner of a keyed domain, and the builder of the key removes it.
	/// </summary>
	[Fact]
	public void RemoveDefaults_OnTheDefaultBuilder_LeavesTheFleetRunnerOfAKeyedDomain()
	{
		// Arrange
		ServiceCollection services = new();
		INetTillerBuilder defaults = services.AddNetTiller();
		INetTillerBuilder keyed = services.AddNetTiller(serviceKey: SERVICE_KEY);

		// Act
		_ = defaults.RemoveDefaults();
		int afterDefault = FleetRunnerRegistrations(services, SERVICE_KEY);
		_ = keyed.RemoveDefaults();

		// Assert
		Assert.Equal(1, afterDefault);
		Assert.Equal(0, FleetRunnerRegistrations(services, null));
		Assert.Equal(0, FleetRunnerRegistrations(services, SERVICE_KEY));
	}

	/// <summary>
	/// Verifies that a fleet runner that the host registered before <c>AddNetTiller</c> keeps its place: the default group adds none, and <c>RemoveDefaults</c> leaves the host's registration alone.
	/// </summary>
	[Fact]
	public void RemoveDefaults_WithAFleetRunnerOfTheHost_LeavesTheRegistrationOfTheHost()
	{
		// Arrange
		FleetRunner own = new(new FleetClientDouble());
		ServiceCollection services = new();
		_ = services.AddSingleton(own);
		INetTillerBuilder builder = services.AddNetTiller();
		int added = FleetRunnerRegistrations(services, null);

		// Act
		_ = builder.RemoveDefaults();

		// Assert
		Assert.Equal(1, added);
		Assert.Equal(1, FleetRunnerRegistrations(services, null));
		using ServiceProvider provider = services.BuildServiceProvider();
		Assert.Same(own, provider.GetRequiredService<FleetRunner>());
	}

	/// <summary>
	/// Verifies that a fleet runner that the host registered for a service key before <c>AddNetTiller</c> keeps its place: the default group adds none for that key, and <c>RemoveDefaults</c> of the builder of the key leaves the registration of the host alone.
	/// </summary>
	[Fact]
	public void RemoveDefaults_WithAKeyedFleetRunnerOfTheHost_LeavesTheRegistrationOfTheHost()
	{
		// Arrange
		FleetRunner own = new(new FleetClientDouble());
		ServiceCollection services = new();
		_ = services.AddKeyedSingleton(SERVICE_KEY, own);
		INetTillerBuilder builder = services.AddNetTiller(serviceKey: SERVICE_KEY);
		int added = FleetRunnerRegistrations(services, SERVICE_KEY);

		// Act
		_ = builder.RemoveDefaults();

		// Assert
		Assert.Equal(1, added);
		Assert.Equal(1, FleetRunnerRegistrations(services, SERVICE_KEY));
		using ServiceProvider provider = services.BuildServiceProvider();
		Assert.Same(own, provider.GetRequiredKeyedService<FleetRunner>(SERVICE_KEY));
	}

	/// <summary>
	/// Verifies that <c>RemoveDefaults</c> takes out the registration that the group made and nothing else of the service type, also when the host registered a fleet runner by a factory after <c>AddNetTiller</c>: that registration is a factory too, and it stays
	/// the one that resolves.
	/// </summary>
	/// <param name="serviceKey">The service key of the credential domain, or <see langword="null"/> for the default domain.</param>
	[Theory]
	[InlineData(null)]
	[InlineData(SERVICE_KEY)]
	public void RemoveDefaults_WithAFleetRunnerOfTheHostMadeByAFactoryAfterAddNetTiller_RemovesOnlyTheRegistrationOfTheGroup(string? serviceKey)
	{
		// Arrange
		FleetRunner own = new(new FleetClientDouble());
		ServiceCollection services = new();
		INetTillerBuilder builder = services.AddNetTiller(serviceKey: serviceKey);
		if (serviceKey is null)
		{
			_ = services.AddSingleton<FleetRunner>(_ => own);
		}
		else
		{
			_ = services.AddKeyedSingleton<FleetRunner>(serviceKey, (_, _) => own);
		}

		int registered = FleetRunnerRegistrations(services, serviceKey);

		// Act
		_ = builder.RemoveDefaults();

		// Assert
		Assert.Equal(2, registered);
		Assert.Equal(1, FleetRunnerRegistrations(services, serviceKey));
		using ServiceProvider provider = services.BuildServiceProvider();
		Assert.Same(own, serviceKey is null ? provider.GetRequiredService<FleetRunner>() : provider.GetRequiredKeyedService<FleetRunner>(serviceKey));
	}

	private static void Credentials(NetTillerOptions options)
	{
		options.DeviceType = "linux";
		options.Username = "ops";
		options.Password = "pw";
	}

	private static int FleetRunnerRegistrations(IServiceCollection services, string? key) =>
		services.Count(descriptor => descriptor.ServiceType == typeof(FleetRunner) && Equals(descriptor.ServiceKey, key));
}
