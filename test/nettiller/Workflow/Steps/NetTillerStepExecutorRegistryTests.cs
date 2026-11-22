// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Workflow.Steps;

/// <summary>
/// Tests of the driver registry of the step executor: the executor has no registry of its own to fall back to, so it is refused without one, and the steps consult the registry it was given and no other.
/// </summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class NetTillerStepExecutorRegistryTests
{
	private const string NO_REGISTRY = "The step executor needs a driver registry, and none was given. Register the drivers of the host through the driver configuration (ConfigureDrivers) of the NetTiller builder.";

	private static DeviceDriverRegistry StubRegistry()
	{
		PlatformDescriptor stub = new() { Name = "stub_os", TemplatePlatform = "stub_template" };
		return TestRegistries.Build(drivers => drivers.AddDriver(stub, () => new DescriptorDriver(stub)));
	}

	/// <summary>
	/// Verifies that an executor built without a registry is refused with the fixed text, and that no registry of built-in drivers takes its place.
	/// </summary>
	[Fact]
	public void Constructor_WithoutARegistry_IsRefusedWithTheFixedText()
	{
		// Arrange & Act
		InvalidOperationException failure = Assert.Throws<InvalidOperationException>(() => new NetTillerStepExecutor(TestHarness.StepOptions(), TestHarness.CoreOptions(), registry: null));

		// Assert
		Assert.Equal(NO_REGISTRY, failure.Message);
	}

	/// <summary>
	/// Verifies that the refusal of a missing registry comes before anything else is asked of the credential domain: the secrets contributors are not asked for the secrets of an executor that cannot exist.
	/// </summary>
	[Fact]
	public void Constructor_WithoutARegistry_IsRefusedBeforeTheSecretsContributorsAreAsked()
	{
		// Arrange
		FixedSecretsContributor contributor = new("jump-secret");

		// Act
		_ = Assert.Throws<InvalidOperationException>(() => new NetTillerStepExecutor(TestHarness.StepOptions(), TestHarness.CoreOptions(), registry: null, secretsContributors: [contributor]));

		// Assert
		Assert.Equal(0, contributor.Calls);
	}

	/// <summary>
	/// Verifies that the executor carries the registry it was given, a registry that holds a stub driver and not the one of the built-in drivers.
	/// </summary>
	[Fact]
	public void Registry_IsTheOneTheExecutorWasGiven()
	{
		// Arrange
		DeviceDriverRegistry registry = StubRegistry();

		// Act
		NetTillerStepExecutor executor = TestHarness.Executor(registry: registry);

		// Assert
		Assert.Same(registry, executor.Registry);
		Assert.True(executor.Registry.IsSupported("stub_os"));
	}

	/// <summary>
	/// Verifies that the command steps name the parser platform with the driver of the registry the executor was given: the stub driver of a device type that no built-in driver serves gives its own template platform.
	/// </summary>
	[Fact]
	public async Task SendCommandV2Async_ParseOutput_UsesTheStubDriverOfTheRegistryOfTheExecutor()
	{
		// Arrange
		FakeNetTillerClient client = new() { OnSendCommand = (_, command, _) => Task.FromResult(new CommandResult { Command = command, Output = "raw text", Prompt = "r1#" }) };
		FakeCliOutputParser parser = new((_, _, _, _) => new ParseOutcome(ParseStatus.TemplateNotFound, [], "no template"));
		NetTillerCommandSteps steps = TestHarness.Commands(client, parser, coreOptions: TestHarness.CoreOptions(o => o.DeviceType = "stub_os"), registry: StubRegistry());

		// Act
		await steps.SendCommandV2Async(new DeviceCommandRequestV2("show version") { Options = DeviceCommandOptions.ParseOutput }, TestContext.Current.CancellationToken).ConfigureAwait(true);

		// Assert
		Assert.Equal("stub_template", Assert.Single(parser.Calls).Platform);
	}
}
