// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using DurableTask.Core.History;

using GoldBull.NetTiller.DTFx.Harness;

using Newtonsoft.Json.Linq;

using static GoldBull.NetTiller.DTFx.NetTillerDTFxConstants;

namespace GoldBull.NetTiller.DTFx.Orchestrations;

/// <summary>
/// Runs the safe configuration push on the real in-process engine for the three states of a rollback (rolled back, not needed, unknown): a push that leaves the device in an unknown state
/// ends as failed and partially applied with an operator-facing reason that comes first in the text, a rollback in effect ends as rolled back, and "not needed" never clears what the counts of the
/// worker say.
/// </summary>
/// <remarks>
/// Every run's history is replayed offline by the harness, so each branch is also proven deterministic.
/// </remarks>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class PushRollbackStateTests
{
	private const string ADVICE = "The device may not be in its pre-change state. Read its configuration before sending anything to it again.";

	private static readonly TimeSpan _window = TimeSpan.FromMilliseconds(200);

	private static Task<HarnessRun<ConfigPushResultV2>> PushAsync(NetTillerOrchestrationHarness harness, ConfigChangeV2 change)
		=> harness.RunAsync<ConfigPushResultV2>(ORCH_CONFIG_PUSH_NAME, ORCH_CONFIG_PUSH_VERSION, new ConfigPushInputV2(OrchestrationTestData.Target("r1"), change) { Retry = OrchestrationTestData.FastRetry }, TestContext.Current.CancellationToken);

	private static ConfigChangeV2 ChangeThatNeverVerifies(bool withRollback) => OrchestrationTestData.NtpChange with
	{
		Verify = OrchestrationTestData.NtpVerify with { Timeout = _window },
		RollbackCommands = withRollback ? OrchestrationTestData.NtpChange.RollbackCommands : null,
	};

	private static DeviceConfigResultV2 Rejection(NetTillerRollbackOutcome rollback, bool rolledBackFlag, bool attempted, int linesSent, int? retained)
		=> new(Applied: false, ErrorDetected: true, ErrorLine: "bad", RolledBack: rolledBackFlag)
		{
			RollbackAttempted = attempted,
			Rollback = rollback,
			FailureKind = DeviceFailureKind.ConfigRejected,
			IsRetriable = false,
			LinesSent = linesSent,
			RetainedLineCount = retained,
		};

	#region A raised failure

	/// <summary>
	/// Verifies that an activity that raised after a rollback that did not succeed ends as failed, partially applied, with the advice first in the text and the failure's own message after it.
	/// </summary>
	[Fact]
	public async Task Push_ApplyFailsAfterARollbackThatFailed_PutsTheAdviceBeforeTheMessage()
	{
		// Arrange
		await using NetTillerOrchestrationHarness harness = await NetTillerOrchestrationHarness.StartAsync(cancellationToken: TestContext.Current.CancellationToken);
		harness.Fleet.Device("r1").OnSendConfig = (_, _) => throw NetTillerFailure.Create(DeviceErrorCodes.TIMEOUT, "The device stopped answering.", NetTillerRollbackOutcome.Unknown, partiallyApplied: false, rollbackAttempted: true);

		// Act
		HarnessRun<ConfigPushResultV2> run = await PushAsync(harness, OrchestrationTestData.NtpChange);

		// Assert
		Assert.Equal(ConfigPushOutcome.Failed, run.Result.Outcome);
		Assert.True(run.Result.PartiallyApplied);
		Assert.StartsWith(ADVICE, run.Result.Error, StringComparison.Ordinal);
		Assert.Contains("The device stopped answering.", run.Result.Error, StringComparison.Ordinal);
	}

	/// <summary>
	/// Verifies that the advice survives the bound on the text of the error: a failure with a long message still starts with it, and the whole text stays within the bound.
	/// </summary>
	[Fact]
	public async Task Push_ApplyFailsInAnUnknownStateWithALongMessage_KeepsTheAdviceWithinTheBound()
	{
		// Arrange
		await using NetTillerOrchestrationHarness harness = await NetTillerOrchestrationHarness.StartAsync(cancellationToken: TestContext.Current.CancellationToken);
		string message = new('x', 2000);
		harness.Fleet.Device("r1").OnSendConfig = (_, _) => throw NetTillerFailure.Create(DeviceErrorCodes.TIMEOUT, message, NetTillerRollbackOutcome.Unknown, partiallyApplied: true, rollbackAttempted: true);

		// Act
		HarnessRun<ConfigPushResultV2> run = await PushAsync(harness, OrchestrationTestData.NtpChange);

		// Assert
		Assert.StartsWith(ADVICE, run.Result.Error, StringComparison.Ordinal);
		Assert.True(run.Result.Error!.Length <= NetTillerOrchestrationSupport.MAX_ERROR_LENGTH);
	}

	/// <summary>
	/// Verifies that an activity that raised after a rollback that succeeded ends as rolled back, not partially applied, and with no advice in the text: the device is in its pre-change state.
	/// </summary>
	[Fact]
	public async Task Push_ApplyFailsAfterARollbackThatSucceeded_HasNoAdvice()
	{
		// Arrange
		await using NetTillerOrchestrationHarness harness = await NetTillerOrchestrationHarness.StartAsync(cancellationToken: TestContext.Current.CancellationToken);
		harness.Fleet.Device("r1").OnSendConfig = (_, _) => throw NetTillerFailure.Create(DeviceErrorCodes.TIMEOUT, "The device stopped answering.", NetTillerRollbackOutcome.RolledBack);

		// Act
		HarnessRun<ConfigPushResultV2> run = await PushAsync(harness, OrchestrationTestData.NtpChange);

		// Assert
		Assert.Equal(ConfigPushOutcome.RolledBack, run.Result.Outcome);
		Assert.False(run.Result.PartiallyApplied);
		Assert.DoesNotContain("pre-change state", run.Result.Error, StringComparison.Ordinal);
	}

	#endregion

	#region A returned rejection

	/// <summary>
	/// Verifies a returned rejection in each state of the rollback and with each count: the outcome, the partial flag, the attempt, and whether the operator is told to read the device. An unknown rollback is
	/// partial whatever the counts say; "not needed" does not clear a count that says lines went out; a rollback in effect restores the device.
	/// </summary>
	/// <param name="rollback">What the worker reports about the rollback.</param>
	/// <param name="attempted">Whether the worker sent rollback lines.</param>
	/// <param name="linesSent">The lines the worker wrote.</param>
	/// <param name="retained">The retained count, or <see langword="null"/>.</param>
	/// <param name="expectedOutcome">The expected outcome.</param>
	/// <param name="expectedPartiallyApplied">Whether the result is flagged as partially applied.</param>
	[Theory]
	[InlineData(NetTillerRollbackOutcome.RolledBack, true, 3, 0, ConfigPushOutcome.RolledBack, false)]
	[InlineData(NetTillerRollbackOutcome.Unknown, true, 3, 0, ConfigPushOutcome.Failed, true)]
	[InlineData(NetTillerRollbackOutcome.Unknown, false, 3, 2, ConfigPushOutcome.Failed, true)]
	[InlineData(NetTillerRollbackOutcome.NotNeeded, false, 1, null, ConfigPushOutcome.Failed, false)]
	[InlineData(NetTillerRollbackOutcome.NotNeeded, false, 3, 0, ConfigPushOutcome.Failed, false)]
	[InlineData(NetTillerRollbackOutcome.NotNeeded, false, 3, null, ConfigPushOutcome.Failed, true)]
	[InlineData(NetTillerRollbackOutcome.NotNeeded, false, 3, 2, ConfigPushOutcome.Failed, true)]
	public async Task Push_ReturnedRejection_ReadsTheRollbackAndTheCountsAndTheMostCautiousWins(NetTillerRollbackOutcome rollback, bool attempted, int linesSent, int? retained, ConfigPushOutcome expectedOutcome, bool expectedPartiallyApplied)
	{
		// Arrange
		await using NetTillerOrchestrationHarness harness = await NetTillerOrchestrationHarness.StartAsync(cancellationToken: TestContext.Current.CancellationToken);
		DeviceConfigResultV2 rejection = Rejection(rollback, rollback == NetTillerRollbackOutcome.RolledBack, attempted, linesSent, retained);
		harness.Fleet.Device("r1").OnSendConfig = (_, _) => rejection;

		// Act
		HarnessRun<ConfigPushResultV2> run = await PushAsync(harness, OrchestrationTestData.NtpChange);

		// Assert
		ConfigPushResultV2 result = run.Result;
		Assert.Equal(expectedOutcome, result.Outcome);
		Assert.Equal(DeviceErrorCodes.CONFIG_REJECTED, result.ErrorCode);
		Assert.Equal(expectedPartiallyApplied, result.PartiallyApplied);
		Assert.Equal(attempted, result.RollbackAttempted);
		Assert.False(result.ChangeApplied);
		Assert.Equal(expectedPartiallyApplied, result.Error!.StartsWith(ADVICE, StringComparison.Ordinal));
		Assert.Equal(1, harness.Fleet.Device("r1").Calls("Send"));
	}

	/// <summary>
	/// Verifies that a worker that sets only the flag of a rollback that succeeded (it never reports the three states) is still read as rolled back, and that the same flag next to an unknown
	/// rollback is not: the more cautious report wins.
	/// </summary>
	/// <param name="rollback">What the worker reports next to the flag.</param>
	/// <param name="expectedOutcome">The expected outcome.</param>
	[Theory]
	[InlineData(NetTillerRollbackOutcome.NotNeeded, ConfigPushOutcome.RolledBack)]
	[InlineData(NetTillerRollbackOutcome.RolledBack, ConfigPushOutcome.RolledBack)]
	[InlineData(NetTillerRollbackOutcome.Unknown, ConfigPushOutcome.Failed)]
	public async Task Push_ReturnedRejectionWithTheRolledBackFlag_IsReadWithTheStateTheWorkerReports(NetTillerRollbackOutcome rollback, ConfigPushOutcome expectedOutcome)
	{
		// Arrange
		await using NetTillerOrchestrationHarness harness = await NetTillerOrchestrationHarness.StartAsync(cancellationToken: TestContext.Current.CancellationToken);
		DeviceConfigResultV2 rejection = Rejection(rollback, rolledBackFlag: true, attempted: true, linesSent: 3, retained: null);
		harness.Fleet.Device("r1").OnSendConfig = (_, _) => rejection;

		// Act
		HarnessRun<ConfigPushResultV2> run = await PushAsync(harness, OrchestrationTestData.NtpChange);

		// Assert
		Assert.Equal(expectedOutcome, run.Result.Outcome);
		Assert.Equal(expectedOutcome == ConfigPushOutcome.Failed, run.Result.PartiallyApplied);
		Assert.True(run.Result.RollbackAttempted);
	}

	#endregion

	#region A partial push on a shared candidate

	/// <summary>
	/// Verifies that a change of three lines whose third the device rejects, with rollback commands and a commit, leaves the live configuration alone on the platforms with a shared candidate: the candidate is discarded
	/// and nothing is committed, so the inverse of a line that the live configuration already held (and the change did not add) is never sent, where committed inverse lines would delete it.
	/// </summary>
	/// <param name="platformName">The platform.</param>
	[Theory]
	[InlineData(nameof(FakePlatform.Junos))]
	[InlineData(nameof(FakePlatform.PanOs))]
	public async Task Push_PartialPushOnASharedCandidateWithRollbackCommands_LeavesTheLiveConfigurationAlone(string platformName)
	{
		// Arrange
		await using NetTillerOrchestrationHarness harness = await NetTillerOrchestrationHarness.StartAsync(cancellationToken: TestContext.Current.CancellationToken);
		FakeDevice device = harness.Fleet.Device("r1");
		device.Platform = Enum.Parse<FakePlatform>(platformName);
		device.Running.AddRange(["hostname r1", "ntp server 10.0.0.3"]);
		ConfigChangeV2 change = new(["ntp server 10.0.0.2", "ntp server 10.0.0.3", "ntp server " + FakeDevice.REJECT_MARKER])
		{
			Verify = OrchestrationTestData.NtpVerify,
			RollbackCommands = ["no ntp server 10.0.0.2", "no ntp server 10.0.0.3"],
			CommitAfter = true,
			SaveMode = ConfigPushSaveMode.None,
		};

		// Act
		HarnessRun<ConfigPushResultV2> run = await PushAsync(harness, change);

		// Assert
		ConfigPushResultV2 result = run.Result;
		Assert.Equal(ConfigPushOutcome.Failed, result.Outcome);
		Assert.Equal(DeviceErrorCodes.CONFIG_REJECTED, result.ErrorCode);
		Assert.False(result.PartiallyApplied);
		Assert.False(result.ChangeApplied);
		Assert.False(result.RollbackAttempted);
		Assert.Equal(["hostname r1", "ntp server 10.0.0.3"], device.Running);
		Assert.True(device.CandidateIsClean);
		Assert.Empty(device.CandidateLines);
		Assert.DoesNotContain(device.ConfigRequests, static request => request.Commands.Any(static line => line.StartsWith("no ", StringComparison.Ordinal)));
	}

	#endregion

	#region After the verification

	/// <summary>
	/// Verifies that a push whose verification never passes, with no rollback commands to run, ends as failed with the change on the device and tells the operator to read it before it is touched
	/// again: the change is there and nothing restored it.
	/// </summary>
	[Fact]
	public async Task Push_VerifyNeverPassesAndThereIsNoRollback_EndsFailedWithTheChangeAppliedAndTheAdvice()
	{
		// Arrange
		await using NetTillerOrchestrationHarness harness = await NetTillerOrchestrationHarness.StartAsync(cancellationToken: TestContext.Current.CancellationToken);
		FakeDevice device = harness.Fleet.Device("r1");
		device.OnCommand = (_, _) => "hostname r1";

		// Act
		HarnessRun<ConfigPushResultV2> run = await PushAsync(harness, ChangeThatNeverVerifies(withRollback: false));

		// Assert
		ConfigPushResultV2 result = run.Result;
		Assert.Equal(ConfigPushOutcome.Failed, result.Outcome);
		Assert.Equal(DeviceErrorCodes.VERIFY_FAILED, result.ErrorCode);
		Assert.True(result.ChangeApplied);
		Assert.False(result.RollbackAttempted);
		Assert.StartsWith(ADVICE, result.Error, StringComparison.Ordinal);
		Assert.Equal(1, device.Calls("Send"));
	}

	/// <summary>
	/// Verifies that a push whose verification never passes and whose rollback is rejected ends as failed with the change still on the device, the attempt reported, and the advice first.
	/// </summary>
	[Fact]
	public async Task Push_VerifyNeverPassesAndTheRollbackIsRejected_EndsFailedWithTheChangeAppliedAndTheAdvice()
	{
		// Arrange
		await using NetTillerOrchestrationHarness harness = await NetTillerOrchestrationHarness.StartAsync(cancellationToken: TestContext.Current.CancellationToken);
		FakeDevice device = harness.Fleet.Device("r1");
		device.OnCommand = (_, _) => "hostname r1";
		device.OnSendConfig = (index, _) => index == 0 ? null : new DeviceConfigResultV2(Applied: false, ErrorDetected: true, ErrorLine: "no ntp server 10.0.0.1");

		// Act
		HarnessRun<ConfigPushResultV2> run = await PushAsync(harness, ChangeThatNeverVerifies(withRollback: true));

		// Assert
		ConfigPushResultV2 result = run.Result;
		Assert.Equal(ConfigPushOutcome.Failed, result.Outcome);
		Assert.Equal(DeviceErrorCodes.VERIFY_FAILED, result.ErrorCode);
		Assert.True(result.ChangeApplied);
		Assert.True(result.RollbackAttempted);
		Assert.StartsWith(ADVICE, result.Error, StringComparison.Ordinal);
		Assert.Equal(2, device.Calls("Send"));
	}

	/// <summary>
	/// Verifies that a push whose verification never passes and whose rollback succeeds ends as rolled back with the reason of the verification and no advice: the device is in its pre-change state.
	/// </summary>
	[Fact]
	public async Task Push_VerifyNeverPassesAndTheRollbackSucceeds_EndsRolledBackWithoutTheAdvice()
	{
		// Arrange
		await using NetTillerOrchestrationHarness harness = await NetTillerOrchestrationHarness.StartAsync(cancellationToken: TestContext.Current.CancellationToken);
		FakeDevice device = harness.Fleet.Device("r1");
		device.OnCommand = (_, _) => "hostname r1";

		// Act
		HarnessRun<ConfigPushResultV2> run = await PushAsync(harness, ChangeThatNeverVerifies(withRollback: true));

		// Assert
		ConfigPushResultV2 result = run.Result;
		Assert.Equal(ConfigPushOutcome.RolledBack, result.Outcome);
		Assert.Equal(DeviceErrorCodes.VERIFY_FAILED, result.ErrorCode);
		Assert.False(result.ChangeApplied);
		Assert.True(result.RollbackAttempted);
		Assert.DoesNotContain("pre-change state", result.Error, StringComparison.Ordinal);
	}

	/// <summary>
	/// Verifies that a push that succeeded carries no error and no advice.
	/// </summary>
	[Fact]
	public async Task Push_Applied_HasNoErrorAndNoAdvice()
	{
		// Arrange
		await using NetTillerOrchestrationHarness harness = await NetTillerOrchestrationHarness.StartAsync(cancellationToken: TestContext.Current.CancellationToken);

		// Act
		HarnessRun<ConfigPushResultV2> run = await PushAsync(harness, OrchestrationTestData.NtpChange);

		// Assert
		Assert.Equal(ConfigPushOutcome.Applied, run.Result.Outcome);
		Assert.Null(run.Result.Error);
		Assert.False(run.Result.PartiallyApplied);
	}

	#endregion

	#region In a fleet

	/// <summary>
	/// Pins what a fleet push reports of a device it left in an unknown state: the entry is a failed one (it counts against the budget) with the code of the failure, and the entry does not carry the advice; the
	/// advice and the partial flag are in the result of the push of that device, which the fleet records as the result of its child.
	/// </summary>
	[Fact]
	public async Task FleetPush_ChildLeftInAnUnknownState_IsAFailedEntryAndTheResultOfTheChildCarriesTheAdvice()
	{
		// Arrange
		await using NetTillerOrchestrationHarness harness = await NetTillerOrchestrationHarness.StartAsync(cancellationToken: TestContext.Current.CancellationToken);
		harness.Fleet.Device("r2").OnSendConfig = static (_, _) => Rejection(NetTillerRollbackOutcome.Unknown, rolledBackFlag: false, attempted: true, linesSent: 3, retained: null);
		FleetPushInputV2 input = new(OrchestrationTestData.Targets(2), OrchestrationTestData.NtpChange) { CanaryCount = 0, WaveSize = 2, MaxFailurePercent = 100, Retry = OrchestrationTestData.FastRetry };

		// Act
		HarnessRun<FleetPushResultV2> run = await harness.RunAsync<FleetPushResultV2>(ORCH_FLEET_PUSH_NAME, ORCH_FLEET_PUSH_VERSION, input, TestContext.Current.CancellationToken);

		// Assert
		FleetDeviceEntryV2 uncertain = run.Result.Summary.Devices.Single(static entry => entry.Name == "r2");
		Assert.True(uncertain.Failed);
		Assert.Equal("Failed", uncertain.Outcome);
		Assert.Equal(DeviceErrorCodes.CONFIG_REJECTED, uncertain.ErrorCode);
		Assert.False(run.Result.Summary.Devices.Single(static entry => entry.Name == "r1").Failed);
		Assert.Equal(1, run.Result.Summary.Failed);

		IReadOnlyList<HistoryEvent> history = await harness.GetHistoryAsync(run.Instance);
		JObject child = history.OfType<SubOrchestrationInstanceCompletedEvent>().Select(static completed => JObject.Parse(completed.Result!)).Single(static result => (string?)result["deviceName"] == "r2");
		Assert.True((bool)child["partiallyApplied"]!);
		Assert.StartsWith(ADVICE, (string?)child["error"], StringComparison.Ordinal);
	}

	#endregion
}
