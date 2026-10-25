// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using DurableTask.Core.History;

using GoldBull.NetTiller.DTFx.Harness;
using GoldBull.NetTiller.DTFx.Planning;

using static GoldBull.NetTiller.DTFx.NetTillerDTFxConstants;

namespace GoldBull.NetTiller.DTFx.Orchestrations;

/// <summary>
/// Runs the port-down orchestration on the real in-process engine through the ways a bounce and the reads around it can go wrong: a hold-down that ends in another state, a read that raises, a diagnostic batch that
/// raises, a no-shutdown push that is not confirmed or is rejected, and a child push that faults. Every run's history is also replayed offline by the harness.
/// </summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class PortDownBounceFailureOrchestrationTests
{
	private const string NAME = "GigabitEthernet0/1";

	private static PortDownInputV2 InputOf(PortDownActions actions = PortDownActions.DiagnoseAndRemediate) => new(new DeviceTargetV2("r1", "r1", DeviceType: "cisco_ios"), [NAME])
	{
		Actions = actions,
		HoldDown = TimeSpan.Zero,
		BounceDelay = TimeSpan.Zero,
		RecoveryTimeout = TimeSpan.FromMilliseconds(200),
		RecoveryInterval = TimeSpan.FromMilliseconds(20),
		StabilizationPeriod = TimeSpan.Zero,
		Retry = OrchestrationTestData.FastRetry,
	};

	private static Task<HarnessRun<PortDownResultV2>> RunAsync(NetTillerOrchestrationHarness harness, PortDownInputV2 input)
		=> harness.RunAsync<PortDownResultV2>(ORCH_PORT_DOWN_NAME, ORCH_PORT_DOWN_VERSION, input, TestContext.Current.CancellationToken);

	private static string StatusText(PortState state) => state switch
	{
		PortState.AdminDown => "GigabitEthernet0/1 is administratively down, line protocol is down",
		PortState.Up => "GigabitEthernet0/1 is up, line protocol is up",
		PortState.OperDown => "GigabitEthernet0/1 is up, line protocol is down (notconnect)",
		PortState.ErrDisabled => "GigabitEthernet0/1 is down, line protocol is down (err-disabled)",
		PortState.NotFound => "                                    ^\n% Invalid input detected at '^' marker.",
		_ => "Welcome to the router. Nothing here says anything about the link.",
	};

	/// <summary>
	/// Verifies that a no-shutdown push whose outcome is not known (the child orchestration cannot run it: the profile of the platform has no line to bring the interface back up) ends the interface as LeftShutdown for an
	/// operator after one read of its state, with nothing more sent.
	/// </summary>
	[Fact]
	public async Task PortDown_NoShutdownPushOfUnknownOutcome_EndsLeftShutdownForAnOperatorAfterOneRead()
	{
		// Arrange
		await using NetTillerOrchestrationHarness harness = await NetTillerOrchestrationHarness.StartAsync(cancellationToken: TestContext.Current.CancellationToken);
		FakeDevice device = harness.Fleet.Device("r1");
		PortState state = PortState.OperDown;
		device.OnCommand = (_, _) => StatusText(state);
		device.OnSendConfig = (_, _) =>
		{
			state = PortState.AdminDown;
			return new DeviceConfigResultV2(Applied: true);
		};
		harness.Fleet.PortProfiles["cisco_ios"] = BuiltInPortProfiles.Dto("cisco_ios")! with { NoShutdownCommands = [] };

		// Act
		HarnessRun<PortDownResultV2> run = await RunAsync(harness, InputOf());

		// Assert
		PortDownInterfaceResultV2 entry = Assert.Single(run.Result.Interfaces);
		Assert.Equal(PortDownOutcome.LeftShutdown, entry.Outcome);
		Assert.True(entry.RequiresOperator);
		Assert.Equal(PortState.AdminDown, entry.FinalState);
		Assert.Equal(1, entry.BounceAttempts);
		Assert.NotNull(entry.ErrorCode);
		Assert.NotNull(entry.Error);
		Assert.Single(device.ConfigRequests);
	}

	/// <summary>
	/// Verifies that a no-shutdown push the device rejected while the interface is in fact up again is not a failure of the bounce: the interface is read, found up, and the recovery poll confirms it.
	/// </summary>
	[Fact]
	public async Task PortDown_NoShutdownPushRejectedButTheInterfaceIsUp_ContinuesToTheRecoveryPoll()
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
				return new DeviceConfigResultV2(Applied: true);
			}

			// The device brought the interface up and still printed something that matched the error pattern.
			state = PortState.Up;
			return new DeviceConfigResultV2(Applied: false, ErrorDetected: true, ErrorLine: "no shutdown");
		};

		// Act
		HarnessRun<PortDownResultV2> run = await RunAsync(harness, InputOf());

		// Assert
		PortDownInterfaceResultV2 entry = Assert.Single(run.Result.Interfaces);
		Assert.Equal(PortDownOutcome.Restored, entry.Outcome);
		Assert.Equal(PortState.Up, entry.FinalState);
		Assert.False(entry.RequiresOperator);
	}

	/// <summary>
	/// Verifies that a no-shutdown push that is rejected while the interface is still administratively down is repeated once, guarded, and that the interface is restored when the second push applies.
	/// </summary>
	[Fact]
	public async Task PortDown_NoShutdownPushRejectedOnceWhileAdminDown_IsRetriedOnceAndRestores()
	{
		// Arrange
		await using NetTillerOrchestrationHarness harness = await NetTillerOrchestrationHarness.StartAsync(cancellationToken: TestContext.Current.CancellationToken);
		FakeDevice device = harness.Fleet.Device("r1");
		PortState state = PortState.OperDown;
		int noShutdownPushes = 0;
		device.OnCommand = (_, _) => StatusText(state);
		device.OnSendConfig = (_, lines) =>
		{
			if (lines.Contains("shutdown"))
			{
				state = PortState.AdminDown;
				return new DeviceConfigResultV2(Applied: true);
			}

			if (Interlocked.Increment(ref noShutdownPushes) == 1)
			{
				return new DeviceConfigResultV2(Applied: false, ErrorDetected: true, ErrorLine: "no shutdown");
			}

			state = PortState.Up;
			return new DeviceConfigResultV2(Applied: true);
		};

		// Act
		HarnessRun<PortDownResultV2> run = await RunAsync(harness, InputOf());

		// Assert
		PortDownInterfaceResultV2 entry = Assert.Single(run.Result.Interfaces);
		Assert.Equal(PortDownOutcome.Restored, entry.Outcome);
		Assert.Equal(PortState.Up, entry.FinalState);
		Assert.Equal(2, noShutdownPushes);
		Assert.Equal(3, device.ConfigRequests.Count);
	}

	/// <summary>
	/// Verifies that a no-shutdown push that is rejected twice while the interface stays administratively down ends as LeftShutdown for an operator, with the rejection code, instead of retrying forever.
	/// </summary>
	[Fact]
	public async Task PortDown_NoShutdownPushRejectedTwiceWhileAdminDown_EndsLeftShutdownForAnOperator()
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
				return new DeviceConfigResultV2(Applied: true);
			}

			return new DeviceConfigResultV2(Applied: false, ErrorDetected: true, ErrorLine: "no shutdown");
		};

		// Act
		HarnessRun<PortDownResultV2> run = await RunAsync(harness, InputOf());

		// Assert
		PortDownInterfaceResultV2 entry = Assert.Single(run.Result.Interfaces);
		Assert.Equal(PortDownOutcome.LeftShutdown, entry.Outcome);
		Assert.Equal(PortState.AdminDown, entry.FinalState);
		Assert.True(entry.RequiresOperator);
		Assert.Equal(DeviceErrorCodes.CONFIG_REJECTED, entry.ErrorCode);
		Assert.Equal(3, device.ConfigRequests.Count);
	}

	/// <summary>
	/// Verifies that a no-shutdown push that is rejected while the interface can no longer be classified (the device answers with something that says nothing about the link) ends as LeftShutdown with the state that was
	/// read, and that nothing more is sent.
	/// </summary>
	[Fact]
	public async Task PortDown_NoShutdownPushRejectedAndTheStateCannotBeRead_EndsLeftShutdownWithoutAnotherPush()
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
				return new DeviceConfigResultV2(Applied: true);
			}

			state = PortState.Unknown;
			return new DeviceConfigResultV2(Applied: false, ErrorDetected: true, ErrorLine: "no shutdown");
		};

		// Act
		HarnessRun<PortDownResultV2> run = await RunAsync(harness, InputOf());

		// Assert
		PortDownInterfaceResultV2 entry = Assert.Single(run.Result.Interfaces);
		Assert.Equal(PortDownOutcome.LeftShutdown, entry.Outcome);
		Assert.Equal(PortState.Unknown, entry.FinalState);
		Assert.True(entry.RequiresOperator);
		Assert.Equal(2, device.ConfigRequests.Count);
	}

	/// <summary>
	/// Verifies that the wait between the shutdown and the no shutdown is a durable timer of the orchestration: a bounce with a delay creates exactly one timer, and one without a delay creates none.
	/// </summary>
	/// <param name="delayMilliseconds">The bounce delay.</param>
	/// <param name="timers">The number of timers the run is expected to create.</param>
	[Theory]
	[InlineData(0, 0)]
	[InlineData(30, 1)]
	public async Task PortDown_Bounce_WaitsTheBounceDelayOnADurableTimer(int delayMilliseconds, int timers)
	{
		// Arrange
		await using NetTillerOrchestrationHarness harness = await NetTillerOrchestrationHarness.StartAsync(cancellationToken: TestContext.Current.CancellationToken);
		FakeDevice device = harness.Fleet.Device("r1");
		PortState state = PortState.OperDown;
		device.OnCommand = (_, _) => StatusText(state);
		device.OnSendConfig = (_, lines) =>
		{
			state = lines.Contains("shutdown") ? PortState.AdminDown : PortState.Up;
			return new DeviceConfigResultV2(Applied: true);
		};

		// Act
		HarnessRun<PortDownResultV2> run = await RunAsync(harness, InputOf() with { BounceDelay = TimeSpan.FromMilliseconds(delayMilliseconds) });
		IReadOnlyList<HistoryEvent> history = await harness.GetHistoryAsync(run.Instance);

		// Assert
		Assert.Equal(PortDownOutcome.Restored, Assert.Single(run.Result.Interfaces).Outcome);
		Assert.Equal(timers, history.OfType<TimerCreatedEvent>().Count());
	}

	/// <summary>
	/// Verifies how the interface is judged when the second read, after the hold-down, finds it in another state than the first: up again (nothing is sent), disabled by the platform (reported to an operator), gone (not
	/// found) or unreadable (unverifiable).
	/// </summary>
	/// <param name="second">The state the second read reports.</param>
	/// <param name="outcome">The expected outcome.</param>
	/// <param name="requiresOperator">Whether an operator is expected to be asked.</param>
	[Theory]
	[InlineData(PortState.Up, PortDownOutcome.RecoveredWithoutAction, false)]
	[InlineData(PortState.ErrDisabled, PortDownOutcome.ErrDisabled, true)]
	[InlineData(PortState.NotFound, PortDownOutcome.NotFound, false)]
	[InlineData(PortState.Unknown, PortDownOutcome.Unverifiable, false)]
	public async Task PortDown_HoldDownEndsInAnotherState_IsJudgedFromTheSecondRead(PortState second, PortDownOutcome outcome, bool requiresOperator)
	{
		// Arrange
		await using NetTillerOrchestrationHarness harness = await NetTillerOrchestrationHarness.StartAsync(cancellationToken: TestContext.Current.CancellationToken);
		FakeDevice device = harness.Fleet.Device("r1");
		int reads = 0;
		device.OnCommand = (_, _) => StatusText(Interlocked.Increment(ref reads) == 1 ? PortState.OperDown : second);

		// Act
		HarnessRun<PortDownResultV2> run = await RunAsync(harness, InputOf(PortDownActions.Remediate) with { HoldDown = TimeSpan.FromMilliseconds(20) });

		// Assert
		PortDownInterfaceResultV2 entry = Assert.Single(run.Result.Interfaces);
		Assert.Equal(outcome, entry.Outcome);
		Assert.Equal(second, entry.FinalState);
		Assert.Equal(PortState.OperDown, entry.InitialState);
		Assert.Equal(requiresOperator, entry.RequiresOperator);
		Assert.DoesNotContain("Send", harness.Fleet.Operations("r1"));
	}

	/// <summary>
	/// Verifies that a second read that raises (the device is unreachable after the hold-down) leaves the interface unverifiable instead of failing the orchestration, and that nothing is sent to it.
	/// </summary>
	[Fact]
	public async Task PortDown_ReadAfterTheHoldDownRaises_EndsUnverifiable()
	{
		// Arrange
		await using NetTillerOrchestrationHarness harness = await NetTillerOrchestrationHarness.StartAsync(cancellationToken: TestContext.Current.CancellationToken);
		FakeDevice device = harness.Fleet.Device("r1");
		device.OnCommand = (_, _) => device.Calls("Command") > 0 ? throw NetTillerFailure.Create(DeviceErrorCodes.AUTH_FAILED, "Authentication failed.") : StatusText(PortState.OperDown);

		// Act
		HarnessRun<PortDownResultV2> run = await RunAsync(harness, InputOf(PortDownActions.Remediate) with { HoldDown = TimeSpan.FromMilliseconds(20) });

		// Assert
		PortDownInterfaceResultV2 entry = Assert.Single(run.Result.Interfaces);
		Assert.Equal(PortDownOutcome.Unverifiable, entry.Outcome);
		Assert.Equal(PortState.Unknown, entry.FinalState);
		Assert.DoesNotContain("Send", harness.Fleet.Operations("r1"));
	}

	/// <summary>
	/// Verifies that a diagnostic batch that raises leaves the evidence empty (not absent) and does not stop the run: the interface is still judged from its status and reported as diagnosed.
	/// </summary>
	[Fact]
	public async Task PortDown_DiagnosticBatchRaises_LeavesTheEvidenceEmptyAndStillDiagnoses()
	{
		// Arrange
		await using NetTillerOrchestrationHarness harness = await NetTillerOrchestrationHarness.StartAsync(cancellationToken: TestContext.Current.CancellationToken);
		string statusCommand = BuiltInPortProfiles.Resolve("cisco_ios")!.StatusCommand(NAME);
		harness.Fleet.Device("r1").OnCommand = (_, command) => command == statusCommand ? StatusText(PortState.OperDown) : throw NetTillerFailure.Create(DeviceErrorCodes.AUTH_FAILED, "Authentication failed.");

		// Act
		HarnessRun<PortDownResultV2> run = await RunAsync(harness, InputOf(PortDownActions.Diagnose));

		// Assert
		PortDownInterfaceResultV2 entry = Assert.Single(run.Result.Interfaces);
		Assert.Equal(PortDownOutcome.Diagnosed, entry.Outcome);
		Assert.Equal(PortState.OperDown, entry.InitialState);
		Assert.NotNull(entry.Diagnostics);
		Assert.Empty(entry.Diagnostics);
	}

	/// <summary>
	/// Verifies that a push the child orchestration cannot start (the profile of the platform has a blank shutdown line, which the push refuses before anything is sent) is read as a push that left the
	/// device in an unknown state: the interface ends as RemediationFailed for an operator and the orchestration does not fault.
	/// </summary>
	[Fact]
	public async Task PortDown_ChildPushThatFaults_EndsRemediationFailedForAnOperator()
	{
		// Arrange
		await using NetTillerOrchestrationHarness harness = await NetTillerOrchestrationHarness.StartAsync(cancellationToken: TestContext.Current.CancellationToken);
		FakeDevice device = harness.Fleet.Device("r1");
		device.OnCommand = (_, _) => StatusText(PortState.OperDown);
		harness.Fleet.PortProfiles["cisco_ios"] = BuiltInPortProfiles.Dto("cisco_ios")! with { ShutdownCommands = [string.Empty] };

		// Act
		HarnessRun<PortDownResultV2> run = await RunAsync(harness, InputOf());

		// Assert
		Assert.Equal(DeviceOutcome.Succeeded, run.Result.Outcome);
		PortDownInterfaceResultV2 entry = Assert.Single(run.Result.Interfaces);
		Assert.Equal(PortDownOutcome.RemediationFailed, entry.Outcome);
		Assert.True(entry.RequiresOperator);
		Assert.NotNull(entry.ErrorCode);
		Assert.Empty(device.ConfigRequests);
	}
}
