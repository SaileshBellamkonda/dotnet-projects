// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Workflow.Steps;

public sealed partial class NetTillerStepRegistrationTests
{
	#region Resolution

	/// <summary>
	/// Verifies that the unkeyed steps resolve with the unnamed options and the unkeyed client.
	/// </summary>
	[Fact]
	public async Task Unkeyed_ResolvesWithUnnamedOptionsAndClient()
	{
		// Arrange
		FakeNetTillerClient client = new();
		ServiceCollection services = new();
		services.AddSingleton(AllDrivers.Registry);
		services.AddSingleton<INetTillerClient>(client);
		services.Configure<NetTillerOptions>(o => o.Host = "default-host");
		NetTillerStepRegistration.AddStepServices(services, null);
		await using ServiceProvider provider = services.BuildServiceProvider();

		// Act
		INetTillerCommandSteps commands = provider.GetRequiredService<INetTillerCommandSteps>();
		await commands.SendCommandV2Async(new DeviceCommandRequestV2("show clock"), TestContext.Current.CancellationToken).ConfigureAwait(true);

		// Assert
		Assert.IsType<NetTillerCommandSteps>(commands);
		Assert.IsType<NetTillerConfigSteps>(provider.GetRequiredService<INetTillerConfigSteps>());
		Assert.IsType<NetTillerFileSteps>(provider.GetRequiredService<INetTillerFileSteps>());
		Assert.Equal("default-host", Assert.Single(client.Commands).Target.Host);
	}

	/// <summary>
	/// Verifies that a keyed registration reads the options named by the key and the client registered under it,
	/// and coexists with an unkeyed registration without crossing over.
	/// </summary>
	[Fact]
	public async Task Keyed_ResolvesWithNamedOptionsAndKeyedClient_AndCoexistsWithUnkeyed()
	{
		// Arrange
		FakeNetTillerClient defaultClient = new();
		FakeNetTillerClient labClient = new();
		FakeNetTillerClient prodClient = new();
		ServiceCollection services = new();
		services.AddSingleton(AllDrivers.Registry);
		services.AddSingleton<INetTillerClient>(defaultClient);
		services.AddKeyedSingleton<INetTillerClient>("lab", labClient);
		services.AddKeyedSingleton<INetTillerClient>("prod", prodClient);
		services.Configure<NetTillerOptions>(o => o.Host = "default-host");
		services.Configure<NetTillerOptions>("lab", o => o.Host = "lab-host");
		services.Configure<NetTillerOptions>("prod", o => o.Host = "prod-host");
		NetTillerStepRegistration.AddStepServices(services, null);
		NetTillerStepRegistration.AddStepServices(services, "lab");
		NetTillerStepRegistration.AddStepServices(services, "prod");
		await using ServiceProvider provider = services.BuildServiceProvider();

		// Act
		await provider.GetRequiredService<INetTillerCommandSteps>().SendCommandV2Async(new DeviceCommandRequestV2("a"), TestContext.Current.CancellationToken).ConfigureAwait(true);
		await provider.GetRequiredKeyedService<INetTillerCommandSteps>("lab").SendCommandV2Async(new DeviceCommandRequestV2("b"), TestContext.Current.CancellationToken).ConfigureAwait(true);
		await provider.GetRequiredKeyedService<INetTillerCommandSteps>("prod").SendCommandV2Async(new DeviceCommandRequestV2("c"), TestContext.Current.CancellationToken).ConfigureAwait(true);

		// Assert
		Assert.Equal(("default-host", "a"), (defaultClient.Commands.Single().Target.Host, defaultClient.Commands.Single().Command));
		Assert.Equal(("lab-host", "b"), (labClient.Commands.Single().Target.Host, labClient.Commands.Single().Command));
		Assert.Equal(("prod-host", "c"), (prodClient.Commands.Single().Target.Host, prodClient.Commands.Single().Command));
	}

