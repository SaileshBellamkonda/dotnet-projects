// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using GoldBull.NetTiller.Workflow.Harness;
using GoldBull.NetTiller.Workflow.Planning;

using static GoldBull.NetTiller.Workflow.NetTillerWorkflowConstants;

namespace GoldBull.NetTiller.Workflow.Workflows;

/// <summary>
/// Runs the port-down workflow (diagnose, guardrails, and the shutdown/no-shutdown bounce) on the harness against a
/// fake, stateful device.
/// </summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed partial class PortDownWorkflowTests
{
	private static DeviceTargetV2 IosTarget(string name = "r1") => new(name, name, DeviceType: "cisco_ios");

	private static DeviceTargetV2 Target(string deviceType, string name = "r1") => new(name, name, DeviceType: deviceType);

	private static PortDownInputV2 InputOf(DeviceTargetV2 target, IReadOnlyList<string> interfaces, PortDownActions actions = PortDownActions.DiagnoseAndRemediate, bool dryRun = false, IReadOnlyList<string>? deny = null, IReadOnlyList<string>? allow = null) => new(target, interfaces)
	{
		Actions = actions,
		DryRun = dryRun,
		HoldDown = TimeSpan.Zero,
		BounceDelay = TimeSpan.Zero,
		RecoveryTimeout = TimeSpan.FromMilliseconds(200),
		RecoveryInterval = TimeSpan.FromMilliseconds(20),
		StabilizationPeriod = TimeSpan.Zero,
		DenyPatterns = deny,
		AllowPatterns = allow,
		Retry = NetTillerWorkflowTestData.FastRetry,
	};

	private static Task<HarnessRun<PortDownResultV2>> RunAsync(NetTillerWorkflowHarness harness, PortDownInputV2 input)
		=> harness.RunAsync<PortDownResultV2>(WORKFLOW_PORT_DOWN_NAME, WORKFLOW_PORT_DOWN_VERSION, input, TestContext.Current.CancellationToken);

	private const string DETECTED = "cisco_ios";
	private const string SEND_BATCH_STEP = "NetTiller/Command/SendBatch";
	private const string SEND_STEP = "NetTiller/Command/Send";
	private const string DETECT_STEP = "NetTiller/Device/Detect";
	private const string PROFILE_STEP = "NetTiller/Port/Profile";

	// An oper-down interface that a bounce brings back up: shutdown moves it to admin-down, no shutdown to up.
	private static void ScriptBounceToUp(FakeDevice device)
	{
		PortState state = PortState.OperDown;
		device.OnCommand = (_, _) => StatusText(state);
		device.OnSendConfig = (_, lines) =>
		{
			if (lines.Contains("shutdown"))
			{
				state = PortState.AdminDown;
			}
			else if (lines.Contains("no shutdown"))
			{
				state = PortState.Up;
			}

			return new DeviceConfigResultV2(Applied: true);
		};
	}

	// Diagnose and remediate with a short hold-down, so a run reaches every kind of call: the status batch, the diagnostics batch, the single-status re-read
	// before the bounce, and the two child config pushes.
	private static PortDownInputV2 FullPathInput(DeviceTargetV2 target)
		=> InputOf(target, ["GigabitEthernet0/1"]) with { HoldDown = TimeSpan.FromMilliseconds(10) };

	// Every step the workflow scheduled itself (not its children's), in order, with the device type its request carried in the connection override.
	private static List<ScheduledStep> ScheduledSteps(NetTillerWorkflowHarness harness, HarnessRun<PortDownResultV2> run)
		=> [.. harness.GetHistory(run.Instance).OfType<StepScheduledRecord>().Select(static scheduled => new ScheduledStep(scheduled.Name, JsonNode.Parse(scheduled.Input!)?[0]?["connection"]?["deviceType"]?.GetValue<string>()))];

	// The device type each child config push was started with, in order.
	private static List<string?> ChildPushDeviceTypes(NetTillerWorkflowHarness harness, HarnessRun<PortDownResultV2> run)
		=> [.. harness.GetHistory(run.Instance).OfType<SubWorkflowCreatedRecord>()
			.Where(static child => child.Name == WORKFLOW_CONFIG_PUSH_NAME)
			.Select(static child => JsonNode.Parse(child.Input!)?["target"]?["deviceType"]?.GetValue<string>())];

	private sealed record ScheduledStep(string Name, string? DeviceType);

	private static string StatusText(PortState state) => state switch
	{
		PortState.AdminDown => "GigabitEthernet0/1 is administratively down, line protocol is down",
		PortState.Up => "GigabitEthernet0/1 is up, line protocol is up",
		PortState.OperDown => "GigabitEthernet0/1 is up, line protocol is down (notconnect)",
		PortState.NotFound => "                                    ^\n% Invalid input detected at '^' marker.",
		_ => "GigabitEthernet0/1 is up, line protocol is up",
	};

	/// <summary>Verifies that a status read of a port whose pattern ran out of match time is repeated, as the read belongs to the product.</summary>
	[Fact]
	public async Task PortDown_StatusReadPatternTimesOutOnce_IsRetried()
	{
		// Arrange
		NetTillerWorkflowHarness harness = NetTillerWorkflowHarness.Start();
		FakeDevice device = harness.Fleet.Device("r1");
		device.OnCommand = (index, _) => index == 0 ? throw NetTillerFailure.Create(DeviceErrorCodes.PATTERN_TIMEOUT, "Regular expression evaluation timed out.") : StatusText(PortState.Up);

		// Act
		HarnessRun<PortDownResultV2> run = await RunAsync(harness, InputOf(IosTarget(), ["GigabitEthernet0/1"]));

		// Assert
		Assert.Equal(DeviceOutcome.Succeeded, run.Result.Outcome);
		Assert.Equal(PortDownOutcome.AlreadyUp, Assert.Single(run.Result.Interfaces!).Outcome);
		Assert.Equal(2, device.Calls("Batch"));
	}

	/// <summary>Verifies that a read of the diagnostics whose pattern ran out of match time is repeated, so that the result still holds them.</summary>
	[Fact]
	public async Task PortDown_DiagnosticsReadPatternTimesOutOnce_IsRetried()
	{
		// Arrange
		NetTillerWorkflowHarness harness = NetTillerWorkflowHarness.Start();
		FakeDevice device = harness.Fleet.Device("r1");
		bool timedOut = false;
		device.OnCommand = (_, _) =>
		{
			if (device.Calls("Batch") == 2 && !timedOut)
			{
				timedOut = true;
				throw NetTillerFailure.Create(DeviceErrorCodes.PATTERN_TIMEOUT, "Regular expression evaluation timed out.");
			}

			return StatusText(PortState.OperDown);
		};

		// Act
		HarnessRun<PortDownResultV2> run = await RunAsync(harness, InputOf(IosTarget(), ["GigabitEthernet0/1"]) with { DryRun = true });

		// Assert
		Assert.True(timedOut);
		Assert.NotEmpty(Assert.Single(run.Result.Interfaces!).Diagnostics!);
		Assert.Equal(3, device.Calls("Batch"));
		Assert.Equal(Enumerable.Repeat(DeviceCommandIntent.ReadOnly, 3), device.CommandIntents);
	}

	/// <summary>Verifies that the status read of one port whose pattern ran out of match time is repeated, so that a port that came back is not reported as unverifiable.</summary>
	[Fact]
	public async Task PortDown_SingleStatusReadPatternTimesOutOnce_IsRetried()
	{
		// Arrange
		NetTillerWorkflowHarness harness = NetTillerWorkflowHarness.Start();
		FakeDevice device = harness.Fleet.Device("r1");
		bool timedOut = false;
		device.OnCommand = (_, _) =>
		{
			if (device.Calls("Command") == 0)
			{
				return StatusText(PortState.OperDown);
			}

			if (!timedOut)
			{
				timedOut = true;
				throw NetTillerFailure.Create(DeviceErrorCodes.PATTERN_TIMEOUT, "Regular expression evaluation timed out.");
			}

			return StatusText(PortState.Up);
		};

		// Act
		HarnessRun<PortDownResultV2> run = await RunAsync(harness, InputOf(IosTarget(), ["GigabitEthernet0/1"]) with { HoldDown = TimeSpan.FromMilliseconds(1) });

		// Assert
		Assert.Equal(PortDownOutcome.RecoveredWithoutAction, Assert.Single(run.Result.Interfaces!).Outcome);
		Assert.Equal(2, device.Calls("Command"));
		Assert.NotEmpty(device.CommandIntents);
		Assert.All(device.CommandIntents, static intent => Assert.Equal(DeviceCommandIntent.ReadOnly, intent));
	}

	/// <summary>Verifies that an interface already up ends as AlreadyUp without diagnosing or changing anything.</summary>
	[Fact]
	public async Task PortDown_InterfaceAlreadyUp_ReturnsAlreadyUpWithoutDiagnosingOrChanging()
	{
		// Arrange
		NetTillerWorkflowHarness harness = NetTillerWorkflowHarness.Start();
		harness.Fleet.Device("r1").OnCommand = (_, _) => StatusText(PortState.Up);
		PortDownInputV2 input = InputOf(IosTarget(), ["GigabitEthernet0/1"]);

		// Act
		HarnessRun<PortDownResultV2> run = await RunAsync(harness, input);

		// Assert
		PortDownResultV2 result = run.Result;
		Assert.Equal(DeviceOutcome.Succeeded, result.Outcome);
		PortDownInterfaceResultV2 entry = Assert.Single(result.Interfaces);
		Assert.Equal(PortDownOutcome.AlreadyUp, entry.Outcome);
		Assert.Equal(PortState.Up, entry.InitialState);
		Assert.Null(entry.Diagnostics);
		Assert.DoesNotContain("Send", harness.Fleet.Operations("r1"));
	}

	/// <summary>Verifies that a device reporting the interface does not exist ends as NotFound.</summary>
	[Fact]
	public async Task PortDown_InterfaceNotFound_ReturnsNotFound()
	{
		// Arrange
		NetTillerWorkflowHarness harness = NetTillerWorkflowHarness.Start();
		harness.Fleet.Device("r1").OnCommand = (_, _) => StatusText(PortState.NotFound);
		PortDownInputV2 input = InputOf(IosTarget(), ["GigabitEthernet0/99"]);

		// Act
		HarnessRun<PortDownResultV2> run = await RunAsync(harness, input);

		// Assert
		PortDownInterfaceResultV2 entry = Assert.Single(run.Result.Interfaces);
		Assert.Equal(PortDownOutcome.NotFound, entry.Outcome);
		Assert.Equal(PortState.NotFound, entry.InitialState);
	}

	/// <summary>Verifies that Diagnose alone collects evidence and never sends configuration.</summary>
	[Fact]
	public async Task PortDown_DiagnoseOnly_CollectsEvidenceAndChangesNothing()
	{
		// Arrange
		NetTillerWorkflowHarness harness = NetTillerWorkflowHarness.Start();
		harness.Fleet.Device("r1").OnCommand = (_, _) => StatusText(PortState.OperDown);
		PortDownInputV2 input = InputOf(IosTarget(), ["GigabitEthernet0/1"], actions: PortDownActions.Diagnose);

		// Act
		HarnessRun<PortDownResultV2> run = await RunAsync(harness, input);

		// Assert
		PortDownInterfaceResultV2 entry = Assert.Single(run.Result.Interfaces);
		Assert.Equal(PortDownOutcome.Diagnosed, entry.Outcome);
		Assert.Equal(PortState.OperDown, entry.InitialState);
		Assert.NotNull(entry.Diagnostics);
		Assert.NotEmpty(entry.Diagnostics!);
		Assert.DoesNotContain("Send", harness.Fleet.Operations("r1"));
	}

	/// <summary>Verifies that an administratively-down interface is never touched by remediation.</summary>
	[Fact]
	public async Task PortDown_InterfaceAdministrativelyDown_SkipsRemediation()
	{
		// Arrange
		NetTillerWorkflowHarness harness = NetTillerWorkflowHarness.Start();
		harness.Fleet.Device("r1").OnCommand = (_, _) => StatusText(PortState.AdminDown);
		PortDownInputV2 input = InputOf(IosTarget(), ["GigabitEthernet0/1"]);

		// Act
		HarnessRun<PortDownResultV2> run = await RunAsync(harness, input);

		// Assert
		PortDownInterfaceResultV2 entry = Assert.Single(run.Result.Interfaces);
		Assert.Equal(PortDownOutcome.SkippedAdminDown, entry.Outcome);
		Assert.DoesNotContain("Send", harness.Fleet.Operations("r1"));
	}

	/// <summary>Verifies that the built-in deny list blocks remediation on a loopback interface.</summary>
	[Fact]
	public async Task PortDown_InterfaceOnBuiltInDenyList_SkipsRemediationByPolicy()
	{
		// Arrange
		NetTillerWorkflowHarness harness = NetTillerWorkflowHarness.Start();
		harness.Fleet.Device("r1").OnCommand = (_, _) => StatusText(PortState.OperDown);
		PortDownInputV2 input = InputOf(IosTarget(), ["Loopback0"]);

		// Act
		HarnessRun<PortDownResultV2> run = await RunAsync(harness, input);

		// Assert
		PortDownInterfaceResultV2 entry = Assert.Single(run.Result.Interfaces);
		Assert.Equal(PortDownOutcome.SkippedByPolicy, entry.Outcome);
		Assert.DoesNotContain("Send", harness.Fleet.Operations("r1"));
	}

	/// <summary>Verifies that a dry run reports the planned bounce commands and sends nothing.</summary>
	[Fact]
	public async Task PortDown_DryRun_PlansTheBounceWithoutSending()
	{
		// Arrange
		NetTillerWorkflowHarness harness = NetTillerWorkflowHarness.Start();
		harness.Fleet.Device("r1").OnCommand = (_, _) => StatusText(PortState.OperDown);
		PortDownInputV2 input = InputOf(IosTarget(), ["GigabitEthernet0/1"], dryRun: true);

		// Act
		HarnessRun<PortDownResultV2> run = await RunAsync(harness, input);

		// Assert
		PortDownInterfaceResultV2 entry = Assert.Single(run.Result.Interfaces);
		Assert.Equal(PortDownOutcome.Planned, entry.Outcome);
		Assert.Equal(["interface GigabitEthernet0/1", "shutdown", "interface GigabitEthernet0/1", "no shutdown"], entry.PlannedCommands);
		Assert.DoesNotContain("Send", harness.Fleet.Operations("r1"));
	}
}
