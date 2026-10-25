// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using GoldBull.NetTiller.DTFx.Harness;

using Newtonsoft.Json.Linq;

using static GoldBull.NetTiller.DTFx.NetTillerDTFxConstants;

namespace GoldBull.NetTiller.DTFx.Orchestrations;

/// <summary>
/// Verifies the read intent of a command run: the declaration of the spec reaches the command activity, and only with it is a read that timed out after a command was sent retried.
/// </summary>
/// <remarks>
/// The fake activity reports a read that never completed the way the real activity does by the intent of its request (the command activity tests pin that), so a run that loses or invents the declaration is seen.
/// </remarks>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class RunCommandsReadIntentOrchestrationTests
{
	private static readonly CommandRunSpecV2 _declaredShow = new(["show version"]) { Intent = DeviceCommandIntent.ReadOnly };

	private static string ReplyNeverCame(FakeDevice device)
		=> throw NetTillerFailure.Create(device.CommandIntents[^1] == DeviceCommandIntent.ReadOnly ? DeviceErrorCodes.TIMEOUT : DeviceErrorCodes.TIMEOUT_AFTER_CHANGE, "The read timed out.");

	private static DeviceRunInputV2 Input(CommandRunSpecV2 spec) => new(OrchestrationTestData.Target("r1"), spec) { Retry = OrchestrationTestData.FastRetry };

	private static Task<HarnessRun<DeviceRunResultV2>> RunAsync(NetTillerOrchestrationHarness harness, object input)
		=> harness.RunAsync<DeviceRunResultV2>(ORCH_DEVICE_RUN_NAME, ORCH_DEVICE_RUN_VERSION, input, TestContext.Current.CancellationToken);

	/// <summary>
	/// Verifies that a run declared as reading sends its commands again after a read that timed out, and succeeds when the next attempt gets the reply.
	/// </summary>
	/// <returns>A task that completes when the test has run.</returns>
	[Fact]
	public async Task RunCommands_DeclaredAsReading_TheReplyComesOnTheSecondAttempt_Succeeds()
	{
		// Arrange
		await using NetTillerOrchestrationHarness harness = await NetTillerOrchestrationHarness.StartAsync(cancellationToken: TestContext.Current.CancellationToken);
		FakeDevice device = harness.Fleet.Device("r1");
		device.OnCommand = (index, _) => index == 0 ? ReplyNeverCame(device) : "ok";

		// Act
		HarnessRun<DeviceRunResultV2> run = await RunAsync(harness, Input(_declaredShow));

		// Assert
		Assert.Equal(DeviceOutcome.Succeeded, run.Result.Outcome);
		Assert.Equal([DeviceCommandIntent.ReadOnly, DeviceCommandIntent.ReadOnly], device.CommandIntents);
		Assert.Equal(1, OrchestrationTestData.TimerCount(await harness.GetHistoryAsync(run.Instance)));
	}

	/// <summary>
	/// Verifies that a run declared as reading whose reply never comes is checked again only up to the attempts of its retry policy, and fails: it is never taken for a success.
	/// </summary>
	/// <returns>A task that completes when the test has run.</returns>
	[Fact]
	public async Task RunCommands_DeclaredAsReading_TheReplyNeverComes_FailsAfterTheAttemptsOfThePolicy()
	{
		// Arrange
		await using NetTillerOrchestrationHarness harness = await NetTillerOrchestrationHarness.StartAsync(cancellationToken: TestContext.Current.CancellationToken);
		FakeDevice device = harness.Fleet.Device("r1");
		device.OnCommand = (_, _) => ReplyNeverCame(device);

		// Act
		HarnessRun<DeviceRunResultV2> run = await RunAsync(harness, Input(_declaredShow));

		// Assert
		Assert.Equal(DeviceOutcome.Failed, run.Result.Outcome);
		Assert.Equal(DeviceErrorCodes.TIMEOUT, run.Result.ErrorCode);
		Assert.Null(run.Result.Commands);
		Assert.Equal([DeviceCommandIntent.ReadOnly, DeviceCommandIntent.ReadOnly, DeviceCommandIntent.ReadOnly], device.CommandIntents);
	}

	/// <summary>
	/// Verifies that the intent is never inferred: a run of a show command that does not declare it is sent once.
	/// </summary>
	/// <returns>A task that completes when the test has run.</returns>
	[Fact]
	public async Task RunCommands_NotDeclared_AShowCommandThatTimesOut_IsNotSentAgain()
	{
		// Arrange
		await using NetTillerOrchestrationHarness harness = await NetTillerOrchestrationHarness.StartAsync(cancellationToken: TestContext.Current.CancellationToken);
		FakeDevice device = harness.Fleet.Device("r1");
		device.OnCommand = (_, _) => ReplyNeverCame(device);

		// Act
		HarnessRun<DeviceRunResultV2> run = await RunAsync(harness, Input(new CommandRunSpecV2(["show version", "show clock"])));

		// Assert
		Assert.Equal(DeviceOutcome.Failed, run.Result.Outcome);
		Assert.Equal(DeviceErrorCodes.TIMEOUT_AFTER_CHANGE, run.Result.ErrorCode);
		Assert.Equal([DeviceCommandIntent.MayChange], device.CommandIntents);
		Assert.Equal(0, OrchestrationTestData.TimerCount(await harness.GetHistoryAsync(run.Instance)));
	}

	/// <summary>
	/// Verifies that every device of a fleet run gets the declaration, with and without outputs, across the executions of a run that continues as new.
	/// </summary>
	/// <param name="includeOutputs">Whether the fleet keeps the outputs, which decides whether it rewrites the options of the spec.</param>
	/// <returns>A task that completes when the test has run.</returns>
	[Theory]
	[InlineData(false)]
	[InlineData(true)]
	public async Task FleetRun_DeclaredAsReading_EveryDeviceGetsTheDeclaration(bool includeOutputs)
	{
		// Arrange
		await using NetTillerOrchestrationHarness harness = await NetTillerOrchestrationHarness.StartAsync(cancellationToken: TestContext.Current.CancellationToken);
		DeviceTargetV2[] targets = OrchestrationTestData.Targets(3);
		FleetRunInputV2 input = new(targets, _declaredShow) { MaxParallel = 1, ContinueAsNewEvery = 1, IncludeOutputs = includeOutputs };

		// Act
		HarnessRun<FleetResultV2> run = await harness.RunAsync<FleetResultV2>(ORCH_FLEET_RUN_NAME, ORCH_FLEET_RUN_VERSION, input, TestContext.Current.CancellationToken);

		// Assert
		Assert.Equal(3, run.Result.Summary.Succeeded);
		Assert.All(targets, target => Assert.Equal([DeviceCommandIntent.ReadOnly], harness.Fleet.Device(target.Host).CommandIntents));
	}

	/// <summary>
	/// Verifies that a run input persisted without the intent, as it was written before the member existed, replays as a run that may change the device: its timed-out command is not sent again.
	/// </summary>
	/// <returns>A task that completes when the test has run.</returns>
	[Fact]
	public async Task RunCommands_InputPersistedWithoutTheIntent_ReplaysAsMayChange()
	{
		// Arrange
		await using NetTillerOrchestrationHarness harness = await NetTillerOrchestrationHarness.StartAsync(cancellationToken: TestContext.Current.CancellationToken);
		FakeDevice device = harness.Fleet.Device("r1");
		device.OnCommand = (_, _) => ReplyNeverCame(device);
		JObject persisted = JObject.Parse("""{"target":{"name":"r1","host":"r1"},"spec":{"commands":["show version"],"stopOnError":true}}""");

		// Act
		HarnessRun<DeviceRunResultV2> run = await RunAsync(harness, persisted);

		// Assert
		Assert.Equal(DeviceOutcome.Failed, run.Result.Outcome);
		Assert.Equal(DeviceErrorCodes.TIMEOUT_AFTER_CHANGE, run.Result.ErrorCode);
		Assert.Equal([DeviceCommandIntent.MayChange], device.CommandIntents);
	}
}
