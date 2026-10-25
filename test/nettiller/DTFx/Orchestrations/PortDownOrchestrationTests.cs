// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using DurableTask.Core.History;

using GoldBull.NetTiller.DTFx.Harness;
using GoldBull.NetTiller.DTFx.Planning;

using Newtonsoft.Json.Linq;

using static GoldBull.NetTiller.DTFx.NetTillerDTFxConstants;

namespace GoldBull.NetTiller.DTFx.Orchestrations;

/// <summary>
/// Runs the port-down orchestration (diagnose, guardrails, and the shutdown/no-shutdown bounce) on the real in-process
/// engine against a fake, stateful device. Every run's history is also replayed offline by the harness.
/// </summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class PortDownOrchestrationTests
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
		Retry = OrchestrationTestData.FastRetry,
	};

	private static Task<HarnessRun<PortDownResultV2>> RunAsync(NetTillerOrchestrationHarness harness, PortDownInputV2 input)
		=> harness.RunAsync<PortDownResultV2>(ORCH_PORT_DOWN_NAME, ORCH_PORT_DOWN_VERSION, input, TestContext.Current.CancellationToken);

	private const string DETECTED = "cisco_ios";
	private const string SEND_BATCH_ACTIVITY = "NetTiller/Command/SendBatch";
	private const string SEND_ACTIVITY = "NetTiller/Command/Send";
	private const string DETECT_ACTIVITY = "NetTiller/Device/Detect";
	private const string PROFILE_ACTIVITY = "NetTiller/Port/Profile";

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

	// Every activity the orchestration scheduled itself (not its children's), in order, with the device type its request carried in the connection override.
	private static async Task<List<ScheduledActivity>> ScheduledActivitiesAsync(NetTillerOrchestrationHarness harness, HarnessRun<PortDownResultV2> run)
	{
		IReadOnlyList<HistoryEvent> history = await harness.GetHistoryAsync(run.Instance);
		return [.. history.OfType<TaskScheduledEvent>().Select(static scheduled => new ScheduledActivity(scheduled.Name!, (string?)JToken.Parse(scheduled.Input!).SelectToken("[0].connection.deviceType")))];
	}

	// The device type each child config push was started with, in order.
	private static async Task<List<string?>> ChildPushDeviceTypesAsync(NetTillerOrchestrationHarness harness, HarnessRun<PortDownResultV2> run)
	{
		IReadOnlyList<HistoryEvent> history = await harness.GetHistoryAsync(run.Instance);
		return [.. history.OfType<SubOrchestrationInstanceCreatedEvent>()
			.Where(static child => child.Name == ORCH_CONFIG_PUSH_NAME)
			.Select(static child => (string?)JToken.Parse(child.Input!).SelectToken("target.deviceType"))];
	}

	private sealed record ScheduledActivity(string Name, string? DeviceType);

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
		await using NetTillerOrchestrationHarness harness = await NetTillerOrchestrationHarness.StartAsync(cancellationToken: TestContext.Current.CancellationToken);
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
		await using NetTillerOrchestrationHarness harness = await NetTillerOrchestrationHarness.StartAsync(cancellationToken: TestContext.Current.CancellationToken);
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
		await using NetTillerOrchestrationHarness harness = await NetTillerOrchestrationHarness.StartAsync(cancellationToken: TestContext.Current.CancellationToken);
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
		await using NetTillerOrchestrationHarness harness = await NetTillerOrchestrationHarness.StartAsync(cancellationToken: TestContext.Current.CancellationToken);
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
		await using NetTillerOrchestrationHarness harness = await NetTillerOrchestrationHarness.StartAsync(cancellationToken: TestContext.Current.CancellationToken);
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
		await using NetTillerOrchestrationHarness harness = await NetTillerOrchestrationHarness.StartAsync(cancellationToken: TestContext.Current.CancellationToken);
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
		await using NetTillerOrchestrationHarness harness = await NetTillerOrchestrationHarness.StartAsync(cancellationToken: TestContext.Current.CancellationToken);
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
		await using NetTillerOrchestrationHarness harness = await NetTillerOrchestrationHarness.StartAsync(cancellationToken: TestContext.Current.CancellationToken);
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
		await using NetTillerOrchestrationHarness harness = await NetTillerOrchestrationHarness.StartAsync(cancellationToken: TestContext.Current.CancellationToken);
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

	/// <summary>Verifies the full bounce: shutdown, no-shutdown, and a recovery poll that finds the interface back up.</summary>
	[Fact]
	public async Task PortDown_Bounce_RestoresAnInterfaceThatComesBackUp()
	{
		// Arrange
		await using NetTillerOrchestrationHarness harness = await NetTillerOrchestrationHarness.StartAsync(cancellationToken: TestContext.Current.CancellationToken);
		FakeDevice device = harness.Fleet.Device("r1");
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

		PortDownInputV2 input = InputOf(IosTarget(), ["GigabitEthernet0/1"]);

		// Act
		HarnessRun<PortDownResultV2> run = await RunAsync(harness, input);

		// Assert
		PortDownInterfaceResultV2 entry = Assert.Single(run.Result.Interfaces);
		Assert.Equal(PortDownOutcome.Restored, entry.Outcome);
		Assert.Equal(PortState.Up, entry.FinalState);
		Assert.Equal(1, entry.BounceAttempts);
	}

	/// <summary>Verifies that a bounce whose interface never comes back up (an oper-down that outlasts every attempt) ends as StillDown.</summary>
	[Fact]
	public async Task PortDown_Bounce_EndsStillDownWhenTheInterfaceNeverRecovers()
	{
		// Arrange
		await using NetTillerOrchestrationHarness harness = await NetTillerOrchestrationHarness.StartAsync(cancellationToken: TestContext.Current.CancellationToken);
		FakeDevice device = harness.Fleet.Device("r1");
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
				// Admin is back up, but the physical link never recovers (a real "notconnect").
				state = PortState.OperDown;
			}

			return new DeviceConfigResultV2(Applied: true);
		};

		PortDownInputV2 input = InputOf(IosTarget(), ["GigabitEthernet0/1"]);

		// Act
		HarnessRun<PortDownResultV2> run = await RunAsync(harness, input);

		// Assert
		PortDownInterfaceResultV2 entry = Assert.Single(run.Result.Interfaces);
		Assert.Equal(PortDownOutcome.StillDown, entry.Outcome);
		Assert.Equal(1, entry.BounceAttempts);
		Assert.Equal(PortState.OperDown, entry.FinalState);
	}

	/// <summary>Verifies that an unsupported device type named explicitly ends the device as Unsupported without inspecting an interface.</summary>
	[Fact]
	public async Task PortDown_ExplicitUnsupportedDeviceType_ReturnsUnsupported()
	{
		// Arrange
		await using NetTillerOrchestrationHarness harness = await NetTillerOrchestrationHarness.StartAsync(cancellationToken: TestContext.Current.CancellationToken);
		DeviceTargetV2 target = new("r1", "r1", DeviceType: "generic");
		PortDownInputV2 input = InputOf(target, ["GigabitEthernet0/1"]);

		// Act
		HarnessRun<PortDownResultV2> run = await RunAsync(harness, input);

		// Assert
		PortDownResultV2 result = run.Result;
		Assert.Equal(DeviceOutcome.Succeeded, result.Outcome);
		Assert.True(result.Unsupported);
		Assert.False(result.DeviceTypeDetected);
		Assert.Empty(result.Interfaces);
	}

	/// <summary>Verifies that detection running (no device type supplied) and finding nothing supported ends the device as Unsupported and detected.</summary>
	[Fact]
	public async Task PortDown_NoDeviceTypeSupplied_DetectsAndReportsUnsupportedWhenNothingMatches()
	{
		// Arrange
		await using NetTillerOrchestrationHarness harness = await NetTillerOrchestrationHarness.StartAsync(cancellationToken: TestContext.Current.CancellationToken);
		DeviceTargetV2 target = new("r1", "r1");
		PortDownInputV2 input = InputOf(target, ["GigabitEthernet0/1"]);

		// Act
		HarnessRun<PortDownResultV2> run = await RunAsync(harness, input);

		// Assert
		PortDownResultV2 result = run.Result;
		Assert.True(result.Unsupported);
		Assert.True(result.DeviceTypeDetected);
		Assert.Empty(result.Interfaces);
	}

	/// <summary>Verifies that NX-OS's "admin state is up" on a down port is never read as the interface being up, end to end.</summary>
	[Fact]
	public async Task PortDown_NxOsAmbiguousAdminStateWording_ClassifiesAsOperDown()
	{
		// Arrange
		await using NetTillerOrchestrationHarness harness = await NetTillerOrchestrationHarness.StartAsync(cancellationToken: TestContext.Current.CancellationToken);
		harness.Fleet.Device("r1").OnCommand = (_, _) => "Ethernet1/1 is down (Link not connected)\n admin state is up, Dedicated Interface";
		PortDownInputV2 input = InputOf(Target("cisco_nxos"), ["Ethernet1/1"], actions: PortDownActions.Diagnose);

		// Act
		HarnessRun<PortDownResultV2> run = await RunAsync(harness, input);

		// Assert
		PortDownInterfaceResultV2 entry = Assert.Single(run.Result.Interfaces);
		Assert.Equal(PortDownOutcome.Diagnosed, entry.Outcome);
		Assert.Equal(PortState.OperDown, entry.InitialState);
	}

	/// <summary>Verifies that Linux's no-carrier flag list is classified as oper-down rather than administratively down.</summary>
	[Fact]
	public async Task PortDown_LinuxNoCarrier_ClassifiesAsOperDown()
	{
		// Arrange
		await using NetTillerOrchestrationHarness harness = await NetTillerOrchestrationHarness.StartAsync(cancellationToken: TestContext.Current.CancellationToken);
		harness.Fleet.Device("r1").OnCommand = (_, _) => "2: eth1: <NO-CARRIER,BROADCAST,MULTICAST,UP> mtu 1500 qdisc mq state DOWN mode DEFAULT group default qlen 1000";
		PortDownInputV2 input = InputOf(Target("linux"), ["eth1"], actions: PortDownActions.Diagnose);

		// Act
		HarnessRun<PortDownResultV2> run = await RunAsync(harness, input);

		// Assert
		PortDownInterfaceResultV2 entry = Assert.Single(run.Result.Interfaces);
		Assert.Equal(PortState.OperDown, entry.InitialState);
	}

	/// <summary>Verifies that a state change during the hold-down wait re-gates remediation instead of only checking for Up.</summary>
	[Fact]
	public async Task PortDown_AdminDownDuringHoldDown_SkipsRemediationInsteadOfBouncing()
	{
		// Arrange
		await using NetTillerOrchestrationHarness harness = await NetTillerOrchestrationHarness.StartAsync(cancellationToken: TestContext.Current.CancellationToken);
		FakeDevice device = harness.Fleet.Device("r1");
		int calls = 0;
		device.OnCommand = (_, _) => Interlocked.Increment(ref calls) == 1 ? StatusText(PortState.OperDown) : StatusText(PortState.AdminDown);
		PortDownInputV2 input = InputOf(IosTarget(), ["GigabitEthernet0/1"], actions: PortDownActions.Remediate) with { HoldDown = TimeSpan.FromMilliseconds(50) };

		// Act
		HarnessRun<PortDownResultV2> run = await RunAsync(harness, input);

		// Assert
		PortDownInterfaceResultV2 entry = Assert.Single(run.Result.Interfaces);
		Assert.Equal(PortDownOutcome.SkippedAdminDown, entry.Outcome);
		Assert.Equal(PortState.AdminDown, entry.FinalState);
		Assert.DoesNotContain("Send", harness.Fleet.Operations("r1"));
	}

	/// <summary>Verifies that a shutdown push whose guard finds the interface already shut down ends the bounce as SkippedAdminDown for an operator, instead of continuing it.</summary>
	[Fact]
	public async Task PortDown_ShutdownGuardFindsInterfaceAlreadyDown_EndsSkippedAdminDownForAnOperator()
	{
		// Arrange
		await using NetTillerOrchestrationHarness harness = await NetTillerOrchestrationHarness.StartAsync(cancellationToken: TestContext.Current.CancellationToken);
		FakeDevice device = harness.Fleet.Device("r1");
		int calls = 0;
		device.OnCommand = (_, _) => Interlocked.Increment(ref calls) == 1 ? StatusText(PortState.OperDown) : StatusText(PortState.AdminDown);
		PortDownInputV2 input = InputOf(IosTarget(), ["GigabitEthernet0/1"]);

		// Act
		HarnessRun<PortDownResultV2> run = await RunAsync(harness, input);

		// Assert
		PortDownInterfaceResultV2 entry = Assert.Single(run.Result.Interfaces);
		Assert.Equal(PortDownOutcome.SkippedAdminDown, entry.Outcome);
		Assert.True(entry.RequiresOperator);
		Assert.Equal(0, entry.BounceAttempts);
		Assert.Equal(0, device.Calls("Send"));
	}

	/// <summary>Verifies that a platform-disabled interface (err-disabled) is reported and never cleared, since remediation would only recur.</summary>
	[Fact]
	public async Task PortDown_ErrDisabled_ReportsWithoutRemediatingAndRequiresAnOperator()
	{
		// Arrange
		await using NetTillerOrchestrationHarness harness = await NetTillerOrchestrationHarness.StartAsync(cancellationToken: TestContext.Current.CancellationToken);
		harness.Fleet.Device("r1").OnCommand = (_, _) => "GigabitEthernet0/1 is down, line protocol is down (err-disabled)";
		PortDownInputV2 input = InputOf(IosTarget(), ["GigabitEthernet0/1"]);

		// Act
		HarnessRun<PortDownResultV2> run = await RunAsync(harness, input);

		// Assert
		PortDownInterfaceResultV2 entry = Assert.Single(run.Result.Interfaces);
		Assert.Equal(PortDownOutcome.ErrDisabled, entry.Outcome);
		Assert.True(entry.RequiresOperator);
		Assert.DoesNotContain("Send", harness.Fleet.Operations("r1"));
	}

	/// <summary>Verifies that output cut at the worker's limit is never classified from what is left, ending the interface as Unverifiable.</summary>
	[Fact]
	public async Task PortDown_OutputCutAtTheWorkersLimit_EndsUnverifiable()
	{
		// Arrange
		await using NetTillerOrchestrationHarness harness = await NetTillerOrchestrationHarness.StartAsync(cancellationToken: TestContext.Current.CancellationToken);
		FakeDevice device = harness.Fleet.Device("r1");
		device.OnCommand = (_, _) => StatusText(PortState.OperDown);
		device.OutputCut = _ => true;
		PortDownInputV2 input = InputOf(IosTarget(), ["GigabitEthernet0/1"]);

		// Act
		HarnessRun<PortDownResultV2> run = await RunAsync(harness, input);

		// Assert
		PortDownInterfaceResultV2 entry = Assert.Single(run.Result.Interfaces);
		Assert.Equal(PortDownOutcome.Unverifiable, entry.Outcome);
		Assert.Equal(PortState.Unknown, entry.InitialState);
	}

	/// <summary>Verifies that empty output never falls through to a bounce, ending the interface as Unverifiable instead of OperDown.</summary>
	[Fact]
	public async Task PortDown_EmptyOutput_EndsUnverifiableInsteadOfOperDown()
	{
		// Arrange
		await using NetTillerOrchestrationHarness harness = await NetTillerOrchestrationHarness.StartAsync(cancellationToken: TestContext.Current.CancellationToken);
		harness.Fleet.Device("r1").OnCommand = (_, _) => string.Empty;
		PortDownInputV2 input = InputOf(IosTarget(), ["GigabitEthernet0/1"]);

		// Act
		HarnessRun<PortDownResultV2> run = await RunAsync(harness, input);

		// Assert
		PortDownInterfaceResultV2 entry = Assert.Single(run.Result.Interfaces);
		Assert.Equal(PortDownOutcome.Unverifiable, entry.Outcome);
		Assert.DoesNotContain("Send", harness.Fleet.Operations("r1"));
	}

	/// <summary>Verifies that Junos remediation is refused without the shared-candidate opt-in, and that a dry run reports the planned commands for it.</summary>
	[Fact]
	public async Task PortDown_Junos_RequiresSharedCandidateOptIn()
	{
		// Arrange
		await using NetTillerOrchestrationHarness harness = await NetTillerOrchestrationHarness.StartAsync(cancellationToken: TestContext.Current.CancellationToken);
		FakeDevice device = harness.Fleet.Device("r1");
		device.Platform = FakePlatform.Junos;
		device.OnCommand = (_, _) => "Physical interface: ge-0/0/1, Enabled, Physical link is Down";
		PortDownInputV2 input = InputOf(Target("juniper_junos"), ["ge-0/0/1"]);

		// Act
		HarnessRun<PortDownResultV2> run = await RunAsync(harness, input);

		// Assert
		PortDownInterfaceResultV2 entry = Assert.Single(run.Result.Interfaces);
		Assert.Equal(PortDownOutcome.SkippedRequiresOptIn, entry.Outcome);
		Assert.DoesNotContain("Send", harness.Fleet.Operations("r1"));

		// Act (dry run reports the planned commands instead)
		HarnessRun<PortDownResultV2> dryRun = await RunAsync(harness, input with { DryRun = true });

		// Assert
		PortDownInterfaceResultV2 dryEntry = Assert.Single(dryRun.Result.Interfaces);
		Assert.Equal(PortDownOutcome.SkippedRequiresOptIn, dryEntry.Outcome);
		Assert.Equal(["set interfaces ge-0/0/1 disable", "delete interfaces ge-0/0/1 disable"], dryEntry.PlannedCommands);
	}

	/// <summary>Verifies that Linux remediation is refused without an explicit allow match, and allowed once the interface matches one.</summary>
	[Fact]
	public async Task PortDown_Linux_RequiresAnExplicitAllowMatch()
	{
		// Arrange
		await using NetTillerOrchestrationHarness harness = await NetTillerOrchestrationHarness.StartAsync(cancellationToken: TestContext.Current.CancellationToken);
		harness.Fleet.Device("r1").OnCommand = (_, _) => "2: eth1: <NO-CARRIER,BROADCAST,MULTICAST,UP> mtu 1500 qdisc mq state DOWN mode DEFAULT group default qlen 1000";
		PortDownInputV2 input = InputOf(Target("linux"), ["eth1"]);

		// Act
		HarnessRun<PortDownResultV2> run = await RunAsync(harness, input);

		// Assert
		PortDownInterfaceResultV2 entry = Assert.Single(run.Result.Interfaces);
		Assert.Equal(PortDownOutcome.SkippedByPolicy, entry.Outcome);

		// Act (allowed once the interface matches an allow pattern, and planned in a dry run)
		HarnessRun<PortDownResultV2> allowed = await RunAsync(harness, InputOf(Target("linux"), ["eth1"], dryRun: true, allow: ["^eth1$"]));

		// Assert
		PortDownInterfaceResultV2 allowedEntry = Assert.Single(allowed.Result.Interfaces);
		Assert.Equal(PortDownOutcome.Planned, allowedEntry.Outcome);
	}

	/// <summary>Verifies that an undefined Actions value fails the orchestration before anything is scheduled.</summary>
	[Fact]
	public async Task PortDown_UndefinedActions_FailsBeforeAnythingIsScheduled()
	{
		// Arrange
		await using NetTillerOrchestrationHarness harness = await NetTillerOrchestrationHarness.StartAsync(cancellationToken: TestContext.Current.CancellationToken);
		PortDownInputV2 input = InputOf(IosTarget(), ["GigabitEthernet0/1"], actions: (PortDownActions)0);

		// Act
		HarnessRun<PortDownResultV2> run = await RunAsync(harness, input);

		// Assert
		Assert.Equal(OrchestrationStatus.Failed, run.State.OrchestrationStatus);
		Assert.Contains("The actions must be", run.State.Output, StringComparison.Ordinal);
		Assert.Empty(harness.Fleet.Log);
	}

	/// <summary>Verifies that a rejected shutdown line ends the interface as RemediationFailed with an error code, instead of a bare failure.</summary>
	[Fact]
	public async Task PortDown_ShutdownLineRejected_EndsRemediationFailedWithAnErrorCode()
	{
		// Arrange
		await using NetTillerOrchestrationHarness harness = await NetTillerOrchestrationHarness.StartAsync(cancellationToken: TestContext.Current.CancellationToken);
		FakeDevice device = harness.Fleet.Device("r1");
		device.OnCommand = (_, _) => StatusText(PortState.OperDown);
		device.OnSendConfig = (_, _) => new DeviceConfigResultV2(Applied: false, ErrorDetected: true, ErrorLine: "shutdown");
		PortDownInputV2 input = InputOf(IosTarget(), ["GigabitEthernet0/1"]);

		// Act
		HarnessRun<PortDownResultV2> run = await RunAsync(harness, input);

		// Assert
		PortDownInterfaceResultV2 entry = Assert.Single(run.Result.Interfaces);
		Assert.Equal(PortDownOutcome.RemediationFailed, entry.Outcome);
		Assert.NotNull(entry.ErrorCode);
	}

	/// <summary>Verifies that two inputs the device reports under one name are one port: the second is reported as a duplicate and never processed.</summary>
	[Fact]
	public async Task PortDown_AbbreviationAndFullNameOfOnePort_ReportsTheSecondAsDuplicate()
	{
		// Arrange
		await using NetTillerOrchestrationHarness harness = await NetTillerOrchestrationHarness.StartAsync(cancellationToken: TestContext.Current.CancellationToken);
		harness.Fleet.Device("r1").OnCommand = (_, _) => StatusText(PortState.OperDown);
		PortDownInputV2 input = InputOf(IosTarget(), ["Gi0/1", "GigabitEthernet0/1"], dryRun: true);

		// Act
		HarnessRun<PortDownResultV2> run = await RunAsync(harness, input);

		// Assert
		Assert.Equal(2, run.Result.Interfaces.Count);
		PortDownInterfaceResultV2 first = run.Result.Interfaces[0];
		PortDownInterfaceResultV2 second = run.Result.Interfaces[1];
		Assert.Equal(PortDownOutcome.Planned, first.Outcome);
		Assert.Equal("GigabitEthernet0/1", first.DeviceInterface);
		Assert.Equal(["interface Gi0/1", "shutdown", "interface Gi0/1", "no shutdown"], first.PlannedCommands);
		Assert.Equal(PortDownOutcome.Duplicate, second.Outcome);
		Assert.Null(second.Diagnostics);
		Assert.Null(second.PlannedCommands);
	}

	/// <summary>Verifies that the diagnostic commands run with the full name the device reports, so a log search finds its lines.</summary>
	[Fact]
	public async Task PortDown_AbbreviatedInterface_DiagnosesWithTheDeviceReportedName()
	{
		// Arrange
		await using NetTillerOrchestrationHarness harness = await NetTillerOrchestrationHarness.StartAsync(cancellationToken: TestContext.Current.CancellationToken);
		ConcurrentQueue<string> commands = new();
		harness.Fleet.Device("r1").OnCommand = (_, command) =>
		{
			commands.Enqueue(command);
			return StatusText(PortState.OperDown);
		};
		PortDownInputV2 input = InputOf(IosTarget(), ["Gi0/1"], actions: PortDownActions.Diagnose);

		// Act
		HarnessRun<PortDownResultV2> run = await RunAsync(harness, input);

		// Assert
		Assert.Equal(PortDownOutcome.Diagnosed, Assert.Single(run.Result.Interfaces).Outcome);
		Assert.Contains("show interfaces Gi0/1", commands);
		Assert.Contains("show logging | include GigabitEthernet0/1", commands);
		Assert.DoesNotContain("show logging | include Gi0/1", commands);
	}

	/// <summary>Verifies that a deny pattern written for the full name blocks remediation of an abbreviated input.</summary>
	[Fact]
	public async Task PortDown_AbbreviationMatchingDenyPatternOfFullName_SkipsRemediationByPolicy()
	{
		// Arrange
		await using NetTillerOrchestrationHarness harness = await NetTillerOrchestrationHarness.StartAsync(cancellationToken: TestContext.Current.CancellationToken);
		harness.Fleet.Device("r1").OnCommand = (_, _) => StatusText(PortState.OperDown);
		PortDownInputV2 input = InputOf(IosTarget(), ["Gi0/1"], deny: ["^GigabitEthernet0/1$"]);

		// Act
		HarnessRun<PortDownResultV2> run = await RunAsync(harness, input);

		// Assert
		Assert.Equal(PortDownOutcome.SkippedByPolicy, Assert.Single(run.Result.Interfaces).Outcome);
		Assert.DoesNotContain("Send", harness.Fleet.Operations("r1"));
	}

	/// <summary>Verifies that an abbreviation the device cannot resolve ends as not found, and nothing is sent.</summary>
	[Fact]
	public async Task PortDown_AmbiguousAbbreviation_ReturnsNotFoundWithoutSending()
	{
		// Arrange
		await using NetTillerOrchestrationHarness harness = await NetTillerOrchestrationHarness.StartAsync(cancellationToken: TestContext.Current.CancellationToken);
		harness.Fleet.Device("r1").OnCommand = (_, _) => "% Ambiguous command:  \"show interfaces T1/0/1\"";
		PortDownInputV2 input = InputOf(IosTarget(), ["T1/0/1"]);

		// Act
		HarnessRun<PortDownResultV2> run = await RunAsync(harness, input);

		// Assert
		Assert.Equal(PortDownOutcome.NotFound, Assert.Single(run.Result.Interfaces).Outcome);
		Assert.DoesNotContain("Send", harness.Fleet.Operations("r1"));
	}
	/// <summary>Verifies that a detected device type, not the target's empty one, is carried by the status batch, the diagnostics batch and the single-status re-read.</summary>
	[Fact]
	public async Task PortDown_DeviceTypeDetected_CarriesItOnEveryCommandCall()
	{
		// Arrange
		await using NetTillerOrchestrationHarness harness = await NetTillerOrchestrationHarness.StartAsync(cancellationToken: TestContext.Current.CancellationToken);
		FakeDevice device = harness.Fleet.Device("r1");
		ScriptBounceToUp(device);
		device.OnDetect = (_, _) => new DeviceDetectResultV2(true, "r1", 22, DETECTED, 95);
		PortDownInputV2 input = FullPathInput(new DeviceTargetV2("r1", "r1"));

		// Act
		HarnessRun<PortDownResultV2> run = await RunAsync(harness, input);

		// Assert
		PortDownResultV2 result = run.Result;
		Assert.Equal(DeviceOutcome.Succeeded, result.Outcome);
		Assert.Equal(DETECTED, result.DeviceType);
		Assert.True(result.DeviceTypeDetected);
		Assert.Equal(PortDownOutcome.Restored, Assert.Single(result.Interfaces).Outcome);

		List<ScheduledActivity> activities = await ScheduledActivitiesAsync(harness, run);
		ScheduledActivity detect = Assert.Single(activities, static activity => activity.Name == DETECT_ACTIVITY);
		Assert.Null(detect.DeviceType);

		List<ScheduledActivity> afterDetection = [.. activities.Where(static activity => activity.Name != DETECT_ACTIVITY)];
		Assert.Equal(2, afterDetection.Count(static activity => activity.Name == SEND_BATCH_ACTIVITY));
		Assert.True(afterDetection.Count(static activity => activity.Name == SEND_ACTIVITY) >= 2);
		Assert.All(afterDetection, static activity => Assert.Equal(DETECTED, activity.DeviceType));
	}

	/// <summary>Verifies that both child config pushes of a bounce (shutdown and no shutdown) are started with the detected device type, and that it reaches their activities.</summary>
	[Fact]
	public async Task PortDown_DeviceTypeDetected_StartsBothChildPushesWithIt()
	{
		// Arrange
		await using NetTillerOrchestrationHarness harness = await NetTillerOrchestrationHarness.StartAsync(cancellationToken: TestContext.Current.CancellationToken);
		FakeDevice device = harness.Fleet.Device("r1");
		ScriptBounceToUp(device);
		device.OnDetect = (_, _) => new DeviceDetectResultV2(true, "r1", 22, DETECTED, 95);
		PortDownInputV2 input = FullPathInput(new DeviceTargetV2("r1", "r1"));

		// Act
		HarnessRun<PortDownResultV2> run = await RunAsync(harness, input);

		// Assert
		Assert.Equal(PortDownOutcome.Restored, Assert.Single(run.Result.Interfaces).Outcome);
		Assert.Equal([DETECTED, DETECTED], await ChildPushDeviceTypesAsync(harness, run));
		Assert.Equal(2, device.ConfigRequests.Count);
		Assert.All(device.ConfigRequests, static request => Assert.Equal(DETECTED, request.Connection?.DeviceType));
	}

	/// <summary>Verifies that a device type the caller supplied is sent exactly as before: no detection runs, and every call and both pushes carry it.</summary>
	[Fact]
	public async Task PortDown_DeviceTypeSupplied_SkipsDetectionAndCarriesItOnEveryCall()
	{
		// Arrange
		await using NetTillerOrchestrationHarness harness = await NetTillerOrchestrationHarness.StartAsync(cancellationToken: TestContext.Current.CancellationToken);
		FakeDevice device = harness.Fleet.Device("r1");
		ScriptBounceToUp(device);
		device.OnDetect = (_, _) => new DeviceDetectResultV2(true, "r1", 22, "arista_eos", 95);
		PortDownInputV2 input = FullPathInput(IosTarget());

		// Act
		HarnessRun<PortDownResultV2> run = await RunAsync(harness, input);

		// Assert
		PortDownResultV2 result = run.Result;
		Assert.Equal(DETECTED, result.DeviceType);
		Assert.False(result.DeviceTypeDetected);
		Assert.Equal(PortDownOutcome.Restored, Assert.Single(result.Interfaces).Outcome);
		Assert.DoesNotContain("Detect", harness.Fleet.Operations("r1"));

		List<ScheduledActivity> activities = await ScheduledActivitiesAsync(harness, run);
		Assert.Equal(2, activities.Count(static activity => activity.Name == SEND_BATCH_ACTIVITY));
		Assert.DoesNotContain(activities, static activity => activity.Name == DETECT_ACTIVITY);
		Assert.All(activities, static activity => Assert.Equal(DETECTED, activity.DeviceType));
		Assert.Equal([DETECTED, DETECTED], await ChildPushDeviceTypesAsync(harness, run));
		Assert.All(device.ConfigRequests, static request => Assert.Equal(DETECTED, request.Connection?.DeviceType));
	}

	/// <summary>Verifies that a detected device type with no port profile ends the device as Unsupported (still reporting the detected type), and that nothing is sent after the detection.</summary>
	[Fact]
	public async Task PortDown_DetectedTypeWithNoProfile_EndsUnsupportedAfterDetectionOnly()
	{
		// Arrange
		await using NetTillerOrchestrationHarness harness = await NetTillerOrchestrationHarness.StartAsync(cancellationToken: TestContext.Current.CancellationToken);
		FakeDevice device = harness.Fleet.Device("r1");
		device.OnDetect = (_, _) => new DeviceDetectResultV2(true, "r1", 22, "generic", 60);
		PortDownInputV2 input = FullPathInput(new DeviceTargetV2("r1", "r1"));

		// Act
		HarnessRun<PortDownResultV2> run = await RunAsync(harness, input);

		// Assert
		PortDownResultV2 result = run.Result;
		Assert.Equal(DeviceOutcome.Succeeded, result.Outcome);
		Assert.True(result.Unsupported);
		Assert.True(result.DeviceTypeDetected);
		Assert.Equal("generic", result.DeviceType);
		Assert.Empty(result.Interfaces);
		Assert.Equal(["Detect"], harness.Fleet.Operations("r1"));
	}

	/// <summary>Verifies that a device that cannot be reached for detection ends as Failed with the connect error code (the detection's own, or ConnectFailed when it names none).</summary>
	[Theory]
	[InlineData(null, null, DeviceErrorCodes.CONNECT_FAILED, "could not be reached")]
	[InlineData(DeviceErrorCodes.AUTH_FAILED, "Authentication was rejected.", DeviceErrorCodes.AUTH_FAILED, "Authentication was rejected.")]
	public async Task PortDown_DetectionCannotConnect_EndsFailedWithTheConnectErrorCode(string? errorCode, string? error, string expectedCode, string expectedErrorFragment)
	{
		// Arrange
		await using NetTillerOrchestrationHarness harness = await NetTillerOrchestrationHarness.StartAsync(cancellationToken: TestContext.Current.CancellationToken);
		FakeDevice device = harness.Fleet.Device("r1");
		device.OnDetect = (_, _) => new DeviceDetectResultV2(false, "r1", 22, ErrorCode: errorCode, Error: error);
		PortDownInputV2 input = FullPathInput(new DeviceTargetV2("r1", "r1"));

		// Act
		HarnessRun<PortDownResultV2> run = await RunAsync(harness, input);

		// Assert
		PortDownResultV2 result = run.Result;
		Assert.Equal(DeviceOutcome.Failed, result.Outcome);
		Assert.Equal(expectedCode, result.ErrorCode);
		Assert.Contains(expectedErrorFragment, result.Error, StringComparison.Ordinal);
		Assert.True(result.DeviceTypeDetected);
		Assert.Null(result.DeviceType);
		Assert.False(result.Unsupported);
		Assert.Empty(result.Interfaces);
		Assert.Equal(["Detect"], harness.Fleet.Operations("r1"));
	}

	/// <summary>Verifies that a detection activity that faults (a worker configuration failure) ends the device as Failed with that failure's code instead of faulting the orchestration.</summary>
	[Fact]
	public async Task PortDown_DetectionActivityFaults_EndsFailedWithTheFailureCode()
	{
		// Arrange
		await using NetTillerOrchestrationHarness harness = await NetTillerOrchestrationHarness.StartAsync(cancellationToken: TestContext.Current.CancellationToken);
		harness.Fleet.Device("r1").OnDetect = (_, _) => throw NetTillerFailure.Create(DeviceErrorCodes.UNSUPPORTED, "Per-request connection overrides are disabled.");
		PortDownInputV2 input = FullPathInput(new DeviceTargetV2("r1", "r1"));

		// Act
		HarnessRun<PortDownResultV2> run = await RunAsync(harness, input);

		// Assert
		PortDownResultV2 result = run.Result;
		Assert.Equal(DeviceOutcome.Failed, result.Outcome);
		Assert.Equal(DeviceErrorCodes.UNSUPPORTED, result.ErrorCode);
		Assert.True(result.DeviceTypeDetected);
		Assert.Empty(result.Interfaces);
	}

	/// <summary>
	/// Verifies that a device type the caller supplied is followed by exactly one read of the platform's profile, before any read of the device, that the request names the type, and that the read reaches no device.
	/// </summary>
	[Fact]
	public async Task PortDown_DeviceTypeSupplied_ReadsTheProfileOnceBeforeAnyDeviceRead()
	{
		// Arrange
		await using NetTillerOrchestrationHarness harness = await NetTillerOrchestrationHarness.StartAsync(cancellationToken: TestContext.Current.CancellationToken);
		FakeDevice device = harness.Fleet.Device("r1");
		ScriptBounceToUp(device);
		PortDownInputV2 input = FullPathInput(IosTarget());

		// Act
		HarnessRun<PortDownResultV2> run = await RunAsync(harness, input);

		// Assert
		Assert.Equal(PortDownOutcome.Restored, Assert.Single(run.Result.Interfaces).Outcome);
		List<ScheduledActivity> activities = await ScheduledActivitiesAsync(harness, run);
		Assert.Equal(PROFILE_ACTIVITY, activities[0].Name);
		Assert.Equal(DETECTED, activities[0].DeviceType);
		Assert.Single(activities, static activity => activity.Name == PROFILE_ACTIVITY);
		Assert.Equal(1, harness.Fleet.PortProfileCalls);
		Assert.Equal(DETECTED, Assert.Single(harness.Fleet.PortProfileRequests).Connection?.DeviceType);
		Assert.DoesNotContain("Profile", harness.Fleet.Operations("r1"));
	}

	/// <summary>
	/// Verifies that a detected device type is followed by exactly one read of the profile, after the detection and with the detected type, and that nothing is sent to the device before it.
	/// </summary>
	[Fact]
	public async Task PortDown_DeviceTypeDetected_ReadsTheProfileOnceAfterTheDetectionWithTheDetectedType()
	{
		// Arrange
		await using NetTillerOrchestrationHarness harness = await NetTillerOrchestrationHarness.StartAsync(cancellationToken: TestContext.Current.CancellationToken);
		FakeDevice device = harness.Fleet.Device("r1");
		ScriptBounceToUp(device);
		device.OnDetect = (_, _) => new DeviceDetectResultV2(true, "r1", 22, DETECTED, 95);
		PortDownInputV2 input = FullPathInput(new DeviceTargetV2("r1", "r1"));

		// Act
		HarnessRun<PortDownResultV2> run = await RunAsync(harness, input);

		// Assert
		Assert.Equal(PortDownOutcome.Restored, Assert.Single(run.Result.Interfaces).Outcome);
		List<ScheduledActivity> activities = await ScheduledActivitiesAsync(harness, run);
		Assert.Equal([DETECT_ACTIVITY, PROFILE_ACTIVITY], activities.Take(2).Select(static activity => activity.Name));
		Assert.Null(activities[0].DeviceType);
		Assert.Equal(DETECTED, activities[1].DeviceType);
		Assert.Single(activities, static activity => activity.Name == PROFILE_ACTIVITY);
		Assert.Equal(1, harness.Fleet.PortProfileCalls);
	}

	/// <summary>
	/// Verifies that no profile is read when no device type is known: a detection that finds nothing, and one that cannot reach the device, end the device exactly as they did before the profile was an activity.
	/// </summary>
	/// <param name="connected">Whether the detection reached the device.</param>
	[Theory]
	[InlineData(true)]
	[InlineData(false)]
	public async Task PortDown_NoDeviceTypeKnown_ReadsNoProfile(bool connected)
	{
		// Arrange
		await using NetTillerOrchestrationHarness harness = await NetTillerOrchestrationHarness.StartAsync(cancellationToken: TestContext.Current.CancellationToken);
		harness.Fleet.Device("r1").OnDetect = (_, _) => new DeviceDetectResultV2(connected, "r1", 22, ErrorCode: connected ? null : DeviceErrorCodes.CONNECT_FAILED);
		PortDownInputV2 input = FullPathInput(new DeviceTargetV2("r1", "r1"));

		// Act
		HarnessRun<PortDownResultV2> run = await RunAsync(harness, input);

		// Assert
		Assert.Equal(connected ? DeviceOutcome.Succeeded : DeviceOutcome.Failed, run.Result.Outcome);
		Assert.Equal(connected, run.Result.Unsupported);
		Assert.True(run.Result.DeviceTypeDetected);
		Assert.Null(run.Result.DeviceType);
		Assert.Equal(0, harness.Fleet.PortProfileCalls);
		Assert.Equal(["Detect"], harness.Fleet.Operations("r1"));
	}

	/// <summary>
	/// Verifies that a platform for which the profile activity answers that it has none ends the device as Unsupported, without inspecting an interface or contacting the device, for a type the caller supplied and for a
	/// detected one (which is still reported), as the platforms without a profile always did.
	/// </summary>
	/// <param name="detect">Whether the device type is detected rather than supplied.</param>
	[Theory]
	[InlineData(false)]
	[InlineData(true)]
	public async Task PortDown_PlatformWithoutAProfile_EndsUnsupportedAfterTheProfileRead(bool detect)
	{
		// Arrange
		await using NetTillerOrchestrationHarness harness = await NetTillerOrchestrationHarness.StartAsync(cancellationToken: TestContext.Current.CancellationToken);
		harness.Fleet.Device("r1").OnDetect = (_, _) => new DeviceDetectResultV2(true, "r1", 22, "cisco_ioswlc", 80);
		DeviceTargetV2 target = detect ? new DeviceTargetV2("r1", "r1") : Target("generic");
		PortDownInputV2 input = FullPathInput(target);

		// Act
		HarnessRun<PortDownResultV2> run = await RunAsync(harness, input);

		// Assert
		PortDownResultV2 result = run.Result;
		Assert.Equal(DeviceOutcome.Succeeded, result.Outcome);
		Assert.True(result.Unsupported);
		Assert.Equal(detect, result.DeviceTypeDetected);
		Assert.Equal(detect ? "cisco_ioswlc" : "generic", result.DeviceType);
		Assert.Empty(result.Interfaces);
		Assert.Equal(1, harness.Fleet.PortProfileCalls);
		string[] expectedOperations = detect ? ["Detect"] : [];
		Assert.Equal(expectedOperations, harness.Fleet.Operations("r1"));
	}

	/// <summary>
	/// Verifies that a profile activity that faults (the worker refuses the request) ends the device as Failed with the failure's code and the device type that was known, instead of faulting the orchestration, and that
	/// nothing is read from or sent to the device.
	/// </summary>
	/// <param name="detect">Whether the device type is detected rather than supplied.</param>
	[Theory]
	[InlineData(false)]
	[InlineData(true)]
	public async Task PortDown_ProfileActivityFaults_EndsFailedWithTheFailureCode(bool detect)
	{
		// Arrange
		await using NetTillerOrchestrationHarness harness = await NetTillerOrchestrationHarness.StartAsync(cancellationToken: TestContext.Current.CancellationToken);
		harness.Fleet.Device("r1").OnDetect = (_, _) => new DeviceDetectResultV2(true, "r1", 22, DETECTED, 95);
		harness.Fleet.OnPortProfile = (_, _) => throw NetTillerFailure.Create(DeviceErrorCodes.UNSUPPORTED, "Per-request connection overrides are disabled.");
		PortDownInputV2 input = FullPathInput(detect ? new DeviceTargetV2("r1", "r1") : IosTarget());

		// Act
		HarnessRun<PortDownResultV2> run = await RunAsync(harness, input);

		// Assert
		PortDownResultV2 result = run.Result;
		Assert.Equal(DeviceOutcome.Failed, result.Outcome);
		Assert.Equal(DeviceErrorCodes.UNSUPPORTED, result.ErrorCode);
		Assert.Contains("overrides are disabled", result.Error, StringComparison.Ordinal);
		Assert.Equal(DETECTED, result.DeviceType);
		Assert.Equal(detect, result.DeviceTypeDetected);
		Assert.False(result.Unsupported);
		Assert.Empty(result.Interfaces);
		string[] expectedOperations = detect ? ["Detect"] : [];
		Assert.Equal(expectedOperations, harness.Fleet.Operations("r1"));
	}

	/// <summary>
	/// Verifies that a profile the worker returns but the orchestration cannot compile (a pattern the linear-time engine does not support) ends the device as Failed with the Unsupported code and a message that names the
	/// pattern list, and that nothing is read from or sent to the device: the orchestration never judges a device by a profile it could not read.
	/// </summary>
	[Fact]
	public async Task PortDown_ProfileThatCannotBeCompiled_EndsFailedAsUnsupported()
	{
		// Arrange
		await using NetTillerOrchestrationHarness harness = await NetTillerOrchestrationHarness.StartAsync(cancellationToken: TestContext.Current.CancellationToken);
		PortProfileV2 broken = BuiltInPortProfiles.Dto("cisco_ios")! with { OperUpPatterns = [@"(up)\1"] };
		harness.Fleet.PortProfiles["cisco_ios"] = broken;
		PortDownInputV2 input = FullPathInput(IosTarget());

		// Act
		HarnessRun<PortDownResultV2> run = await RunAsync(harness, input);

		// Assert
		PortDownResultV2 result = run.Result;
		Assert.Equal(DeviceOutcome.Failed, result.Outcome);
		Assert.Equal(DeviceErrorCodes.UNSUPPORTED, result.ErrorCode);
		Assert.Contains("OperUp", result.Error, StringComparison.Ordinal);
		Assert.Equal(DETECTED, result.DeviceType);
		Assert.False(result.DeviceTypeDetected);
		Assert.Empty(result.Interfaces);
		Assert.Empty(harness.Fleet.Operations("r1"));
	}
}
