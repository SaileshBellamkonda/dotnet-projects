// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using GoldBull.NetTiller.DTFx.Harness;

using static GoldBull.NetTiller.DTFx.NetTillerDTFxConstants;

namespace GoldBull.NetTiller.DTFx.Orchestrations;

/// <summary>
/// Runs the orchestrations on the real in-process engine to prove which activity calls are retried and which never are: a read-only call is retried while its failure can be fixed by a retry (a code that is not
/// final), a call that changes a device (the configuration send and the save) is made exactly once whatever the failure, and a code that a retry cannot fix (including <c>[NT:Unsupported]</c>, which is what a
/// telnet device answers to an operation it does not support) stops at the first attempt, schedules no timer, and leaves a failed result with its code.
/// </summary>
/// <remarks>
/// <para>
/// The audit of the calls, by client: the command run, the config backup, the guard check, the verification commands, the read-back of an unconfirmed commit, and the port status reads go through the retrying
/// client, and so does the read of the port-state profile of the platform (an activity that reaches no device, called like the detection); the configuration send and the save go through the plain client; two reads go through the plain client on purpose (the probe of the wait orchestration, whose loop is the retry, and the single best-effort
/// read of the hash after a push). Every run's history is replayed offline by the harness.
/// </para>
/// </remarks>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class OrchestrationRetryAuditTests
{
	/// <summary>Gets the codes of a raised failure and the number of attempts the retry policy of the tests (three) makes for each.</summary>
	/// <returns>The code and the expected number of attempts of a read-only call.</returns>
	public static TheoryData<string, int> ReadOnlyAttempts() => new()
	{
		{ DeviceErrorCodes.TIMEOUT, 3 },
		{ DeviceErrorCodes.CONNECT_FAILED, 3 },
		{ DeviceErrorCodes.AUTH_FAILED, 1 },
		{ DeviceErrorCodes.UNSUPPORTED, 1 },
		{ DeviceErrorCodes.COMMAND_REJECTED, 1 },
		{ DeviceErrorCodes.HOST_KEY_REJECTED, 1 },
	};

	/// <summary>Gets the codes of a raised failure that a retry cannot fix.</summary>
	/// <returns>The codes.</returns>
	public static TheoryData<string> FinalCodes() =>
	[
		DeviceErrorCodes.AUTH_FAILED,
		DeviceErrorCodes.UNSUPPORTED,
		DeviceErrorCodes.COMMAND_REJECTED,
		DeviceErrorCodes.HOST_KEY_REJECTED,
	];

	private static readonly DeviceWaitInputV2 _wait = new(OrchestrationTestData.Target("r1")) { Timeout = TimeSpan.FromSeconds(30), Interval = TimeSpan.FromMilliseconds(20) };

	private static DurableTaskFailureException Failure(string code) => NetTillerFailure.Create(code, "The call failed.");

	#region Read-only calls are retried while a retry can help

	/// <summary>
	/// Verifies that the command run makes as many attempts as the policy allows for a failure a retry can fix, and one for a failure it cannot, and ends as a failed result with the code of the failure.
	/// </summary>
	/// <param name="code">The code of the failure raised by the activity.</param>
	/// <param name="attempts">The expected number of attempts.</param>
	[Theory]
	[MemberData(nameof(ReadOnlyAttempts))]
	public async Task Run_RaisedFailure_IsRetriedOnlyWhenARetryCanHelp(string code, int attempts)
	{
		// Arrange
		await using NetTillerOrchestrationHarness harness = await NetTillerOrchestrationHarness.StartAsync(cancellationToken: TestContext.Current.CancellationToken);
		harness.Fleet.Device("r1").OnCommand = (_, _) => throw Failure(code);
		DeviceRunInputV2 input = new(OrchestrationTestData.Target("r1"), OrchestrationTestData.ShowSpec) { Retry = OrchestrationTestData.FastRetry };

		// Act
		HarnessRun<DeviceRunResultV2> run = await harness.RunAsync<DeviceRunResultV2>(ORCH_DEVICE_RUN_NAME, ORCH_DEVICE_RUN_VERSION, input, TestContext.Current.CancellationToken);

		// Assert
		Assert.Equal(DeviceOutcome.Failed, run.Result.Outcome);
		Assert.Equal(code, run.Result.ErrorCode);
		Assert.Equal(attempts, harness.Fleet.Device("r1").Calls("Batch"));
	}

	/// <summary>
	/// Verifies that the config backup makes as many attempts as the policy allows for a failure a retry can fix, and one for a failure it cannot.
	/// </summary>
	/// <param name="code">The code of the failure raised by the activity.</param>
	/// <param name="attempts">The expected number of attempts.</param>
	[Theory]
	[MemberData(nameof(ReadOnlyAttempts))]
	public async Task Backup_RaisedFailure_IsRetriedOnlyWhenARetryCanHelp(string code, int attempts)
	{
		// Arrange
		await using NetTillerOrchestrationHarness harness = await NetTillerOrchestrationHarness.StartAsync(cancellationToken: TestContext.Current.CancellationToken);
		harness.Fleet.Device("r1").OnGetConfig = (_, _) => throw Failure(code);
		ConfigBackupInputV2 input = new(OrchestrationTestData.Target("r1")) { Retry = OrchestrationTestData.FastRetry };

		// Act
		HarnessRun<ConfigBackupResultV2> run = await harness.RunAsync<ConfigBackupResultV2>(ORCH_CONFIG_BACKUP_NAME, ORCH_CONFIG_BACKUP_VERSION, input, TestContext.Current.CancellationToken);

		// Assert
		Assert.Equal(DeviceOutcome.Failed, run.Result.Outcome);
		Assert.Equal(code, run.Result.ErrorCode);
		Assert.Equal(attempts, harness.Fleet.Device("r1").Calls("Get"));
	}

	/// <summary>
	/// Verifies that the guard check of a push (a read of the device) is retried while a retry can help, and that a guard that cannot be read ends the push as failed before anything is sent to the device.
	/// </summary>
	/// <param name="code">The code of the failure raised by the activity.</param>
	/// <param name="attempts">The expected number of attempts.</param>
	[Theory]
	[MemberData(nameof(ReadOnlyAttempts))]
	public async Task Push_GuardCheckRaisedFailure_IsRetriedOnlyWhenARetryCanHelpAndNothingIsSent(string code, int attempts)
	{
		// Arrange
		await using NetTillerOrchestrationHarness harness = await NetTillerOrchestrationHarness.StartAsync(cancellationToken: TestContext.Current.CancellationToken);
		FakeDevice device = harness.Fleet.Device("r1");
		device.OnCommand = (_, _) => throw Failure(code);
		ConfigChangeV2 change = OrchestrationTestData.NtpChange with { Guard = new DeviceConfigGuardV2("show running-config", SkipIfMatches: "ntp server 10\\.0\\.0\\.1") };
		ConfigPushInputV2 input = new(OrchestrationTestData.Target("r1"), change) { Retry = OrchestrationTestData.FastRetry };

		// Act
		HarnessRun<ConfigPushResultV2> run = await harness.RunAsync<ConfigPushResultV2>(ORCH_CONFIG_PUSH_NAME, ORCH_CONFIG_PUSH_VERSION, input, TestContext.Current.CancellationToken);

		// Assert
		Assert.Equal(ConfigPushOutcome.Failed, run.Result.Outcome);
		Assert.Equal(code, run.Result.ErrorCode);
		Assert.False(run.Result.ChangeApplied);
		Assert.False(run.Result.PartiallyApplied);
		Assert.Equal(attempts, device.Calls("Command"));
		Assert.Equal(0, device.Calls("Send"));
	}

	/// <summary>
	/// Verifies that the first status read of the port-down orchestration (one batch for every interface) is retried while a retry can help, and that a read that never succeeds fails the run with the code of the
	/// failure before any interface is judged or anything is sent.
	/// </summary>
	/// <param name="code">The code of the failure raised by the activity.</param>
	/// <param name="attempts">The expected number of attempts.</param>
	[Theory]
	[MemberData(nameof(ReadOnlyAttempts))]
	public async Task PortDown_StatusReadRaisedFailure_IsRetriedOnlyWhenARetryCanHelpAndFailsTheRun(string code, int attempts)
	{
		// Arrange
		await using NetTillerOrchestrationHarness harness = await NetTillerOrchestrationHarness.StartAsync(cancellationToken: TestContext.Current.CancellationToken);
		FakeDevice device = harness.Fleet.Device("r1");
		device.OnCommand = (_, _) => throw Failure(code);
		PortDownInputV2 input = new(new DeviceTargetV2("r1", "r1", DeviceType: "cisco_ios"), ["GigabitEthernet0/1"]) { Actions = PortDownActions.Diagnose, Retry = OrchestrationTestData.FastRetry };

		// Act
		HarnessRun<PortDownResultV2> run = await harness.RunAsync<PortDownResultV2>(ORCH_PORT_DOWN_NAME, ORCH_PORT_DOWN_VERSION, input, TestContext.Current.CancellationToken);

		// Assert
		Assert.Equal(DeviceOutcome.Failed, run.Result.Outcome);
		Assert.Equal(code, run.Result.ErrorCode);
		Assert.Empty(run.Result.Interfaces);
		Assert.Equal(attempts, device.Calls("Batch"));
		Assert.Equal(0, device.Calls("Send"));
	}

	/// <summary>
	/// Verifies that the read of the port-state profile (an activity that reaches no device) is retried like the other read-only calls: as many attempts as the policy allows for a failure a retry can fix, one for a
	/// failure it cannot, and a run that ends as failed with the code of the failure before anything is read from or sent to the device.
	/// </summary>
	/// <param name="code">The code of the failure raised by the activity.</param>
	/// <param name="attempts">The expected number of attempts.</param>
	[Theory]
	[MemberData(nameof(ReadOnlyAttempts))]
	public async Task PortDown_ProfileActivityRaisedFailure_IsRetriedOnlyWhenARetryCanHelpAndFailsTheRun(string code, int attempts)
	{
		// Arrange
		await using NetTillerOrchestrationHarness harness = await NetTillerOrchestrationHarness.StartAsync(cancellationToken: TestContext.Current.CancellationToken);
		FakeDevice device = harness.Fleet.Device("r1");
		harness.Fleet.OnPortProfile = (_, _) => throw Failure(code);
		PortDownInputV2 input = new(new DeviceTargetV2("r1", "r1", DeviceType: "cisco_ios"), ["GigabitEthernet0/1"]) { Actions = PortDownActions.DiagnoseAndRemediate, Retry = OrchestrationTestData.FastRetry };

		// Act
		HarnessRun<PortDownResultV2> run = await harness.RunAsync<PortDownResultV2>(ORCH_PORT_DOWN_NAME, ORCH_PORT_DOWN_VERSION, input, TestContext.Current.CancellationToken);

		// Assert
		Assert.Equal(DeviceOutcome.Failed, run.Result.Outcome);
		Assert.Equal(code, run.Result.ErrorCode);
		Assert.Empty(run.Result.Interfaces);
		Assert.Equal(attempts, harness.Fleet.PortProfileCalls);
		Assert.Equal(0, device.Calls("Batch"));
		Assert.Equal(0, device.Calls("Send"));
		Assert.Empty(harness.Fleet.Operations("r1"));
	}

	#endregion

	#region Calls that change a device are made once

	/// <summary>
	/// Verifies that the configuration send is made exactly once whatever the failure, a retriable one included: a retried send could apply the change twice, and the guard inside the activity is what makes a redelivery safe.
	/// </summary>
	/// <param name="code">The code of the failure raised by the activity.</param>
	[Theory]
	[InlineData(DeviceErrorCodes.TIMEOUT)]
	[InlineData(DeviceErrorCodes.CONNECT_FAILED)]
	[InlineData(DeviceErrorCodes.AUTH_FAILED)]
	[InlineData(DeviceErrorCodes.UNSUPPORTED)]
	public async Task Push_ApplyRaisedFailure_IsNeverRetried(string code)
	{
		// Arrange
		await using NetTillerOrchestrationHarness harness = await NetTillerOrchestrationHarness.StartAsync(cancellationToken: TestContext.Current.CancellationToken);
		FakeDevice device = harness.Fleet.Device("r1");
		device.OnSendConfig = (_, _) => throw Failure(code);
		ConfigPushInputV2 input = new(OrchestrationTestData.Target("r1"), OrchestrationTestData.NtpChange) { Retry = OrchestrationTestData.FastRetry };

		// Act
		HarnessRun<ConfigPushResultV2> run = await harness.RunAsync<ConfigPushResultV2>(ORCH_CONFIG_PUSH_NAME, ORCH_CONFIG_PUSH_VERSION, input, TestContext.Current.CancellationToken);

		// Assert
		Assert.Equal(ConfigPushOutcome.Failed, run.Result.Outcome);
		Assert.Equal(code, run.Result.ErrorCode);
		Assert.Equal(1, device.Calls("Send"));
		Assert.Equal(0, OrchestrationTestData.TimerCount(await harness.GetHistoryAsync(run.Instance)));
	}

	/// <summary>
	/// Verifies that the save is made exactly once whatever the failure, a retriable one included, and that the push ends as failed with the change still applied (verified, and not saved).
	/// </summary>
	/// <param name="code">The code of the failure raised by the activity.</param>
	[Theory]
	[InlineData(DeviceErrorCodes.TIMEOUT)]
	[InlineData(DeviceErrorCodes.CONNECT_FAILED)]
	[InlineData(DeviceErrorCodes.AUTH_FAILED)]
	public async Task Push_SaveRaisedFailure_IsNeverRetried(string code)
	{
		// Arrange
		await using NetTillerOrchestrationHarness harness = await NetTillerOrchestrationHarness.StartAsync(cancellationToken: TestContext.Current.CancellationToken);
		FakeDevice device = harness.Fleet.Device("r1");
		device.OnSaveConfig = _ => throw Failure(code);
		ConfigPushInputV2 input = new(OrchestrationTestData.Target("r1"), OrchestrationTestData.NtpChange) { Retry = OrchestrationTestData.FastRetry };

		// Act
		HarnessRun<ConfigPushResultV2> run = await harness.RunAsync<ConfigPushResultV2>(ORCH_CONFIG_PUSH_NAME, ORCH_CONFIG_PUSH_VERSION, input, TestContext.Current.CancellationToken);

		// Assert
		Assert.Equal(ConfigPushOutcome.Failed, run.Result.Outcome);
		Assert.Equal(code, run.Result.ErrorCode);
		Assert.True(run.Result.ChangeApplied);
		Assert.False(run.Result.Saved);
		Assert.Equal(1, device.Calls("Save"));
	}

	#endregion

	#region A code that a retry cannot fix stops at once

	/// <summary>
	/// Verifies that the wait orchestration ends at the first probe for each final code raised by the activity, with no timer, and that the failed probe carries the code and says it is final.
	/// </summary>
	/// <param name="code">The code of the failure raised by the activity.</param>
	[Theory]
	[MemberData(nameof(FinalCodes))]
	public async Task Wait_FinalCode_EndsAtTheFirstProbeWithoutATimer(string code)
	{
		// Arrange
		await using NetTillerOrchestrationHarness harness = await NetTillerOrchestrationHarness.StartAsync(cancellationToken: TestContext.Current.CancellationToken);
		harness.Fleet.Device("r1").OnProbe = _ => throw Failure(code);

		// Act
		HarnessRun<DeviceProbeResultV2> run = await harness.RunAsync<DeviceProbeResultV2>(ORCH_DEVICE_WAIT_NAME, ORCH_DEVICE_WAIT_VERSION, _wait, TestContext.Current.CancellationToken);

		// Assert
		Assert.False(run.Result.Connected);
		Assert.Equal(code, run.Result.ErrorCode);
		Assert.False(run.Result.IsRetriable);
		Assert.Equal(1, harness.Fleet.Device("r1").Calls("Probe"));
		Assert.Equal(0, OrchestrationTestData.TimerCount(await harness.GetHistoryAsync(run.Instance)));
	}

	/// <summary>
	/// Verifies, for a device that answers every call with the unsupported code (what a telnet device answers to an operation it does not support), that a fleet run reports it as a failed entry with the
	/// code after one attempt and no timer, and that the rest of the fleet is not held back by it.
	/// </summary>
	[Fact]
	public async Task FleetRun_DeviceAnswersUnsupported_IsAFailedEntryAfterOneAttemptAndTheRestRun()
	{
		// Arrange
		await using NetTillerOrchestrationHarness harness = await NetTillerOrchestrationHarness.StartAsync(cancellationToken: TestContext.Current.CancellationToken);
		harness.Fleet.Device("r2").OnCommand = (_, _) => throw Failure(DeviceErrorCodes.UNSUPPORTED);
		DeviceTargetV2[] targets = OrchestrationTestData.Targets(3);
		FleetRunInputV2 input = new(targets, OrchestrationTestData.ShowSpec) { Retry = OrchestrationTestData.FastRetry };

		// Act
		HarnessRun<FleetResultV2> run = await harness.RunAsync<FleetResultV2>(ORCH_FLEET_RUN_NAME, ORCH_FLEET_RUN_VERSION, input, TestContext.Current.CancellationToken);

		// Assert
		FleetSummaryV2 summary = run.Result.Summary;
		FleetDeviceEntryV2 entry = summary.Devices.Single(static device => device.Name == "r2");
		Assert.True(entry.Failed);
		Assert.Equal(DeviceErrorCodes.UNSUPPORTED, entry.ErrorCode);
		Assert.Equal(1, summary.Failed);
		Assert.Equal(2, summary.Succeeded);
		Assert.Equal(1, harness.Fleet.Device("r2").Calls("Batch"));
		Assert.Equal(0, OrchestrationTestData.TimerCount(await harness.GetHistoryAsync(run.Instance)));
	}

	/// <summary>
	/// Verifies that a push to a device that answers every call with the unsupported code ends as failed with the code after one attempt of each call it makes, without a read-back, a rollback or a timer, and
	/// without asking an operator to look at the device (nothing was sent to it).
	/// </summary>
	[Fact]
	public async Task Push_DeviceAnswersUnsupported_FailsAtTheGuardWithNothingSent()
	{
		// Arrange
		await using NetTillerOrchestrationHarness harness = await NetTillerOrchestrationHarness.StartAsync(cancellationToken: TestContext.Current.CancellationToken);
		FakeDevice device = harness.Fleet.Device("r1");
		device.OnCommand = (_, _) => throw Failure(DeviceErrorCodes.UNSUPPORTED);
		ConfigChangeV2 change = OrchestrationTestData.NtpChange with { Guard = new DeviceConfigGuardV2("show running-config", SkipIfMatches: "ntp server 10\\.0\\.0\\.1") };
		ConfigPushInputV2 input = new(OrchestrationTestData.Target("r1"), change) { Retry = OrchestrationTestData.FastRetry };

		// Act
		HarnessRun<ConfigPushResultV2> run = await harness.RunAsync<ConfigPushResultV2>(ORCH_CONFIG_PUSH_NAME, ORCH_CONFIG_PUSH_VERSION, input, TestContext.Current.CancellationToken);

		// Assert
		Assert.Equal(ConfigPushOutcome.Failed, run.Result.Outcome);
		Assert.Equal(DeviceErrorCodes.UNSUPPORTED, run.Result.ErrorCode);
		Assert.False(run.Result.PartiallyApplied);
		Assert.False(run.Result.RollbackAttempted);
		Assert.DoesNotContain("pre-change state", run.Result.Error, StringComparison.Ordinal);
		Assert.Equal(1, device.Calls("Command"));
		Assert.Equal(0, device.Calls("Send"));
		Assert.Equal(0, device.Calls("Get"));
		Assert.Equal(0, OrchestrationTestData.TimerCount(await harness.GetHistoryAsync(run.Instance)));
	}

	#endregion

	#region A device left in an unknown state asks for an operator

	/// <summary>
	/// Verifies that the port-down orchestration asks for an operator when the shutdown it pushed never verified and its rollback was rejected: the interface may be left shut down, which is an unknown device
	/// and never a clean failure.
	/// </summary>
	[Fact]
	public async Task PortDown_ShutdownNeverVerifiesAndTheRollbackIsRejected_RequiresAnOperator()
	{
		// Arrange
		await using NetTillerOrchestrationHarness harness = await NetTillerOrchestrationHarness.StartAsync(cancellationToken: TestContext.Current.CancellationToken);
		FakeDevice device = harness.Fleet.Device("r1");
		device.OnCommand = (_, _) => "GigabitEthernet0/1 is up, line protocol is down (notconnect)";
		device.OnSendConfig = (index, _) => index == 0 ? null : new DeviceConfigResultV2(Applied: false, ErrorDetected: true, ErrorLine: "no shutdown");
		PortDownInputV2 input = new(new DeviceTargetV2("r1", "r1", DeviceType: "cisco_ios"), ["GigabitEthernet0/1"])
		{
			Actions = PortDownActions.DiagnoseAndRemediate,
			HoldDown = TimeSpan.Zero,
			BounceDelay = TimeSpan.Zero,
			RecoveryTimeout = TimeSpan.FromMilliseconds(100),
			RecoveryInterval = TimeSpan.FromMilliseconds(20),
			StabilizationPeriod = TimeSpan.Zero,
			Retry = OrchestrationTestData.FastRetry,
		};

		// Act
		HarnessRun<PortDownResultV2> run = await harness.RunAsync<PortDownResultV2>(ORCH_PORT_DOWN_NAME, ORCH_PORT_DOWN_VERSION, input, TestContext.Current.CancellationToken);

		// Assert
		PortDownInterfaceResultV2 entry = Assert.Single(run.Result.Interfaces);
		Assert.Equal(PortDownOutcome.RemediationFailed, entry.Outcome);
		Assert.True(entry.RequiresOperator);
		Assert.Equal(2, device.Calls("Send"));
	}

	#endregion
}
