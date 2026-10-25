// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using GoldBull.NetTiller.DTFx.Activities.Internal;

using LLL.DurableTask.Worker;

using Microsoft.Extensions.Configuration;

namespace GoldBull.NetTiller.DTFx.Activities;

/// <summary>
/// Tests of the public <see cref="NetTillerDTFxActivitiesDurableTaskWorkerBuilderExtensions.AddNetTillerActivities"/> registration on a
/// real service collection and a real Durable Task worker builder: the Core registration, which the template engine of the host completes,
/// default and keyed resolution, and coexistence with a host that already called <c>AddNetTiller</c>.
/// </summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed partial class AddNetTillerActivitiesTests
{
	private static readonly Type[] _activityInterfaces = [typeof(INetTillerCommandActivities), typeof(INetTillerConfigActivities), typeof(INetTillerFileActivities)];

	private static int Count(IServiceCollection services, Type serviceType, object? key = null)
		=> services.Count(d => d.ServiceType == serviceType && (key is null ? !d.IsKeyedService : d.IsKeyedService && Equals(d.ServiceKey, key)));

	// These tests do not connect: they only address a host.
	private static void AcceptAnyAt(NetTillerOptions options, string host) => options.Host = host;

	#region Default registration

	/// <summary>
	/// Verifies that a host that calls the activity registration and selects the TextExtract engine gets a working Core client, the parser of the engine, and the three activity classes.
	/// </summary>
	[Fact]
	public async Task AddNetTillerActivities_WithTheEngineVerb_ResolvesTheClientTheParserAndTheActivities()
	{
		// Arrange
		ServiceCollection services = new();
		services.Configure<NetTillerOptions>(o => AcceptAnyAt(o, "default-host"));
		services.AddDurableTaskWorker(builder => builder.AddNetTillerActivities());
		_ = services.AddNetTiller().UseTextExtractTemplates(static _ => { });
		await using ServiceProvider provider = services.BuildServiceProvider(validateScopes: true);

		// Act
		INetTillerClient client = provider.GetRequiredService<INetTillerClient>();
		ICliOutputParser? parser = provider.GetService<ICliOutputParser>();

		// Assert
		Assert.Same(client, provider.GetRequiredService<INetTillerClient>());
		Assert.NotNull(parser);
		Assert.Equal("TemplateEngineRouter", parser.GetType().Name);
		Assert.IsType<NetTillerCommandActivities>(provider.GetRequiredService<INetTillerCommandActivities>());
		Assert.IsType<NetTillerConfigActivities>(provider.GetRequiredService<INetTillerConfigActivities>());
		Assert.IsType<NetTillerFileActivities>(provider.GetRequiredService<INetTillerFileActivities>());
	}

	/// <summary>
	/// Verifies that the default templates work through the parser of the engine, so <c>ParseOutput</c> works for a <c>cisco_ios</c> output once the host selected the engine, added the default templates and registered the default drivers.
	/// </summary>
	[Fact]
	public async Task AddNetTillerActivities_WithTheEngineVerbAndTheDefaultTemplates_ParsesACiscoIosOutput()
	{
		// Arrange
		ServiceCollection services = new();
		services.AddDurableTaskWorker(builder => builder.AddNetTillerActivities());
		_ = services.AddNetTillerWithDefaultDrivers(configure: null).UseTextExtractTemplates(static templates => templates.AddDefaultTemplates());
		await using ServiceProvider provider = services.BuildServiceProvider();
		ICliOutputParser parser = provider.GetRequiredService<ICliOutputParser>();

		// Act
		ParseOutcome outcome = parser.TryParse("cisco_ios", "show ip interface brief", "Interface              IP-Address      OK? Method Status                Protocol\nGigabitEthernet0/0     10.0.0.1        YES NVRAM  up                    up\n", cancellationToken: TestContext.Current.CancellationToken);

		// Assert
		Assert.Equal(ParseStatus.Parsed, outcome.Status);
		Assert.NotEmpty(outcome.Records);
	}

	/// <summary>
	/// Verifies that the engine verb alone serves no Cisco platform: the Cisco templates belong to the Cisco package, so a host that selected the engine and registered the default drivers but added no templates gets no template for a <c>cisco_ios</c> output.
	/// </summary>
	[Fact]
	public async Task AddNetTillerActivities_WithTheEngineVerbAlone_FindsNoTemplateForACiscoIosOutput()
	{
		// Arrange
		ServiceCollection services = new();
		services.AddDurableTaskWorker(builder => builder.AddNetTillerActivities());
		_ = services.AddNetTillerWithDefaultDrivers(configure: null).UseTextExtractTemplates(static _ => { });
		await using ServiceProvider provider = services.BuildServiceProvider();
		ICliOutputParser parser = provider.GetRequiredService<ICliOutputParser>();

		// Act
		ParseOutcome outcome = parser.TryParse("cisco_ios", "show ip interface brief", "Interface              IP-Address      OK? Method Status                Protocol\nGigabitEthernet0/0     10.0.0.1        YES NVRAM  up                    up\n", cancellationToken: TestContext.Current.CancellationToken);

		// Assert
		Assert.Equal(ParseStatus.TemplateNotFound, outcome.Status);
		Assert.Empty(outcome.Records);
	}

	#endregion

	#region Keyed registration

	/// <summary>
	/// Verifies that a keyed registration resolves the keyed client and activities and the shared parser, and leaves the unkeyed services unregistered.
	/// </summary>
	[Fact]
	public async Task AddNetTillerActivities_Keyed_ResolvesKeyedClientAndActivitiesWithTheSharedParser()
	{
		// Arrange
		ServiceCollection services = new();
		services.Configure<NetTillerOptions>("lab", o => AcceptAnyAt(o, "lab-host"));
		services.AddDurableTaskWorker(builder => builder.AddNetTillerActivities("lab"));
		_ = services.AddNetTiller(serviceKey: "lab").UseTextExtractTemplates(static _ => { });
		await using ServiceProvider provider = services.BuildServiceProvider(validateScopes: true);

		// Act
		INetTillerClient client = provider.GetRequiredKeyedService<INetTillerClient>("lab");

		// Assert
		Assert.Same(client, provider.GetRequiredKeyedService<INetTillerClient>("lab"));
		Assert.NotNull(provider.GetService<ICliOutputParser>());
		Assert.IsType<NetTillerCommandActivities>(provider.GetRequiredKeyedService<INetTillerCommandActivities>("lab"));
		Assert.IsType<NetTillerConfigActivities>(provider.GetRequiredKeyedService<INetTillerConfigActivities>("lab"));
		Assert.IsType<NetTillerFileActivities>(provider.GetRequiredKeyedService<INetTillerFileActivities>("lab"));
		Assert.Null(provider.GetService<INetTillerClient>());
		Assert.Null(provider.GetService<INetTillerCommandActivities>());
	}

	/// <summary>
	/// Verifies that the default and two keyed credential domains register side by side, each with its own client and activities, and share one parser and one gate.
	/// </summary>
	[Fact]
	public async Task AddNetTillerActivities_DefaultAndKeyed_AreIndependentAndShareTheParser()
	{
		// Arrange
		ServiceCollection services = new();
		services.AddDurableTaskWorker(builder =>
		{
			builder.AddNetTillerActivities();
			builder.AddNetTillerActivities("lab");
			builder.AddNetTillerActivities("prod");
		});
		_ = services.AddNetTiller().UseTextExtractTemplates(static _ => { });
		await using ServiceProvider provider = services.BuildServiceProvider();

		// Act
		INetTillerClient defaultClient = provider.GetRequiredService<INetTillerClient>();
		INetTillerClient lab = provider.GetRequiredKeyedService<INetTillerClient>("lab");
		INetTillerClient prod = provider.GetRequiredKeyedService<INetTillerClient>("prod");

		// Assert
		Assert.NotSame(defaultClient, lab);
		Assert.NotSame(lab, prod);
		Assert.Equal(1, Count(services, typeof(ICliOutputParser)));
		Assert.Equal(1, Count(services, typeof(NetTillerActivityTelemetry)));
		foreach (Type activityInterface in _activityInterfaces)
		{
			Assert.Equal(1, Count(services, activityInterface));
			Assert.Equal(1, Count(services, activityInterface, "lab"));
			Assert.Equal(1, Count(services, activityInterface, "prod"));
		}
	}

	#endregion

	#region Coexistence with a host that already called AddNetTiller

	/// <summary>
	/// Verifies the documented way to customize the driver registry of a host that registers its activities first: a separate
	/// <c>AddNetTiller(...).ConfigureDrivers(...)</c> call made afterwards still reaches the one registry the activities and the client use.
	/// </summary>
	[Fact]
	public async Task AddNetTillerActivities_ThenConfigureDrivers_CustomizesTheSharedRegistry()
	{
		// Arrange
		ServiceCollection services = new();
		services.AddDurableTaskWorker(builder => builder.AddNetTillerActivities());

		// Act
		services.AddNetTillerWithDefaultDrivers(configure: null).ConfigureDrivers(static drivers => drivers.UpdateLinuxDriver(static options => options.RunningConfigCommand = "cat /etc/hostname"));
		await using ServiceProvider provider = services.BuildServiceProvider();
		DeviceDriverRegistry registry = provider.GetRequiredService<DeviceDriverRegistry>();

		// Assert
		Assert.Equal("cat /etc/hostname", registry.Resolve("linux").GetConfigCommand(ConfigSource.Running));
		Assert.NotNull(provider.GetRequiredService<INetTillerConfigActivities>());
	}

	/// <summary>
	/// Verifies that a keyed <c>AddNetTiller</c> call made first, and a parser the host registered itself, are both kept: nothing is duplicated and the host's parser wins.
	/// </summary>
	[Fact]
	public async Task AddNetTillerActivities_AfterAKeyedAddNetTillerAndACustomParser_KeepsBoth()
	{
		// Arrange
		FakeCliOutputParser custom = new((_, _, _, _) => new ParseOutcome(ParseStatus.TemplateNotFound, []));
		ServiceCollection services = new();
		services.AddNetTillerWithDefaultDrivers(configure: null, serviceKey: "lab");
		services.AddSingleton<ICliOutputParser>(custom);

		// Act
		services.AddDurableTaskWorker(builder => builder.AddNetTillerActivities("lab"));
		await using ServiceProvider provider = services.BuildServiceProvider();

		// Assert
		Assert.Equal(1, Count(services, typeof(INetTillerClient), "lab"));
		Assert.Equal(1, Count(services, typeof(ICliOutputParser)));
		Assert.Same(custom, provider.GetRequiredService<ICliOutputParser>());
		Assert.NotNull(provider.GetRequiredKeyedService<INetTillerCommandActivities>("lab"));
	}

	#endregion

	#region Registration with a configuration section

	private static IConfiguration Config(params (string Key, string Value)[] values)
		=> new ConfigurationBuilder().AddInMemoryCollection(values.Select(static v => new KeyValuePair<string, string?>(v.Key, v.Value))).Build();

	// Start-up validation reports one OptionsValidationException per invalid options type, aggregated when there are several.
	private static string[] StartupFailures(Action validate)
	{
		Exception exception = Assert.ThrowsAny<Exception>(validate);
		return exception is AggregateException aggregate
			? [.. aggregate.InnerExceptions.OfType<OptionsValidationException>().SelectMany(static inner => inner.Failures)]
			: [.. Assert.IsType<OptionsValidationException>(exception).Failures];
	}

	private static ServiceProvider BuildWith(IConfiguration configuration, Action<IDurableTaskWorkerBuilder> register, string? engineKey = null)
	{
		ServiceCollection services = new();
		services.AddSingleton(configuration);
		services.AddDurableTaskWorker(register);

		// The activities register no parser and no driver: the host chooses a template engine and the drivers it needs.
		_ = services.AddNetTillerWithDefaultDrivers(serviceKey: engineKey).UseTextExtractTemplates(static _ => { });
		return services.BuildServiceProvider(validateScopes: true);
	}

	/// <summary>
	/// Verifies that the section overload binds <see cref="NetTillerOptions"/> from the section and <see cref="NetTillerActivityOptions"/> from
	/// its <c>Activities</c> child, and registers the client and activities.
	/// </summary>
	[Fact]
	public async Task AddNetTillerActivities_WithSection_BindsBothOptionTypes()
	{
		// Arrange
		IConfiguration configuration = Config(
			("NetTiller:Host", "sw01.example.net"),
			("NetTiller:DeviceType", "cisco_ios"),
			("NetTiller:Activities:ActivityTimeout", "00:02:00"),
			("NetTiller:Activities:MaxBatchOutputLength", "1000"),
			("NetTiller:Activities:AllowRequestConnectionOverride", "false"));
		await using ServiceProvider provider = BuildWith(configuration, static builder => builder.AddNetTillerActivities(configurationSectionName: "NetTiller"));

		// Act
		NetTillerOptions core = provider.GetRequiredService<IOptions<NetTillerOptions>>().Value;
		NetTillerActivityOptions activity = provider.GetRequiredService<IOptions<NetTillerActivityOptions>>().Value;

		// Assert
		Assert.Equal("sw01.example.net", core.Host);
		Assert.Equal("cisco_ios", core.DeviceType);
		Assert.Equal(TimeSpan.FromMinutes(2), activity.ActivityTimeout);
		Assert.Equal(1000, activity.MaxBatchOutputLength);
		Assert.False(activity.AllowRequestConnectionOverride);
		Assert.Equal(65_536, activity.MaxOutputLength);
		Assert.NotNull(provider.GetRequiredService<INetTillerClient>());
		Assert.IsType<NetTillerCommandActivities>(provider.GetRequiredService<INetTillerCommandActivities>());
		Assert.IsType<NetTillerConfigActivities>(provider.GetRequiredService<INetTillerConfigActivities>());
		Assert.IsType<NetTillerFileActivities>(provider.GetRequiredService<INetTillerFileActivities>());
		Assert.NotNull(provider.GetService<ICliOutputParser>());
	}

	/// <summary>
	/// Verifies that a keyed section registration binds both option types into the named instances (name == key), leaves the unnamed
	/// ones untouched, and registers the keyed client and activities.
	/// </summary>
	[Fact]
	public async Task AddNetTillerActivities_WithSectionAndKey_BindsTheNamedOptions()
	{
		// Arrange
		IConfiguration configuration = Config(
			("NetTiller:Host", "default-host"),
			("NetTiller:Activities:MaxBatchOutputLength", "5"),
			("NetTiller:Lab:Host", "lab-host"),
			("NetTiller:Lab:HostKeyVerification", "AcceptAny"),
			("NetTiller:Lab:Activities:MaxBatchOutputLength", "2000"),
			("NetTiller:Lab:Activities:ActivityTimeout", "00:01:30"));
		await using ServiceProvider provider = BuildWith(configuration, static builder => builder.AddNetTillerActivities("NetTiller:Lab", serviceKey: "lab"), engineKey: "lab");

		// Act
		NetTillerOptions core = provider.GetRequiredService<IOptionsMonitor<NetTillerOptions>>().Get("lab");
		NetTillerActivityOptions activity = provider.GetRequiredService<IOptionsMonitor<NetTillerActivityOptions>>().Get("lab");

		// Assert
		Assert.Equal("lab-host", core.Host);
		Assert.Equal(2000, activity.MaxBatchOutputLength);
		Assert.Equal(TimeSpan.FromSeconds(90), activity.ActivityTimeout);
		Assert.Null(provider.GetRequiredService<IOptions<NetTillerOptions>>().Value.Host);
		Assert.Equal(262_144, provider.GetRequiredService<IOptions<NetTillerActivityOptions>>().Value.MaxBatchOutputLength);
		Assert.NotNull(provider.GetRequiredKeyedService<INetTillerClient>("lab"));
		Assert.IsType<NetTillerCommandActivities>(provider.GetRequiredKeyedService<INetTillerCommandActivities>("lab"));
		Assert.Null(provider.GetService<INetTillerClient>());
	}

	/// <summary>
	/// Verifies the overload trap: one string argument is the service key of the overload without a section, so nothing is bound, whatever
	/// the configuration holds; the section overload needs its argument named.
	/// </summary>
	[Fact]
	public async Task AddNetTillerActivities_WithOnePositionalString_IsTheServiceKeyAndBindsNothing()
	{
		// Arrange
		IConfiguration configuration = Config(
			("NetTiller:Host", "sw01.example.net"),
			("NetTiller:Activities:MaxBatchOutputLength", "5"));
		await using ServiceProvider provider = BuildWith(configuration, static builder => builder.AddNetTillerActivities("NetTiller"));

		// Act
		NetTillerOptions core = provider.GetRequiredService<IOptionsMonitor<NetTillerOptions>>().Get("NetTiller");
		NetTillerActivityOptions activity = provider.GetRequiredService<IOptionsMonitor<NetTillerActivityOptions>>().Get("NetTiller");

		// Assert
		Assert.NotNull(provider.GetRequiredKeyedService<INetTillerClient>("NetTiller"));
		Assert.Null(core.Host);
		Assert.Equal(262_144, activity.MaxBatchOutputLength);
	}

	/// <summary>
	/// Verifies that invalid options of either type fail start-up validation when it is requested, listing every problem, and that a
	/// valid configuration passes.
	/// </summary>
	[Fact]
	public async Task AddNetTillerActivities_WithSectionAndValidateOnStart_ValidatesBothOptionTypesAtStart()
	{
		// Arrange
		IConfiguration invalid = Config(
			("NetTiller:Port", "0"),
			("NetTiller:Activities:MaxOutputLength", "0"),
			("NetTiller:Activities:MaxBatchOutputLength", "0"));
		IConfiguration valid = Config(
			("NetTiller:Host", "sw01.example.net"),
			("NetTiller:Activities:MaxBatchOutputLength", "1000"));
		await using ServiceProvider invalidProvider = BuildWith(invalid, static builder => builder.AddNetTillerActivities(configurationSectionName: "NetTiller", validateOptionsOnStart: true));
		await using ServiceProvider validProvider = BuildWith(valid, static builder => builder.AddNetTillerActivities(configurationSectionName: "NetTiller", validateOptionsOnStart: true));

		// Act
		string[] failedAtStart = StartupFailures(() => invalidProvider.GetRequiredService<IStartupValidator>().Validate());
		validProvider.GetRequiredService<IStartupValidator>().Validate();

		// Assert
		string failures = string.Join("; ", failedAtStart);
		Assert.Contains("Port", failures, StringComparison.Ordinal);
		Assert.Contains("MaxOutputLength", failures, StringComparison.Ordinal);
		Assert.Contains("MaxBatchOutputLength", failures, StringComparison.Ordinal);
	}

	/// <summary>
	/// Verifies that the keyed variant validates the named instances at start and names the key.
	/// </summary>
	[Fact]
	public async Task AddNetTillerActivities_WithSectionKeyAndValidateOnStart_NamesTheKeyInTheFailure()
	{
		// Arrange
		IConfiguration invalid = Config(
			("NetTiller:Lab:HostKeyVerification", "AcceptAny"),
			("NetTiller:Lab:Activities:ActivityTimeout", "00:00:00"));
		await using ServiceProvider provider = BuildWith(invalid, static builder => builder.AddNetTillerActivities("NetTiller:Lab", "lab", validateOptionsOnStart: true), engineKey: "lab");

		// Act
		string failure = Assert.Single(StartupFailures(() => provider.GetRequiredService<IStartupValidator>().Validate()));

		// Assert
		Assert.StartsWith("[lab] ", failure, StringComparison.Ordinal);
		Assert.Contains("ActivityTimeout", failure, StringComparison.Ordinal);
	}

	/// <summary>
	/// Verifies that without start-up validation an invalid section is reported when the options are first used, not at start.
	/// </summary>
	[Fact]
	public async Task AddNetTillerActivities_WithSectionWithoutValidateOnStart_FailsOnFirstUse()
	{
		// Arrange
		IConfiguration invalid = Config(("NetTiller:Activities:MaxBatchOutputLength", "0"));
		await using ServiceProvider provider = BuildWith(invalid, static builder => builder.AddNetTillerActivities(configurationSectionName: "NetTiller"));

		// Act
		OptionsValidationException exception = Assert.Throws<OptionsValidationException>(() => provider.GetRequiredService<IOptions<NetTillerActivityOptions>>().Value);

		// Assert
		Assert.Contains("MaxBatchOutputLength", Assert.Single(exception.Failures), StringComparison.Ordinal);
	}

	/// <summary>
	/// Verifies the argument guards of the section overload.
	/// </summary>
	[Fact]
	public void AddNetTillerActivities_WithSection_ValidatesItsArguments()
	{
		// Arrange
		ServiceCollection services = new();

		// Act and Assert
		Assert.Throws<ArgumentNullException>(() => NetTillerDTFxActivitiesDurableTaskWorkerBuilderExtensions.AddNetTillerActivities(null!, configurationSectionName: "NetTiller"));
		Assert.Throws<ArgumentException>(() => services.AddDurableTaskWorker(builder => builder.AddNetTillerActivities(configurationSectionName: " ")));
		Assert.Throws<ArgumentNullException>(() => services.AddDurableTaskWorker(builder => builder.AddNetTillerActivities(configurationSectionName: null!)));
	}

	#endregion
}
