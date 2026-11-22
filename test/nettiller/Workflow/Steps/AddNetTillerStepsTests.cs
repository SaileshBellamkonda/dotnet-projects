// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using Microsoft.Extensions.Configuration;

namespace GoldBull.NetTiller.Workflow.Steps;

/// <summary>
/// Tests of the public <see cref="NetTillerWorkflowStepsWorkerBuilderExtensions.AddNetTillerSteps(IWorkflowWorkerBuilder, string?)"/> registration on a
/// real service collection and a real workflow worker builder: the Core registration, which the template engine of the host completes,
/// default and keyed resolution, and coexistence with a host that already called <c>AddNetTiller</c>.
/// </summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed partial class AddNetTillerStepsTests
{
	private static readonly Type[] _stepInterfaces = [typeof(INetTillerCommandSteps), typeof(INetTillerConfigSteps), typeof(INetTillerFileSteps)];

	private static int Count(IServiceCollection services, Type serviceType, object? key = null)
		=> services.Count(d => d.ServiceType == serviceType && (key is null ? !d.IsKeyedService : d.IsKeyedService && Equals(d.ServiceKey, key)));

	// These tests do not connect, so no transport (SSH or Telnet) is added: a host is all a credential domain needs here.
	private static void HostAt(NetTillerOptions options, string host) => options.Host = host;

	// The SSH options are validated whenever they are read, so a strict host key check would need a pin for the jump host; these tests do not connect.
	private static void ViaJumpHost(SshOptions options, string jumpPassword)
	{
		options.HostKeyVerification = SshHostKeyVerificationMode.AcceptAny;
		options.JumpHost = new SshJumpHostOptions { Host = "bastion", Username = "jump", Password = jumpPassword };
	}

	// Core keeps some shared services internal; they are identified by name.
	private static int CountByName(IServiceCollection services, string typeName)
		=> services.Count(d => string.Equals(d.ServiceType.Name, typeName, StringComparison.Ordinal));

	#region Default registration

	/// <summary>
	/// Verifies that a host that calls the step registration and selects the TextExtract engine gets a working Core client, the parser of the engine, and the three step classes.
	/// </summary>
	[Fact]
	public async Task AddNetTillerSteps_WithTheEngineVerb_ResolvesTheClientTheParserAndTheSteps()
	{
		// Arrange
		ServiceCollection services = new();
		services.Configure<NetTillerOptions>(o => HostAt(o, "default-host"));
		services.AddWorkflowWorker(builder => builder.AddNetTillerSteps());
		_ = services.AddNetTiller().UseTextExtractTemplates(static _ => { });
		await using ServiceProvider provider = services.BuildServiceProvider(validateScopes: true);

		// Act
		INetTillerClient client = provider.GetRequiredService<INetTillerClient>();
		ICliOutputParser? parser = provider.GetService<ICliOutputParser>();

		// Assert
		Assert.Same(client, provider.GetRequiredService<INetTillerClient>());
		Assert.NotNull(parser);
		Assert.Equal("TemplateEngineRouter", parser.GetType().Name);
		Assert.IsType<NetTillerCommandSteps>(provider.GetRequiredService<INetTillerCommandSteps>());
		Assert.IsType<NetTillerConfigSteps>(provider.GetRequiredService<INetTillerConfigSteps>());
		Assert.IsType<NetTillerFileSteps>(provider.GetRequiredService<INetTillerFileSteps>());
	}

	/// <summary>
	/// Verifies that the default templates work through the parser of the engine, so <c>ParseOutput</c> works for a <c>cisco_ios</c> output once the host selected the engine, added the default templates and registered the default drivers.
	/// </summary>
	[Fact]
	public async Task AddNetTillerSteps_WithTheEngineVerbAndTheDefaultTemplates_ParsesACiscoIosOutput()
	{
		// Arrange
		ServiceCollection services = new();
		services.AddWorkflowWorker(builder => builder.AddNetTillerSteps());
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
	public async Task AddNetTillerSteps_WithTheEngineVerbAlone_FindsNoTemplateForACiscoIosOutput()
	{
		// Arrange
		ServiceCollection services = new();
		services.AddWorkflowWorker(builder => builder.AddNetTillerSteps());
		_ = services.AddNetTillerWithDefaultDrivers(configure: null).UseTextExtractTemplates(static _ => { });
		await using ServiceProvider provider = services.BuildServiceProvider();
		ICliOutputParser parser = provider.GetRequiredService<ICliOutputParser>();

		// Act
		ParseOutcome outcome = parser.TryParse("cisco_ios", "show ip interface brief", "Interface              IP-Address      OK? Method Status                Protocol\nGigabitEthernet0/0     10.0.0.1        YES NVRAM  up                    up\n", cancellationToken: TestContext.Current.CancellationToken);

		// Assert
		Assert.Equal(ParseStatus.TemplateNotFound, outcome.Status);
		Assert.Empty(outcome.Records);
	}

	/// <summary>
	/// Verifies that the registered parser looks a platform up as written, and that the command steps ask it for the platforms of a <c>cisco_xe</c> device one after the other, so the output
	/// that only the <c>cisco_ios</c> templates parse is found without a retry inside the parser.
	/// </summary>
	[Fact]
	public async Task AddNetTillerSteps_WithTheEngineVerb_TheStepsAskForTheCiscoIosPlatformAfterCiscoXe()
	{
		// Arrange
		const string COMMAND = "show ip interface brief";
		const string OUTPUT = "Interface              IP-Address      OK? Method Status                Protocol\nGigabitEthernet0/0     10.0.0.1        YES NVRAM  up                    up\n";
		FakeNetTillerClient client = new() { OnSendCommand = (_, command, _) => Task.FromResult(new CommandResult { Command = command, Output = OUTPUT, Prompt = "r1#" }) };
		ServiceCollection services = new();
		services.AddSingleton<INetTillerClient>(client);
		services.AddNetTillerWithDefaultDrivers(o =>
		{
			o.Host = "host-from-app";
			o.DeviceType = "cisco_xe";
		}).UseTextExtractTemplates(static templates => templates.AddDefaultTemplates());
		services.AddWorkflowWorker(builder => builder.AddNetTillerSteps());
		await using ServiceProvider provider = services.BuildServiceProvider();
		ICliOutputParser parser = provider.GetRequiredService<ICliOutputParser>();
		INetTillerCommandSteps steps = provider.GetRequiredService<INetTillerCommandSteps>();

		// Act
		ParseOutcome direct = parser.TryParse("cisco_xe", COMMAND, OUTPUT, cancellationToken: TestContext.Current.CancellationToken);
		DeviceCommandResultV2 result = await steps.SendCommandV2Async(new DeviceCommandRequestV2(COMMAND) { Options = DeviceCommandOptions.ParseOutput }, TestContext.Current.CancellationToken).ConfigureAwait(true);

		// Assert
		Assert.Equal(ParseStatus.TemplateNotFound, direct.Status);
		Assert.True(result.IsSuccess());
		Assert.NotEmpty(result.Parsed!);
	}

	#endregion

	#region Keyed registration

	/// <summary>
	/// Verifies that a keyed registration resolves the keyed client and steps and the shared parser, and leaves the unkeyed services unregistered.
	/// </summary>
	[Fact]
	public async Task AddNetTillerSteps_Keyed_ResolvesKeyedClientAndStepsWithTheSharedParser()
	{
		// Arrange
		ServiceCollection services = new();
		services.Configure<NetTillerOptions>("lab", o => HostAt(o, "lab-host"));
		services.AddWorkflowWorker(builder => builder.AddNetTillerSteps("lab"));
		_ = services.AddNetTiller(serviceKey: "lab").UseTextExtractTemplates(static _ => { });
		await using ServiceProvider provider = services.BuildServiceProvider(validateScopes: true);

		// Act
		INetTillerClient client = provider.GetRequiredKeyedService<INetTillerClient>("lab");

		// Assert
		Assert.Same(client, provider.GetRequiredKeyedService<INetTillerClient>("lab"));
		Assert.NotNull(provider.GetService<ICliOutputParser>());
		Assert.IsType<NetTillerCommandSteps>(provider.GetRequiredKeyedService<INetTillerCommandSteps>("lab"));
		Assert.IsType<NetTillerConfigSteps>(provider.GetRequiredKeyedService<INetTillerConfigSteps>("lab"));
		Assert.IsType<NetTillerFileSteps>(provider.GetRequiredKeyedService<INetTillerFileSteps>("lab"));
		Assert.Null(provider.GetService<INetTillerClient>());
		Assert.Null(provider.GetService<INetTillerCommandSteps>());
	}

	/// <summary>
	/// Verifies that the default and two keyed credential domains register side by side, each with its own client, session factory and steps, and share one parser and one device lease coordinator.
	/// </summary>
	[Fact]
	public async Task AddNetTillerSteps_DefaultAndKeyed_AreIndependentAndShareTheParser()
	{
		// Arrange
		ServiceCollection services = new();
		services.AddWorkflowWorker(builder =>
		{
			builder.AddNetTillerSteps();
			builder.AddNetTillerSteps("lab");
			builder.AddNetTillerSteps("prod");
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
		Assert.Equal(1, Count(services, typeof(NetTillerStepTelemetry)));
		Assert.Equal(1, Count(services, typeof(IDeviceLeaseCoordinator)));
		Assert.Equal(1, Count(services, typeof(IDeviceSessionFactory)));
		Assert.Equal(1, Count(services, typeof(IDeviceSessionFactory), "lab"));
		Assert.Equal(1, Count(services, typeof(IDeviceSessionFactory), "prod"));
		foreach (Type stepInterface in _stepInterfaces)
		{
			Assert.Equal(1, Count(services, stepInterface));
			Assert.Equal(1, Count(services, stepInterface, "lab"));
			Assert.Equal(1, Count(services, stepInterface, "prod"));
		}
	}

	#endregion

	#region Coexistence with a host that already called AddNetTiller

	/// <summary>
	/// Verifies, through the real <c>UseSshProtocol</c> registration of two credential domains, that the steps scrub the jump-host secrets of the SSH options of their own domain, and
	/// of no other: the options are read under the name the SSH package registers them under.
	/// </summary>
	[Fact]
	public async Task AddNetTillerSteps_AfterAddNetTillerAndUseSshProtocol_ScrubsTheJumpHostSecretsOfItsOwnDomain()
	{
		// Arrange
		FakeNetTillerClient failing = new() { OnSendCommand = static (_, _, _) => Task.FromException<CommandResult>(new DeviceConnectionException("bastion refused default-jump-secret and lab-jump-secret")) };
		ServiceCollection services = new();
		services.AddSingleton<INetTillerClient>(failing);
		services.AddKeyedSingleton<INetTillerClient>("lab", failing);
		services.AddNetTillerWithDefaultDrivers(o => HostAt(o, "default-host"))
			.UseSshProtocol(o => ViaJumpHost(o, "default-jump-secret"));
		services.AddNetTiller(o => HostAt(o, "lab-host"), serviceKey: "lab")
			.UseSshProtocol(o => ViaJumpHost(o, "lab-jump-secret"));
		services.AddWorkflowWorker(builder =>
		{
			builder.AddNetTillerSteps();
			builder.AddNetTillerSteps("lab");
		});
		await using ServiceProvider provider = services.BuildServiceProvider();
		DeviceCommandRequestV2 request = new("show clock");

		// Act
		StepFailureException defaultFailure = await Assert.ThrowsAsync<StepFailureException>(() => provider.GetRequiredService<INetTillerCommandSteps>().SendCommandV2Async(request, TestContext.Current.CancellationToken)).ConfigureAwait(true);
		StepFailureException labFailure = await Assert.ThrowsAsync<StepFailureException>(() => provider.GetRequiredKeyedService<INetTillerCommandSteps>("lab").SendCommandV2Async(request, TestContext.Current.CancellationToken)).ConfigureAwait(true);

		// Assert
		Assert.Equal("[NT:ConnectFailed] bastion refused *** and lab-jump-secret", defaultFailure.Message);
		Assert.Equal("[NT:ConnectFailed] bastion refused default-jump-secret and ***", labFailure.Message);
	}

	/// <summary>
	/// Verifies the documented way to customize the driver registry of a host that registers its steps first: a separate
	/// <c>AddNetTiller(...).ConfigureDrivers(...)</c> call made afterwards still reaches the one registry the steps and the client use.
	/// </summary>
	[Fact]
	public async Task AddNetTillerSteps_ThenConfigureDrivers_CustomizesTheSharedRegistry()
	{
		// Arrange
		ServiceCollection services = new();
		services.AddWorkflowWorker(builder => builder.AddNetTillerSteps());

		// Act
		services.AddNetTillerWithDefaultDrivers(configure: null).ConfigureDrivers(static drivers => drivers.UpdateLinuxDriver(static options => options.RunningConfigCommand = "cat /etc/hostname"));
		await using ServiceProvider provider = services.BuildServiceProvider();
		DeviceDriverRegistry registry = provider.GetRequiredService<DeviceDriverRegistry>();

		// Assert
		Assert.Equal("cat /etc/hostname", registry.Resolve("linux").GetConfigCommand(ConfigSource.Running));
				Assert.NotNull(provider.GetRequiredService<INetTillerConfigSteps>());
	}

	/// <summary>
	/// Verifies that a keyed <c>AddNetTiller</c> call made first, and a parser the host registered itself, are both kept: nothing is duplicated and the host's parser wins.
	/// </summary>
	[Fact]
	public async Task AddNetTillerSteps_AfterAKeyedAddNetTillerAndACustomParser_KeepsBoth()
	{
		// Arrange
		FakeCliOutputParser custom = new((_, _, _, _) => new ParseOutcome(ParseStatus.TemplateNotFound, []));
		ServiceCollection services = new();
		services.AddNetTillerWithDefaultDrivers(configure: null, serviceKey: "lab");
		services.AddSingleton<ICliOutputParser>(custom);

		// Act
		services.AddWorkflowWorker(builder => builder.AddNetTillerSteps("lab"));
		await using ServiceProvider provider = services.BuildServiceProvider();

		// Assert
		Assert.Equal(1, Count(services, typeof(INetTillerClient), "lab"));
		Assert.Equal(1, Count(services, typeof(ICliOutputParser)));
		Assert.Same(custom, provider.GetRequiredService<ICliOutputParser>());
		Assert.NotNull(provider.GetRequiredKeyedService<INetTillerCommandSteps>("lab"));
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

	private static ServiceProvider BuildWith(IConfiguration configuration, Action<IWorkflowWorkerBuilder> register, string? engineKey = null)
	{
		ServiceCollection services = new();
		services.AddSingleton(configuration);
		services.AddWorkflowWorker(register);

		// The steps register no parser and no driver: the host chooses a template engine and the drivers it needs.
		_ = services.AddNetTillerWithDefaultDrivers(serviceKey: engineKey).UseTextExtractTemplates(static _ => { });
		return services.BuildServiceProvider(validateScopes: true);
	}

	/// <summary>
	/// Verifies that the section overload binds <see cref="NetTillerOptions"/> from the section and <see cref="NetTillerStepOptions"/> from
	/// its <c>Steps</c> child, and registers the client and steps.
	/// </summary>
	[Fact]
	public async Task AddNetTillerSteps_WithSection_BindsBothOptionTypes()
	{
		// Arrange
		IConfiguration configuration = Config(
			("NetTiller:Host", "sw01.example.net"),
			("NetTiller:DeviceType", "cisco_ios"),
			("NetTiller:Username", "automation"),
			("NetTiller:Steps:StepTimeout", "00:02:00"),
			("NetTiller:Steps:MaxBatchOutputLength", "1000"),
			("NetTiller:Steps:AllowRequestConnectionOverride", "false"));
		await using ServiceProvider provider = BuildWith(configuration, static builder => builder.AddNetTillerSteps(configurationSectionName: "NetTiller"));

		// Act
		NetTillerOptions core = provider.GetRequiredService<IOptions<NetTillerOptions>>().Value;
		NetTillerStepOptions step = provider.GetRequiredService<IOptions<NetTillerStepOptions>>().Value;

		// Assert
		Assert.Equal("sw01.example.net", core.Host);
		Assert.Equal("cisco_ios", core.DeviceType);
		Assert.Equal("automation", core.Username);
		Assert.Equal(TimeSpan.FromMinutes(2), step.StepTimeout);
		Assert.Equal(1000, step.MaxBatchOutputLength);
		Assert.False(step.AllowRequestConnectionOverride);
		Assert.Equal(65_536, step.MaxOutputLength);
		Assert.NotNull(provider.GetRequiredService<INetTillerClient>());
		Assert.IsType<NetTillerCommandSteps>(provider.GetRequiredService<INetTillerCommandSteps>());
		Assert.IsType<NetTillerConfigSteps>(provider.GetRequiredService<INetTillerConfigSteps>());
		Assert.IsType<NetTillerFileSteps>(provider.GetRequiredService<INetTillerFileSteps>());
		Assert.NotNull(provider.GetService<ICliOutputParser>());
	}

	/// <summary>
	/// Verifies that a keyed section registration binds both option types into the named instances (name == key), leaves the unnamed
	/// ones untouched, and registers the keyed client and steps.
	/// </summary>
	[Fact]
	public async Task AddNetTillerSteps_WithSectionAndKey_BindsTheNamedOptions()
	{
		// Arrange
		IConfiguration configuration = Config(
			("NetTiller:Host", "default-host"),
			("NetTiller:Steps:MaxBatchOutputLength", "5"),
			("NetTiller:Lab:Host", "lab-host"),
			("NetTiller:Lab:Steps:MaxBatchOutputLength", "2000"),
			("NetTiller:Lab:Steps:StepTimeout", "00:01:30"));
		await using ServiceProvider provider = BuildWith(configuration, static builder => builder.AddNetTillerSteps("NetTiller:Lab", serviceKey: "lab"), engineKey: "lab");

		// Act
		NetTillerOptions core = provider.GetRequiredService<IOptionsMonitor<NetTillerOptions>>().Get("lab");
		NetTillerStepOptions step = provider.GetRequiredService<IOptionsMonitor<NetTillerStepOptions>>().Get("lab");

		// Assert
		Assert.Equal("lab-host", core.Host);
		Assert.Equal(2000, step.MaxBatchOutputLength);
		Assert.Equal(TimeSpan.FromSeconds(90), step.StepTimeout);
		Assert.Null(provider.GetRequiredService<IOptions<NetTillerOptions>>().Value.Host);
		Assert.Equal(262_144, provider.GetRequiredService<IOptions<NetTillerStepOptions>>().Value.MaxBatchOutputLength);
		Assert.NotNull(provider.GetRequiredKeyedService<INetTillerClient>("lab"));
		Assert.IsType<NetTillerCommandSteps>(provider.GetRequiredKeyedService<INetTillerCommandSteps>("lab"));
		Assert.Null(provider.GetService<INetTillerClient>());
	}

	/// <summary>
	/// Verifies the overload trap: one string argument is the service key of the overload without a section, so nothing is bound, whatever
	/// the configuration holds; the section overload needs its argument named.
	/// </summary>
	[Fact]
	public async Task AddNetTillerSteps_WithOnePositionalString_IsTheServiceKeyAndBindsNothing()
	{
		// Arrange
		IConfiguration configuration = Config(
			("NetTiller:Host", "sw01.example.net"),
			("NetTiller:Steps:MaxBatchOutputLength", "5"));
		await using ServiceProvider provider = BuildWith(configuration, static builder => builder.AddNetTillerSteps("NetTiller"));

		// Act
		NetTillerOptions core = provider.GetRequiredService<IOptionsMonitor<NetTillerOptions>>().Get("NetTiller");
		NetTillerStepOptions step = provider.GetRequiredService<IOptionsMonitor<NetTillerStepOptions>>().Get("NetTiller");

		// Assert
		Assert.NotNull(provider.GetRequiredKeyedService<INetTillerClient>("NetTiller"));
		Assert.Null(core.Host);
		Assert.Equal(262_144, step.MaxBatchOutputLength);
	}

	/// <summary>
	/// Verifies that invalid options of either type fail start-up validation when it is requested, listing every problem, and that a
	/// valid configuration passes.
	/// </summary>
	[Fact]
	public async Task AddNetTillerSteps_WithSectionAndValidateOnStart_ValidatesBothOptionTypesAtStart()
	{
		// Arrange
		IConfiguration invalid = Config(
			("NetTiller:Port", "0"),
			("NetTiller:Steps:MaxOutputLength", "0"),
			("NetTiller:Steps:MaxBatchOutputLength", "0"));
		IConfiguration valid = Config(
			("NetTiller:Host", "sw01.example.net"),
			("NetTiller:Steps:MaxBatchOutputLength", "1000"));
		await using ServiceProvider invalidProvider = BuildWith(invalid, static builder => builder.AddNetTillerSteps(configurationSectionName: "NetTiller", validateOptionsOnStart: true));
		await using ServiceProvider validProvider = BuildWith(valid, static builder => builder.AddNetTillerSteps(configurationSectionName: "NetTiller", validateOptionsOnStart: true));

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
	public async Task AddNetTillerSteps_WithSectionKeyAndValidateOnStart_NamesTheKeyInTheFailure()
	{
		// Arrange
		IConfiguration invalid = Config(("NetTiller:Lab:Steps:StepTimeout", "00:00:00"));
		await using ServiceProvider provider = BuildWith(invalid, static builder => builder.AddNetTillerSteps("NetTiller:Lab", "lab", validateOptionsOnStart: true), engineKey: "lab");

		// Act
		string failure = Assert.Single(StartupFailures(() => provider.GetRequiredService<IStartupValidator>().Validate()));

		// Assert
		Assert.StartsWith("[lab] ", failure, StringComparison.Ordinal);
		Assert.Contains("StepTimeout", failure, StringComparison.Ordinal);
	}

	/// <summary>
	/// Verifies that without start-up validation an invalid section is reported when the options are first used, not at start.
	/// </summary>
	[Fact]
	public async Task AddNetTillerSteps_WithSectionWithoutValidateOnStart_FailsOnFirstUse()
	{
		// Arrange
		IConfiguration invalid = Config(("NetTiller:Steps:MaxBatchOutputLength", "0"));
		await using ServiceProvider provider = BuildWith(invalid, static builder => builder.AddNetTillerSteps(configurationSectionName: "NetTiller"));

		// Act
		OptionsValidationException exception = Assert.Throws<OptionsValidationException>(() => provider.GetRequiredService<IOptions<NetTillerStepOptions>>().Value);

		// Assert
		Assert.Contains("MaxBatchOutputLength", Assert.Single(exception.Failures), StringComparison.Ordinal);
	}

	/// <summary>
	/// Verifies the argument guards of the section overload.
	/// </summary>
	[Fact]
	public void AddNetTillerSteps_WithSection_ValidatesItsArguments()
	{
		// Arrange
		ServiceCollection services = new();

		// Act and Assert
		Assert.Throws<ArgumentNullException>(() => NetTillerWorkflowStepsWorkerBuilderExtensions.AddNetTillerSteps(null!, configurationSectionName: "NetTiller"));
		Assert.Throws<ArgumentException>(() => services.AddWorkflowWorker(builder => builder.AddNetTillerSteps(configurationSectionName: " ")));
		Assert.Throws<ArgumentNullException>(() => services.AddWorkflowWorker(builder => builder.AddNetTillerSteps(configurationSectionName: null!)));
	}

	#endregion
}