	/// <summary>
	/// Verifies that the registration asks the secrets contributors of the credential domain (the unkeyed ones for an unkeyed registration, the ones registered under the key for a keyed one) and scrubs their
	/// secrets from a failure, without crossing from one domain to the other.
	/// </summary>
	[Fact]
	public async Task Resolution_ScrubsTheSecretsOfTheContributorsOfItsOwnDomain()
	{
		// Arrange
		FakeNetTillerClient failing = new() { OnSendCommand = static (_, _, _) => Task.FromException<CommandResult>(new DeviceConnectionException("bastion refused default-jump-secret and lab-jump-secret")) };
		ServiceCollection services = new();
		services.AddSingleton(AllDrivers.Registry);
		services.AddSingleton<INetTillerClient>(failing);
		services.AddKeyedSingleton<INetTillerClient>("lab", failing);
		services.Configure<NetTillerOptions>(o => o.Host = "default-host");
		services.Configure<NetTillerOptions>("lab", o => o.Host = "lab-host");
		services.AddSingleton<ISecretsContributor>(new FixedSecretsContributor("default-jump-secret"));
		services.AddKeyedSingleton<ISecretsContributor>("lab", new FixedSecretsContributor("lab-jump-secret"));
		NetTillerStepRegistration.AddStepServices(services, null);
		NetTillerStepRegistration.AddStepServices(services, "lab");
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
	/// Verifies that every contributor of the domain is asked, that the secrets of all of them are scrubbed, and that a keyed domain does not fall back to the contributors of the default one.
	/// </summary>
	[Fact]
	public async Task Resolution_AsksEveryContributorOfTheDomain_AndNeverTheOnesOfAnotherDomain()
	{
		// Arrange
		FakeNetTillerClient failing = new() { OnSendCommand = static (_, _, _) => Task.FromException<CommandResult>(new DeviceConnectionException("refused first-secret second-secret default-only-secret")) };
		FixedSecretsContributor defaultOnly = new("default-only-secret");
		ServiceCollection services = new();
		services.AddSingleton(AllDrivers.Registry);
		services.AddKeyedSingleton<INetTillerClient>("lab", failing);
		services.Configure<NetTillerOptions>("lab", o => o.Host = "lab-host");
		services.AddSingleton<ISecretsContributor>(defaultOnly);
		services.AddKeyedSingleton<ISecretsContributor>("lab", new FixedSecretsContributor("first-secret"));
		services.AddKeyedSingleton<ISecretsContributor>("lab", new FixedSecretsContributor("second-secret", null));
		NetTillerStepRegistration.AddStepServices(services, "lab");
		await using ServiceProvider provider = services.BuildServiceProvider();

		// Act
		StepFailureException failure = await Assert.ThrowsAsync<StepFailureException>(() => provider.GetRequiredKeyedService<INetTillerCommandSteps>("lab").SendCommandV2Async(new DeviceCommandRequestV2("show clock"), TestContext.Current.CancellationToken)).ConfigureAwait(true);

		// Assert
		Assert.Equal("[NT:ConnectFailed] refused *** *** default-only-secret", failure.Message);
		Assert.Equal(0, defaultOnly.Calls);
	}

	/// <summary>
	/// Verifies that the contributors are asked each time the steps are resolved and not once at registration, so a value they supply later is scrubbed by the next resolution.
	/// </summary>
	[Fact]
	public async Task Resolution_AsksTheContributorsAgainOnEveryResolution()
	{
		// Arrange
		FakeNetTillerClient failing = new() { OnSendCommand = static (_, _, _) => Task.FromException<CommandResult>(new DeviceConnectionException("refused rotated-secret")) };
		FixedSecretsContributor contributor = new("original-secret");
		ServiceCollection services = new();
		services.AddSingleton(AllDrivers.Registry);
		services.AddSingleton<INetTillerClient>(failing);
		services.Configure<NetTillerOptions>(o => o.Host = "default-host");
		services.AddSingleton<ISecretsContributor>(contributor);
		NetTillerStepRegistration.AddStepServices(services, null);
		await using ServiceProvider provider = services.BuildServiceProvider();
		DeviceCommandRequestV2 request = new("show clock");

		// Act
		StepFailureException before = await Assert.ThrowsAsync<StepFailureException>(() => provider.GetRequiredService<INetTillerCommandSteps>().SendCommandV2Async(request, TestContext.Current.CancellationToken)).ConfigureAwait(true);
		contributor.Secrets = ["rotated-secret"];
		StepFailureException after = await Assert.ThrowsAsync<StepFailureException>(() => provider.GetRequiredService<INetTillerCommandSteps>().SendCommandV2Async(request, TestContext.Current.CancellationToken)).ConfigureAwait(true);

		// Assert
		Assert.Equal("[NT:ConnectFailed] refused rotated-secret", before.Message);
		Assert.Equal("[NT:ConnectFailed] refused ***", after.Message);
		Assert.Equal(2, contributor.Calls);
	}

	/// <summary>
	/// Verifies that a registration without any contributor still resolves (a domain whose protocol has no secrets registers none) and scrubs the Core secrets.
	/// </summary>
	[Fact]
	public async Task Resolution_WithoutContributors_StillResolvesAndScrubsTheCoreSecrets()
	{
		// Arrange
		FakeNetTillerClient failing = new() { OnSendCommand = static (_, _, _) => Task.FromException<CommandResult>(new DeviceConnectionException($"refused {TestHarness.PASSWORD}")) };
		ServiceCollection services = new();
		services.AddSingleton(AllDrivers.Registry);
		services.AddSingleton<INetTillerClient>(failing);
		services.Configure<NetTillerOptions>(o =>
		{
			o.Host = "default-host";
			o.Password = TestHarness.PASSWORD;
		});
		NetTillerStepRegistration.AddStepServices(services, null);
		await using ServiceProvider provider = services.BuildServiceProvider();

		// Act
		StepFailureException failure = await Assert.ThrowsAsync<StepFailureException>(() => provider.GetRequiredService<INetTillerCommandSteps>().SendCommandV2Async(new DeviceCommandRequestV2("show clock"), TestContext.Current.CancellationToken)).ConfigureAwait(true);

		// Assert
		Assert.Equal("[NT:ConnectFailed] refused ***", failure.Message);
	}

	/// <summary>
	/// Verifies that a keyed-only registration does not answer for the unkeyed interfaces.
	/// </summary>
	[Fact]
	public void Keyed_DoesNotResolveUnkeyed()
	{
		// Arrange
		ServiceCollection services = new();
		services.AddSingleton(AllDrivers.Registry);
		services.AddKeyedSingleton<INetTillerClient>("lab", new FakeNetTillerClient());
		NetTillerStepRegistration.AddStepServices(services, "lab");
		using ServiceProvider provider = services.BuildServiceProvider();

		// Act and Assert
		Assert.Null(provider.GetService<INetTillerCommandSteps>());
		Assert.NotNull(provider.GetKeyedService<INetTillerCommandSteps>("lab"));
		Assert.Null(provider.GetKeyedService<INetTillerCommandSteps>("other"));
	}

	/// <summary>
	/// Verifies that step options are read under the service key: a keyed override policy applies only to its own key.
	/// </summary>
	[Fact]
	public async Task Keyed_StepOptionsAreReadByName()
	{
		// Arrange
		ServiceCollection services = new();
		services.AddSingleton(AllDrivers.Registry);
		services.AddSingleton<INetTillerClient>(new FakeNetTillerClient());
		services.AddKeyedSingleton<INetTillerClient>("locked", new FakeNetTillerClient());
		services.Configure<NetTillerOptions>(o => o.Host = "h");
		services.Configure<NetTillerOptions>("locked", o => o.Host = "h");
		services.Configure<NetTillerStepOptions>(o => o.AllowRequestConnectionOverride = true);
		services.Configure<NetTillerStepOptions>("locked", o => o.AllowRequestConnectionOverride = false);
		NetTillerStepRegistration.AddStepServices(services, null);
		NetTillerStepRegistration.AddStepServices(services, "locked");
		await using ServiceProvider provider = services.BuildServiceProvider();
		DeviceCommandRequestV2 request = new("x", new DeviceConnectionOverrideV2("other"));

		// Act
		await provider.GetRequiredService<INetTillerCommandSteps>().SendCommandV2Async(request, TestContext.Current.CancellationToken).ConfigureAwait(true);
		StepFailureException failure = await Assert.ThrowsAsync<StepFailureException>(() => provider.GetRequiredKeyedService<INetTillerCommandSteps>("locked").SendCommandV2Async(request, TestContext.Current.CancellationToken)).ConfigureAwait(true);

		// Assert
		Assert.StartsWith("[NT:Unsupported]", failure.Message, StringComparison.Ordinal);
	}

	/// <summary>
	/// Verifies that invalid step options for a key fail when the steps are resolved, through the registered validator.
	/// </summary>
	[Fact]
	public void Keyed_InvalidStepOptions_FailValidationOnResolve()
	{
		// Arrange
		ServiceCollection services = new();
		services.AddKeyedSingleton<INetTillerClient>("bad", new FakeNetTillerClient());
		services.Configure<NetTillerStepOptions>("bad", o => o.StepTimeout = TimeSpan.Zero);
		NetTillerStepRegistration.AddStepServices(services, "bad");
		using ServiceProvider provider = services.BuildServiceProvider();

		// Act
		OptionsValidationException exception = Assert.Throws<OptionsValidationException>(() => provider.GetRequiredKeyedService<INetTillerCommandSteps>("bad"));

		// Assert
		Assert.Contains("StepTimeout", exception.Message, StringComparison.Ordinal);
	}

	/// <summary>
	/// Verifies that a registered parser, meter factory, and time provider are picked up, while none of them is required.
	/// </summary>
	[Fact]
	public async Task OptionalServices_AreUsedWhenRegistered()
	{
		// Arrange
		FakeNetTillerClient client = new() { OnSendCommand = (_, command, _) => Task.FromResult(new CommandResult { Command = command, Output = "raw" }) };
		FakeCliOutputParser parser = new((_, _, _, _) => new ParseOutcome(ParseStatus.Parsed, []));
		using TestMeterFactory meterFactory = new();
		ServiceCollection services = new();
		services.AddSingleton(AllDrivers.Registry);
		services.AddSingleton<INetTillerClient>(client);
		services.AddSingleton<ICliOutputParser>(parser);
		services.AddSingleton<IMeterFactory>(meterFactory);
		services.AddSingleton<TimeProvider>(new ManualTimeProvider());
		services.Configure<NetTillerOptions>(o => o.Host = "h");
		NetTillerStepRegistration.AddStepServices(services, null);
		await using ServiceProvider provider = services.BuildServiceProvider();

		// Act
		DeviceCommandResultV2 result = await provider.GetRequiredService<INetTillerCommandSteps>()
			.SendCommandV2Async(new DeviceCommandRequestV2("show x") { Options = DeviceCommandOptions.ParseOutput }, TestContext.Current.CancellationToken).ConfigureAwait(true);

		// Assert
		Assert.Single(parser.Calls);
		Assert.NotNull(result.Parsed);
		Assert.Single(meterFactory.Meters);
	}

	/// <summary>
	/// Verifies that resolving the steps fails clearly when no Core client is registered, rather than at call time.
	/// </summary>
	[Fact]
	public void MissingClient_FailsOnResolve()
	{
		// Arrange
		ServiceCollection services = new();
		NetTillerStepRegistration.AddStepServices(services, null);
		using ServiceProvider provider = services.BuildServiceProvider();

		// Act and Assert
		Assert.Throws<InvalidOperationException>(provider.GetRequiredService<INetTillerCommandSteps>);
	}

	#endregion
}
