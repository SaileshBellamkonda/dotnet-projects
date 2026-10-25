// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using GoldBull.NetTiller.DTFx.Harness;

using static GoldBull.NetTiller.DTFx.NetTillerDTFxConstants;

namespace GoldBull.NetTiller.DTFx.Orchestrations;

/// <summary>
/// Runs the port-down orchestration on the real in-process engine against a device whose status text the platform's patterns do not cover, and checks that it never claims a state it has not read: an
/// interface whose state is unknown is not up, not down, not restored and not flapping, and nothing is sent to it. Every run's history is also replayed offline by the harness.
/// </summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class PortDownUnknownStateTests
{
	// A status line that none of the patterns of the platform covers: the header without the link state.
	private const string MYSTERY = "GigabitEthernet0/1 is up";
	private const string UP = "GigabitEthernet0/1 is up, line protocol is up";
	private const string OPER_DOWN = "GigabitEthernet0/1 is up, line protocol is down (notconnect)";
	private const string ADMIN_DOWN = "GigabitEthernet0/1 is administratively down, line protocol is down";

	private static PortDownInputV2 InputOf(PortDownActions actions = PortDownActions.DiagnoseAndRemediate, bool dryRun = false) => new(new DeviceTargetV2("r1", "r1", DeviceType: "cisco_ios"), ["GigabitEthernet0/1"])
	{
		Actions = actions,
		DryRun = dryRun,
		HoldDown = TimeSpan.Zero,
		BounceDelay = TimeSpan.Zero,
		RecoveryTimeout = TimeSpan.FromMilliseconds(100),
		RecoveryInterval = TimeSpan.FromMilliseconds(20),
		StabilizationPeriod = TimeSpan.Zero,
		Retry = OrchestrationTestData.FastRetry,
	};

	private static Task<HarnessRun<PortDownResultV2>> RunAsync(NetTillerOrchestrationHarness harness, PortDownInputV2 input)
		=> harness.RunAsync<PortDownResultV2>(ORCH_PORT_DOWN_NAME, ORCH_PORT_DOWN_VERSION, input, TestContext.Current.CancellationToken);

	// A bounce that brings the interface back up (shutdown: admin down, no shutdown: up), after which the device prints the status text that the given function chooses for the n-th read
	// since the no-shutdown line was applied (1 is the push's own verification, 2 the first read of the recovery poll, 3 the read after the stabilization period).
	private static void ScriptBounce(FakeDevice device, Func<int, string> afterNoShutdown)
	{
		string status = OPER_DOWN;
		bool applied = false;
		int reads = 0;
		device.OnCommand = (_, _) => applied ? afterNoShutdown(++reads) : status;
		device.OnSendConfig = (_, lines) =>
		{
			if (lines.Contains("shutdown"))
			{
				status = ADMIN_DOWN;
			}
			else if (lines.Contains("no shutdown"))
			{
				applied = true;
			}

			return new DeviceConfigResultV2(Applied: true);
		};
	}

	#region The first read

	/// <summary>
	/// Verifies that an interface whose first status text matches no pattern ends as unverifiable, with the state unknown, and that nothing is sent to it: it was neither up nor down, so there is nothing
	/// to repair and nothing to leave alone.
	/// </summary>
	[Fact]
	public async Task PortDown_StatusTextOfNoKnownPattern_IsUnverifiableAndSendsNothing()
	{
		// Arrange
		await using NetTillerOrchestrationHarness harness = await NetTillerOrchestrationHarness.StartAsync(cancellationToken: TestContext.Current.CancellationToken);
		harness.Fleet.Device("r1").OnCommand = (_, _) => MYSTERY;

		// Act
		HarnessRun<PortDownResultV2> run = await RunAsync(harness, InputOf());

		// Assert
		PortDownInterfaceResultV2 entry = Assert.Single(run.Result.Interfaces);
		Assert.Equal(PortDownOutcome.Unverifiable, entry.Outcome);
		Assert.Equal(PortState.Unknown, entry.InitialState);
		Assert.Equal(PortState.Unknown, entry.FinalState);
		Assert.DoesNotContain("Send", harness.Fleet.Operations("r1"));
	}

	/// <summary>
	/// Verifies that diagnosing an interface whose state is unknown collects the evidence and reports the state as unknown, not as up (never "already up") and not as down, and sends nothing.
	/// </summary>
	[Fact]
	public async Task PortDown_DiagnoseOnlyWithStatusTextOfNoKnownPattern_CollectsEvidenceAndReportsTheStateAsUnknown()
	{
		// Arrange
		await using NetTillerOrchestrationHarness harness = await NetTillerOrchestrationHarness.StartAsync(cancellationToken: TestContext.Current.CancellationToken);
		harness.Fleet.Device("r1").OnCommand = (_, _) => MYSTERY;

		// Act
		HarnessRun<PortDownResultV2> run = await RunAsync(harness, InputOf(PortDownActions.Diagnose));

		// Assert
		PortDownInterfaceResultV2 entry = Assert.Single(run.Result.Interfaces);
		Assert.Equal(PortDownOutcome.Diagnosed, entry.Outcome);
		Assert.Equal(PortState.Unknown, entry.InitialState);
		Assert.NotEmpty(entry.Diagnostics!);
		Assert.DoesNotContain("Send", harness.Fleet.Operations("r1"));
	}

	/// <summary>
	/// Verifies that a dry run does not plan a bounce for an interface whose state is unknown: a plan would claim that the interface is down.
	/// </summary>
	[Fact]
	public async Task PortDown_DryRunWithStatusTextOfNoKnownPattern_PlansNothing()
	{
		// Arrange
		await using NetTillerOrchestrationHarness harness = await NetTillerOrchestrationHarness.StartAsync(cancellationToken: TestContext.Current.CancellationToken);
		harness.Fleet.Device("r1").OnCommand = (_, _) => MYSTERY;

		// Act
		HarnessRun<PortDownResultV2> run = await RunAsync(harness, InputOf(dryRun: true));

		// Assert
		PortDownInterfaceResultV2 entry = Assert.Single(run.Result.Interfaces);
		Assert.Equal(PortDownOutcome.Unverifiable, entry.Outcome);
		Assert.Null(entry.PlannedCommands);
	}

	/// <summary>
	/// Verifies that an empty status text is unknown too, and that a command that failed is: neither is read as a link that is down.
	/// </summary>
	/// <param name="status">The status text.</param>
	[Theory]
	[InlineData("")]
	[InlineData("   \n  ")]
	public async Task PortDown_EmptyStatusText_IsUnverifiable(string status)
	{
		// Arrange
		await using NetTillerOrchestrationHarness harness = await NetTillerOrchestrationHarness.StartAsync(cancellationToken: TestContext.Current.CancellationToken);
		harness.Fleet.Device("r1").OnCommand = (_, _) => status;

		// Act
		HarnessRun<PortDownResultV2> run = await RunAsync(harness, InputOf());

		// Assert
		Assert.Equal(PortDownOutcome.Unverifiable, Assert.Single(run.Result.Interfaces).Outcome);
		Assert.DoesNotContain("Send", harness.Fleet.Operations("r1"));
	}

	/// <summary>
	/// Verifies that a status command the device rejected (the result carries an error code) leaves the state unknown, not down.
	/// </summary>
	[Fact]
	public async Task PortDown_StatusCommandThatFailed_IsUnverifiable()
	{
		// Arrange
		await using NetTillerOrchestrationHarness harness = await NetTillerOrchestrationHarness.StartAsync(cancellationToken: TestContext.Current.CancellationToken);
		FakeDevice device = harness.Fleet.Device("r1");
		device.OnCommand = (_, _) => OPER_DOWN;
		device.CommandError = static command => command.StartsWith("show interfaces Gi", StringComparison.Ordinal) ? DeviceErrorCodes.COMMAND_REJECTED : null;

		// Act
		HarnessRun<PortDownResultV2> run = await RunAsync(harness, InputOf());

		// Assert
		Assert.Equal(PortDownOutcome.Unverifiable, Assert.Single(run.Result.Interfaces).Outcome);
		Assert.DoesNotContain("Send", harness.Fleet.Operations("r1"));
	}

	#endregion

	#region After the first read

	/// <summary>
	/// Verifies that an interface which was down and whose re-read after the hold-down is unknown ends as unverifiable: it is not reported as recovered, and no bounce is sent on a state that is no
	/// longer known.
	/// </summary>
	[Fact]
	public async Task PortDown_HoldDownReReadOfNoKnownPattern_IsUnverifiableAndSendsNothing()
	{
		// Arrange
		await using NetTillerOrchestrationHarness harness = await NetTillerOrchestrationHarness.StartAsync(cancellationToken: TestContext.Current.CancellationToken);
		FakeDevice device = harness.Fleet.Device("r1");
		device.OnCommand = (_, _) => device.Calls("Command") == 0 ? OPER_DOWN : MYSTERY;
		PortDownInputV2 input = InputOf() with { HoldDown = TimeSpan.FromMilliseconds(10) };

		// Act
		HarnessRun<PortDownResultV2> run = await RunAsync(harness, input);

		// Assert
		PortDownInterfaceResultV2 entry = Assert.Single(run.Result.Interfaces);
		Assert.Equal(PortDownOutcome.Unverifiable, entry.Outcome);
		Assert.Equal(PortState.OperDown, entry.InitialState);
		Assert.Equal(PortState.Unknown, entry.FinalState);
		Assert.DoesNotContain("Send", harness.Fleet.Operations("r1"));
	}

	/// <summary>
	/// Verifies that a bounce whose recovery poll never reads a known state ends as unverifiable with the state unknown, not as still down: the interface was never seen to be down again.
	/// </summary>
	[Fact]
	public async Task PortDown_BounceThenStatusTextOfNoKnownPattern_IsUnverifiableNotStillDown()
	{
		// Arrange
		await using NetTillerOrchestrationHarness harness = await NetTillerOrchestrationHarness.StartAsync(cancellationToken: TestContext.Current.CancellationToken);
		ScriptBounce(harness.Fleet.Device("r1"), static read => read == 1 ? UP : MYSTERY);

		// Act
		HarnessRun<PortDownResultV2> run = await RunAsync(harness, InputOf());

		// Assert
		PortDownInterfaceResultV2 entry = Assert.Single(run.Result.Interfaces);
		Assert.Equal(PortDownOutcome.Unverifiable, entry.Outcome);
		Assert.Equal(PortState.Unknown, entry.FinalState);
		Assert.Equal(1, entry.BounceAttempts);
	}

	/// <summary>
	/// Verifies that a bounce whose stabilization read is unknown ends as unverifiable: the interface came up, and nothing shows that it went back down (flapping) or stayed up (restored).
	/// </summary>
	[Fact]
	public async Task PortDown_StabilizationReadOfNoKnownPattern_IsNeitherFlappingNorRestored()
	{
		// Arrange
		await using NetTillerOrchestrationHarness harness = await NetTillerOrchestrationHarness.StartAsync(cancellationToken: TestContext.Current.CancellationToken);
		ScriptBounce(harness.Fleet.Device("r1"), static read => read <= 2 ? UP : MYSTERY);
		PortDownInputV2 input = InputOf() with { StabilizationPeriod = TimeSpan.FromMilliseconds(10) };

		// Act
		HarnessRun<PortDownResultV2> run = await RunAsync(harness, input);

		// Assert
		PortDownInterfaceResultV2 entry = Assert.Single(run.Result.Interfaces);
		Assert.Equal(PortDownOutcome.Unverifiable, entry.Outcome);
		Assert.Equal(PortState.Unknown, entry.FinalState);
	}

	/// <summary>
	/// Verifies, as the contrast, that a stabilization read that is known to be down is flapping, and one that is up is restored: only an unknown read is neither.
	/// </summary>
	/// <param name="stable">The status text of the stabilization read.</param>
	/// <param name="expected">The outcome.</param>
	[Theory]
	[InlineData(OPER_DOWN, PortDownOutcome.Flapping)]
	[InlineData(UP, PortDownOutcome.Restored)]
	public async Task PortDown_StabilizationReadOfAKnownState_IsFlappingOrRestored(string stable, PortDownOutcome expected)
	{
		// Arrange
		ArgumentNullException.ThrowIfNull(stable);
		await using NetTillerOrchestrationHarness harness = await NetTillerOrchestrationHarness.StartAsync(cancellationToken: TestContext.Current.CancellationToken);
		ScriptBounce(harness.Fleet.Device("r1"), read => read <= 2 ? UP : stable);
		PortDownInputV2 input = InputOf() with { StabilizationPeriod = TimeSpan.FromMilliseconds(10) };

		// Act
		HarnessRun<PortDownResultV2> run = await RunAsync(harness, input);

		// Assert
		Assert.Equal(expected, Assert.Single(run.Result.Interfaces).Outcome);
	}

	#endregion
}
