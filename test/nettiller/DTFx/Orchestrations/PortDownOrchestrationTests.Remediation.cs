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

public sealed partial class PortDownOrchestrationTests
{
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
}
