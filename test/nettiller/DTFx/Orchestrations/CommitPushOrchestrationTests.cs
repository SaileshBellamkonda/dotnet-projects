// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using DurableTask.Core.History;

using GoldBull.NetTiller.DTFx.Harness;

using static GoldBull.NetTiller.DTFx.NetTillerDTFxConstants;

namespace GoldBull.NetTiller.DTFx.Orchestrations;

/// <summary>
/// Runs the safe configuration push against fake devices that model the commit-model platforms (IOS-XR, Junos, PAN-OS, VyOS, Huawei
/// VRPv8): the candidate is separate from the running configuration, a commit moves it, XR/VyOS/VRPv8 discard it when the session ends, and
/// IOS-XR, Junos, and PAN-OS have no save command. The fake applies the same persistence rule as the activity, so a push that does not
/// commit is rejected before the device is changed.
/// </summary>
/// <remarks>
/// Every run goes through the real in-process engine and its history is replayed offline by the harness afterwards, so each branch here is
/// also proven deterministic: an orchestration body that decided differently on replay would make the run throw.
/// </remarks>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class CommitPushOrchestrationTests
{
	private static readonly TimeSpan _window = TimeSpan.FromMilliseconds(300);

	/// <summary>The change every test applies, committed, not saved, with a short read-back window.</summary>
	private static ConfigChangeV2 CommitChange(ConfigChangeV2? baseChange = null)
		=> (baseChange ?? OrchestrationTestData.NtpChange) with { CommitAfter = true, SaveMode = ConfigPushSaveMode.None, CommitReconcileTimeout = _window };

	private static ConfigChangeV2 NeverConvergingVerify(ConfigChangeV2 change)
		=> change with { Verify = OrchestrationTestData.NtpVerify with { Timeout = _window } };

	private static Task<HarnessRun<ConfigPushResultV2>> PushAsync(NetTillerOrchestrationHarness harness, string device, ConfigChangeV2 change)
		=> harness.RunAsync<ConfigPushResultV2>(ORCH_CONFIG_PUSH_NAME, ORCH_CONFIG_PUSH_VERSION, new ConfigPushInputV2(OrchestrationTestData.Target(device), change) { Retry = OrchestrationTestData.FastRetry }, TestContext.Current.CancellationToken);

	private static FakeDevice Device(NetTillerOrchestrationHarness harness, string name, FakePlatform platform, params IReadOnlyList<string> running)
	{
		FakeDevice device = harness.Fleet.Device(name);
		device.Platform = platform;
		device.Running.AddRange(running);
		return device;
	}

	private static FakeCommitResult Landed(FakeDevice device)
	{
		device.CommitCandidate();
		return FakeCommitResult.Unconfirmed;
	}

	#region Commit and save per platform

	/// <summary>
	/// Verifies the happy path on IOS-XR: the change is sent and committed in one call, verification reads the committed configuration, and nothing is saved because XR has no save command and the commit persists.
	/// </summary>
	[Fact]
	public async Task Push_CommitOnXr_AppliesVerifiesAndDoesNotSave()
	{
		// Arrange
		await using NetTillerOrchestrationHarness harness = await NetTillerOrchestrationHarness.StartAsync(cancellationToken: TestContext.Current.CancellationToken);
		FakeDevice device = Device(harness, "r1", FakePlatform.CiscoXr, "hostname r1");

		// Act
		HarnessRun<ConfigPushResultV2> run = await PushAsync(harness, "r1", CommitChange());

		// Assert
		ConfigPushResultV2 result = run.Result;
		Assert.Equal(ConfigPushOutcome.Applied, result.Outcome);
		Assert.True(result.ChangeApplied);
		Assert.True(result.Committed);
		Assert.False(result.CommitReconciled);
		Assert.False(result.Saved);
		Assert.False(result.SaveUnsupported);
		Assert.Null(result.ErrorCode);
		Assert.Equal(["Get", "Send", "Batch", "Get"], harness.Fleet.Operations("r1"));
		Assert.Equal(["hostname r1", "ntp server 10.0.0.1"], device.Running);
		Assert.Empty(device.CandidateLines);
		DeviceConfigRequestV2 request = Assert.Single(device.ConfigRequests);
		Assert.Equal(DeviceConfigOptions.SkipOutput | DeviceConfigOptions.OnErrorReturnOutput | DeviceConfigOptions.CommitAfter, request.Options);
		Assert.NotEqual(result.BeforeSha256, result.AfterSha256);
	}

	/// <summary>
	/// Verifies that VyOS and Huawei VRPv8, which have a save command, save after the change was committed and verified, and that the save is a separate call after the verification.
	/// </summary>
	/// <param name="platformName">The platform.</param>
	[Theory]
	[InlineData(nameof(FakePlatform.VyOs))]
	[InlineData(nameof(FakePlatform.HuaweiVrpV8))]
	public async Task Push_CommitThenSaveOnPlatformsWithASaveCommand_SavesAfterVerification(string platformName)
	{
		// Arrange
		await using NetTillerOrchestrationHarness harness = await NetTillerOrchestrationHarness.StartAsync(cancellationToken: TestContext.Current.CancellationToken);
		FakeDevice device = Device(harness, "r1", Enum.Parse<FakePlatform>(platformName), "hostname r1");
		ConfigChangeV2 change = CommitChange() with { SaveMode = ConfigPushSaveMode.Save };

		// Act
		HarnessRun<ConfigPushResultV2> run = await PushAsync(harness, "r1", change);

		// Assert
		Assert.Equal(ConfigPushOutcome.Applied, run.Result.Outcome);
		Assert.True(run.Result.Committed);
		Assert.True(run.Result.Saved);
		Assert.False(run.Result.SaveUnsupported);
		Assert.Equal(["Get", "Send", "Batch", "Save", "Get"], harness.Fleet.Operations("r1"));
		Assert.Equal(["hostname r1", "ntp server 10.0.0.1"], device.Startup);
	}

	/// <summary>
	/// Verifies that a requested save on a platform without a save command is refused before the first line: the push fails with Unsupported, nothing is applied or committed, and no save is attempted.
	/// </summary>
	/// <param name="platformName">The platform.</param>
	[Theory]
	[InlineData(nameof(FakePlatform.CiscoXr))]
	[InlineData(nameof(FakePlatform.Junos))]
	[InlineData(nameof(FakePlatform.PanOs))]
	public async Task Push_SaveRequestedOnAPlatformWithoutASaveCommand_IsRefusedBeforeAnythingIsApplied(string platformName)
	{
		// Arrange
		await using NetTillerOrchestrationHarness harness = await NetTillerOrchestrationHarness.StartAsync(cancellationToken: TestContext.Current.CancellationToken);
		FakeDevice device = Device(harness, "r1", Enum.Parse<FakePlatform>(platformName), "hostname r1");
		ConfigChangeV2 change = CommitChange() with { SaveMode = ConfigPushSaveMode.Save };

		// Act
		HarnessRun<ConfigPushResultV2> run = await PushAsync(harness, "r1", change);

		// Assert
		ConfigPushResultV2 result = run.Result;
		Assert.Equal(ConfigPushOutcome.Failed, result.Outcome);
		Assert.Equal(DeviceErrorCodes.UNSUPPORTED, result.ErrorCode);
		Assert.False(result.ChangeApplied);
		Assert.False(result.PartiallyApplied);
		Assert.False(result.Committed);
		Assert.False(result.Saved);
		Assert.Equal(0, device.Calls("Save"));
		Assert.Equal(1, device.Calls("Send"));
		Assert.DoesNotContain("ntp server 10.0.0.1", device.Running);
		Assert.True(Assert.Single(device.ConfigRequests).RequireSaveSupport);
	}

	/// <summary>
	/// Verifies the mode for fleets that mix platforms: the save is attempted everywhere, kept where the platform has a save command, and reported as unsupported (not skipped silently) where it has none, and every push still ends as applied.
	/// </summary>
	/// <param name="platformName">The platform.</param>
	/// <param name="expectSaved">Whether the platform can save.</param>
	[Theory]
	[InlineData(nameof(FakePlatform.CiscoXr), false)]
	[InlineData(nameof(FakePlatform.Junos), false)]
	[InlineData(nameof(FakePlatform.PanOs), false)]
	[InlineData(nameof(FakePlatform.VyOs), true)]
	[InlineData(nameof(FakePlatform.HuaweiVrpV8), true)]
	public async Task Push_SaveIfSupported_SavesWherePossibleAndReportsWhereNot(string platformName, bool expectSaved)
	{
		// Arrange
		await using NetTillerOrchestrationHarness harness = await NetTillerOrchestrationHarness.StartAsync(cancellationToken: TestContext.Current.CancellationToken);
		FakeDevice device = Device(harness, "r1", Enum.Parse<FakePlatform>(platformName), "hostname r1");
		ConfigChangeV2 change = CommitChange() with { SaveMode = ConfigPushSaveMode.SaveIfSupported };

		// Act
		HarnessRun<ConfigPushResultV2> run = await PushAsync(harness, "r1", change);

		// Assert
		ConfigPushResultV2 result = run.Result;
		Assert.Equal(ConfigPushOutcome.Applied, result.Outcome);
		Assert.Null(result.ErrorCode);
		Assert.True(result.Committed);
		Assert.Equal(expectSaved, result.Saved);
		Assert.Equal(!expectSaved, result.SaveUnsupported);
		Assert.Equal(1, device.Calls("Save"));
		Assert.Equal(expectSaved ? ["hostname r1", "ntp server 10.0.0.1"] : [], device.Startup);
	}

	/// <summary>
	/// Verifies that SaveIfSupported accepts only an unsupported save: any other save failure still fails the push.
	/// </summary>
	[Fact]
	public async Task Push_SaveIfSupportedAndTheSaveTimesOut_Fails()
	{
		// Arrange
		await using NetTillerOrchestrationHarness harness = await NetTillerOrchestrationHarness.StartAsync(cancellationToken: TestContext.Current.CancellationToken);
		FakeDevice device = Device(harness, "r1", FakePlatform.VyOs);
		device.OnSaveConfig = _ => throw NetTillerFailure.Create(DeviceErrorCodes.TIMEOUT, "The save timed out.");

		// Act
		HarnessRun<ConfigPushResultV2> run = await PushAsync(harness, "r1", CommitChange() with { SaveMode = ConfigPushSaveMode.SaveIfSupported });

		// Assert
		Assert.Equal(ConfigPushOutcome.Failed, run.Result.Outcome);
		Assert.Equal(DeviceErrorCodes.TIMEOUT, run.Result.ErrorCode);
		Assert.False(run.Result.SaveUnsupported);
		Assert.True(run.Result.ChangeApplied);
	}

	#endregion

	#region Guard rejection and requests

	/// <summary>
	/// Verifies that a push that does not ask for a commit is rejected by the persistence rule before the device is changed, on every commit-model platform, and that the orchestration returns this as a failed outcome with ConfigRejected instead of faulting.
	/// </summary>
	/// <param name="platformName">The platform.</param>
	[Theory]
	[InlineData(nameof(FakePlatform.CiscoXr))]
	[InlineData(nameof(FakePlatform.Junos))]
	[InlineData(nameof(FakePlatform.PanOs))]
	[InlineData(nameof(FakePlatform.VyOs))]
	[InlineData(nameof(FakePlatform.HuaweiVrpV8))]
	public async Task Push_WithoutCommitOnACommitModelPlatform_ReturnsConfigRejectedWithoutChangingTheDevice(string platformName)
	{
		// Arrange
		await using NetTillerOrchestrationHarness harness = await NetTillerOrchestrationHarness.StartAsync(cancellationToken: TestContext.Current.CancellationToken);
		FakeDevice device = Device(harness, "r1", Enum.Parse<FakePlatform>(platformName), "hostname r1");
		ConfigChangeV2 change = OrchestrationTestData.NtpChange with { SaveMode = ConfigPushSaveMode.None };

		// Act
		HarnessRun<ConfigPushResultV2> run = await PushAsync(harness, "r1", change);

		// Assert
		Assert.Equal(OrchestrationStatus.Completed, run.State.OrchestrationStatus);
		ConfigPushResultV2 result = run.Result;
		Assert.Equal(ConfigPushOutcome.Failed, result.Outcome);
		Assert.Equal(DeviceErrorCodes.CONFIG_REJECTED, result.ErrorCode);
		Assert.False(result.ChangeApplied);
		Assert.False(result.Committed);
		Assert.False(result.RollbackAttempted);
		Assert.Equal(["Get", "Send", "Get"], harness.Fleet.Operations("r1"));
		Assert.Equal(["hostname r1"], device.Running);
		Assert.Empty(device.CandidateLines);
		Assert.Equal(result.BeforeSha256, result.AfterSha256);
	}

	/// <summary>
	/// Verifies that a commit requested from a platform without a commit model fails with Unsupported and leaves the device alone.
	/// </summary>
	[Fact]
	public async Task Push_CommitOnAPlatformWithoutACommitModel_FailsAsUnsupported()
	{
		// Arrange
		await using NetTillerOrchestrationHarness harness = await NetTillerOrchestrationHarness.StartAsync(cancellationToken: TestContext.Current.CancellationToken);
		FakeDevice device = Device(harness, "r1", FakePlatform.Classic, "hostname r1");

		// Act
		HarnessRun<ConfigPushResultV2> run = await PushAsync(harness, "r1", CommitChange());

		// Assert
		Assert.Equal(ConfigPushOutcome.Failed, run.Result.Outcome);
		Assert.Equal(DeviceErrorCodes.UNSUPPORTED, run.Result.ErrorCode);
		Assert.False(run.Result.ChangeApplied);
		Assert.Equal(["hostname r1"], device.Running);
	}

	/// <summary>
	/// Verifies the compatibility of a push that does not commit: the apply request carries exactly the options and no commit timeout that it carried before commit-model platforms were supported, even when the commit timeout is set.
	/// </summary>
	[Fact]
	public async Task Push_WithoutCommit_SendsTheUnchangedRequestAndIgnoresCommitSettings()
	{
		// Arrange
		await using NetTillerOrchestrationHarness harness = await NetTillerOrchestrationHarness.StartAsync(cancellationToken: TestContext.Current.CancellationToken);
		FakeDevice device = harness.Fleet.Device("r1");
		ConfigChangeV2 change = OrchestrationTestData.NtpChange with { CommitTimeout = TimeSpan.FromSeconds(45), CommitReconcileTimeout = TimeSpan.FromSeconds(1) };

		// Act
		HarnessRun<ConfigPushResultV2> run = await PushAsync(harness, "r1", change);

		// Assert
		Assert.Equal(ConfigPushOutcome.Applied, run.Result.Outcome);
		Assert.False(run.Result.Committed);
		Assert.False(run.Result.CommitReconciled);
		Assert.True(run.Result.Saved);
		DeviceConfigRequestV2 request = Assert.Single(device.ConfigRequests);
		Assert.Equal(DeviceConfigOptions.SkipOutput | DeviceConfigOptions.OnErrorReturnOutput, request.Options);
		Assert.Null(request.CommitTimeout);
		Assert.Equal(["Get", "Send", "Batch", "Save", "Get"], harness.Fleet.Operations("r1"));
	}

	/// <summary>
	/// Verifies that the commit timeout of the change reaches both the apply and the rollback request.
	/// </summary>
	[Fact]
	public async Task Push_CommitTimeout_ReachesTheApplyAndTheRollbackRequests()
	{
		// Arrange
		await using NetTillerOrchestrationHarness harness = await NetTillerOrchestrationHarness.StartAsync(cancellationToken: TestContext.Current.CancellationToken);
		FakeDevice device = Device(harness, "r1", FakePlatform.CiscoXr, "hostname r1");
		device.OnCommand = (_, _) => "not converged";
		ConfigChangeV2 change = NeverConvergingVerify(CommitChange()) with { CommitTimeout = TimeSpan.FromSeconds(45) };

		// Act
		HarnessRun<ConfigPushResultV2> run = await PushAsync(harness, "r1", change);

		// Assert
		Assert.Equal(ConfigPushOutcome.RolledBack, run.Result.Outcome);
		Assert.Equal(2, device.ConfigRequests.Count);
		Assert.All(device.ConfigRequests, static request => Assert.Equal(TimeSpan.FromSeconds(45), request.CommitTimeout));
		Assert.All(device.ConfigRequests, static request => Assert.True(request.Options.HasFlag(DeviceConfigOptions.CommitAfter)));
	}

	#endregion

	#region Rollback after a committed change

	/// <summary>
	/// Verifies that a failed verification is undone by a separate commit of the rollback lines (the change was already committed, so the uncommitted in-session rollback would leave it in place), and that nothing is saved.
	/// </summary>
	[Fact]
	public async Task Push_VerificationFailsAfterCommit_RollsBackWithASeparateCommit()
	{
		// Arrange
		await using NetTillerOrchestrationHarness harness = await NetTillerOrchestrationHarness.StartAsync(cancellationToken: TestContext.Current.CancellationToken);
		FakeDevice device = Device(harness, "r1", FakePlatform.CiscoXr, "hostname r1");
		device.OnCommand = (_, _) => "not converged";
		ConfigChangeV2 change = NeverConvergingVerify(CommitChange());

		// Act
		HarnessRun<ConfigPushResultV2> run = await PushAsync(harness, "r1", change);

		// Assert
		ConfigPushResultV2 result = run.Result;
		Assert.Equal(ConfigPushOutcome.RolledBack, result.Outcome);
		Assert.Equal(DeviceErrorCodes.VERIFY_FAILED, result.ErrorCode);
		Assert.True(result.RollbackAttempted);
		Assert.False(result.ChangeApplied);
		Assert.True(result.Committed);
		Assert.False(result.CommitReconciled);
		Assert.False(result.Saved);
		Assert.Equal(2, device.Calls("Send"));
		Assert.Equal(0, device.Calls("Save"));
		Assert.Equal(["hostname r1"], device.Running);
		Assert.Equal(result.BeforeSha256, result.AfterSha256);
		DeviceConfigRequestV2 rollback = device.ConfigRequests[1];
		Assert.Equal(["no ntp server 10.0.0.1"], rollback.Commands);
		Assert.True(rollback.Options.HasFlag(DeviceConfigOptions.CommitAfter));
		Assert.Null(rollback.RollbackCommands);
	}

	/// <summary>
	/// Verifies that a line the device rejects while applying is reported as a failure that changed nothing: the rejected push was never committed, and no second call is made. The device
	/// (IOS-XR) keeps its candidate private to the session, so the line accepted before the rejected one is gone with it: no rollback is sent into that candidate, and the failure is not
	/// flagged as a partial change.
	/// </summary>
	[Fact]
	public async Task Push_LineRejectedWithCommit_FailsWithNothingCommitted()
	{
		// Arrange
		await using NetTillerOrchestrationHarness harness = await NetTillerOrchestrationHarness.StartAsync(cancellationToken: TestContext.Current.CancellationToken);
		FakeDevice device = Device(harness, "r1", FakePlatform.CiscoXr, "hostname r1");
		ConfigChangeV2 change = CommitChange() with { Commands = ["ntp server 10.0.0.1", FakeDevice.REJECT_MARKER + " bad line"] };

		// Act
		HarnessRun<ConfigPushResultV2> run = await PushAsync(harness, "r1", change);

		// Assert
		ConfigPushResultV2 result = run.Result;
		Assert.Equal(ConfigPushOutcome.Failed, result.Outcome);
		Assert.Equal(DeviceErrorCodes.CONFIG_REJECTED, result.ErrorCode);
		Assert.False(result.ChangeApplied);
		Assert.False(result.Committed);
		Assert.False(result.RollbackAttempted);
		Assert.False(result.PartiallyApplied);
		Assert.Equal(1, device.Calls("Send"));
		Assert.Equal(["hostname r1"], device.Running);
	}

	#endregion

	#region Commit whose outcome is unknown: applying

	/// <summary>
	/// Verifies that a commit that landed but was not confirmed is found by the read-back (the configuration changed and the verification passes), and the push continues as if it had been confirmed: no retry of the apply, no rollback.
	/// </summary>
	[Fact]
	public async Task Push_CommitUnknownButLanded_EndsAppliedAfterTheReadBack()
	{
		// Arrange
		await using NetTillerOrchestrationHarness harness = await NetTillerOrchestrationHarness.StartAsync(cancellationToken: TestContext.Current.CancellationToken);
		FakeDevice device = Device(harness, "r1", FakePlatform.CiscoXr, "hostname r1");
		device.OnCommit = _ => Landed(device);

		// Act
		HarnessRun<ConfigPushResultV2> run = await PushAsync(harness, "r1", CommitChange());

		// Assert
		ConfigPushResultV2 result = run.Result;
		Assert.Equal(ConfigPushOutcome.Applied, result.Outcome);
		Assert.True(result.CommitReconciled);
		Assert.True(result.Committed);
		Assert.True(result.ChangeApplied);
		Assert.Null(result.ErrorCode);
		Assert.Equal(1, result.VerifyAttempts);
		Assert.Equal(1, device.Calls("Send"));
		Assert.Equal(["Get", "Send", "Get", "Batch"], harness.Fleet.Operations("r1"));
		Assert.Equal([DeviceCommandIntent.ReadOnly], device.CommandIntents);
		Assert.NotEqual(result.BeforeSha256, result.AfterSha256);
		Assert.NotNull(result.AfterSha256);
		Assert.Equal(1, OrchestrationTestData.TimerCount(await harness.GetHistoryAsync(run.Instance)));
	}

	/// <summary>
	/// Verifies that a commit that completed and was followed by a failing step in the same call (the activity reports it as an unknown outcome
	/// whose reason says the commit completed) is reconciled by the read-back like any other unknown outcome: the change is found on the device,
	/// the push ends as applied, and the apply is neither retried nor rolled back, although the activity itself failed.
	/// </summary>
	[Fact]
	public async Task Push_CommitConfirmedButALaterStepFailed_EndsAppliedAfterTheReadBack()
	{
		// Arrange
		await using NetTillerOrchestrationHarness harness = await NetTillerOrchestrationHarness.StartAsync(cancellationToken: TestContext.Current.CancellationToken);
		FakeDevice device = Device(harness, "r1", FakePlatform.CiscoXr, "hostname r1");
		device.OnCommit = _ => FakeCommitResult.ConfirmedThenLaterStepFailed;

		// Act
		HarnessRun<ConfigPushResultV2> run = await PushAsync(harness, "r1", CommitChange());

		// Assert
		ConfigPushResultV2 result = run.Result;
		Assert.Equal(ConfigPushOutcome.Applied, result.Outcome);
		Assert.True(result.CommitReconciled);
		Assert.True(result.Committed);
		Assert.True(result.ChangeApplied);
		Assert.False(result.RollbackAttempted);
		Assert.Null(result.ErrorCode);
		Assert.Equal(1, device.Calls("Send"));
		Assert.Equal(["Get", "Send", "Get", "Batch"], harness.Fleet.Operations("r1"));
		Assert.Equal(["hostname r1", "ntp server 10.0.0.1"], device.Running);
		IEnumerable<HistoryEvent> history = await harness.GetHistoryAsync(run.Instance);
		TaskFailedEvent failed = Assert.Single(history.OfType<TaskFailedEvent>(), failure => failure.Reason!.Contains("[NT:CommitOutcomeUnknown]", StringComparison.Ordinal));
		Assert.Contains("The commit completed but a later step failed", failed.Reason, StringComparison.Ordinal);
	}

	/// <summary>
	/// Verifies that a commit that landed but was not confirmed continues to the save like any verified change.
	/// </summary>
	[Fact]
	public async Task Push_CommitUnknownButLandedOnVyOs_SavesAfterTheReadBack()
	{
		// Arrange
		await using NetTillerOrchestrationHarness harness = await NetTillerOrchestrationHarness.StartAsync(cancellationToken: TestContext.Current.CancellationToken);
		FakeDevice device = Device(harness, "r1", FakePlatform.VyOs, "hostname r1");
		device.OnCommit = _ => Landed(device);

		// Act
		HarnessRun<ConfigPushResultV2> run = await PushAsync(harness, "r1", CommitChange() with { SaveMode = ConfigPushSaveMode.Save });

		// Assert
		Assert.Equal(ConfigPushOutcome.Applied, run.Result.Outcome);
		Assert.True(run.Result.Saved);
		Assert.Equal(["Get", "Send", "Get", "Batch", "Save"], harness.Fleet.Operations("r1"));
		Assert.Equal(["hostname r1", "ntp server 10.0.0.1"], device.Startup);
	}

	/// <summary>
	/// Verifies that a commit that did not land is reported as not applied only when the read-back window ends with the configuration still equal to the one before the change, after several reads on durable timers, with no rollback, no retry of the apply, and no save.
	/// </summary>
	[Fact]
	public async Task Push_CommitUnknownAndNeverLanded_EndsNotAppliedWhenTheWindowEnds()
	{
		// Arrange
		await using NetTillerOrchestrationHarness harness = await NetTillerOrchestrationHarness.StartAsync(cancellationToken: TestContext.Current.CancellationToken);
		// A platform that can save: the push asks to save, and one that cannot is refused before the commit.
		FakeDevice device = Device(harness, "r1", FakePlatform.VyOs, "hostname r1");
		device.OnCommit = _ => FakeCommitResult.Unconfirmed;

		// A window of a second, so that a slow machine still gets to read the device more than once before the push decides.
		ConfigChangeV2 change = CommitChange() with { SaveMode = ConfigPushSaveMode.Save, CommitReconcileTimeout = TimeSpan.FromSeconds(1) };

		// Act
		HarnessRun<ConfigPushResultV2> run = await PushAsync(harness, "r1", change);

		// Assert
		ConfigPushResultV2 result = run.Result;
		Assert.Equal(ConfigPushOutcome.NotApplied, result.Outcome);
		Assert.Equal(DeviceErrorCodes.COMMIT_OUTCOME_UNKNOWN, result.ErrorCode);
		Assert.False(result.ChangeApplied);
		Assert.False(result.Committed);
		Assert.True(result.CommitReconciled);
		Assert.False(result.RollbackAttempted);
		Assert.False(result.Saved);
		Assert.Equal(1, device.Calls("Send"));
		Assert.Equal(0, device.Calls("Save"));
		Assert.Equal(0, device.Calls("Batch"));
		Assert.True(device.Calls("Get") >= 3, "The window must be read more than once before the push decides.");
		Assert.Equal(result.BeforeSha256, result.AfterSha256);
		Assert.Contains("not applied", result.Error, StringComparison.Ordinal);
		Assert.True(OrchestrationTestData.TimerCount(await harness.GetHistoryAsync(run.Instance)) >= 2);
		Assert.Equal(["hostname r1"], device.Running);
	}

	/// <summary>
	/// Verifies that a commit that is still running when the device stops answering is not mistaken for one that did not happen: the first reads see the old configuration, a later read sees the change, and the push ends as applied.
	/// </summary>
	[Fact]
	public async Task Push_CommitUnknownThatLandsLate_EndsAppliedInsteadOfNotApplied()
	{
		// Arrange
		await using NetTillerOrchestrationHarness harness = await NetTillerOrchestrationHarness.StartAsync(cancellationToken: TestContext.Current.CancellationToken);
		FakeDevice device = Device(harness, "r1", FakePlatform.Junos, "hostname r1");
		device.OnCommit = _ =>
		{
			device.CommitCandidateAfterReads(2);
			return FakeCommitResult.Unconfirmed;
		};
		ConfigChangeV2 change = CommitChange() with { CommitReconcileTimeout = TimeSpan.FromSeconds(10) };

		// Act
		HarnessRun<ConfigPushResultV2> run = await PushAsync(harness, "r1", change);

		// Assert
		Assert.Equal(ConfigPushOutcome.Applied, run.Result.Outcome);
		Assert.True(run.Result.CommitReconciled);
		Assert.Equal(4, device.Calls("Get"));
		Assert.Equal(1, device.Calls("Send"));
	}

	/// <summary>
	/// Verifies that a configuration that changed for another reason, without the verification passing, is not guessed at: the push ends as unknown for an operator, and nothing is rolled back or sent again.
	/// </summary>
	[Fact]
	public async Task Push_CommitUnknownAndAnotherChangeLanded_EndsUnknownWithoutRollback()
	{
		// Arrange
		await using NetTillerOrchestrationHarness harness = await NetTillerOrchestrationHarness.StartAsync(cancellationToken: TestContext.Current.CancellationToken);
		FakeDevice device = Device(harness, "r1", FakePlatform.CiscoXr, "hostname r1");
		device.OnCommit = _ =>
		{
			device.Running.Add("hostname changed-elsewhere");
			return FakeCommitResult.Unconfirmed;
		};

		// Act
		HarnessRun<ConfigPushResultV2> run = await PushAsync(harness, "r1", CommitChange() with { CommitReconcileTimeout = TimeSpan.FromSeconds(1) });

		// Assert
		ConfigPushResultV2 result = run.Result;
		Assert.Equal(ConfigPushOutcome.Unknown, result.Outcome);
		Assert.Equal(DeviceErrorCodes.COMMIT_OUTCOME_UNKNOWN, result.ErrorCode);
		Assert.False(result.ChangeApplied);
		Assert.False(result.Committed);
		Assert.False(result.RollbackAttempted);
		Assert.Equal(1, device.Calls("Send"));
		Assert.Equal(0, device.Calls("Save"));
		Assert.True(result.VerifyAttempts >= 2);
		Assert.Contains("Review the device", result.Error, StringComparison.Ordinal);
		Assert.Equal(["hostname r1", "hostname changed-elsewhere"], device.Running);
	}

	/// <summary>
	/// Verifies that a device that cannot be read during the window leaves the outcome unknown, after the reads were retried, instead of guessing.
	/// </summary>
	[Fact]
	public async Task Push_CommitUnknownAndTheReadBackFails_EndsUnknown()
	{
		// Arrange
		await using NetTillerOrchestrationHarness harness = await NetTillerOrchestrationHarness.StartAsync(cancellationToken: TestContext.Current.CancellationToken);
		FakeDevice device = Device(harness, "r1", FakePlatform.CiscoXr, "hostname r1");
		device.OnCommit = _ => FakeCommitResult.Unconfirmed;
		device.OnGetConfig = (index, _) => index == 0 ? "hostname r1" : throw NetTillerFailure.Create(DeviceErrorCodes.CONNECT_FAILED, "The connection failed.");

		// Act
		HarnessRun<ConfigPushResultV2> run = await PushAsync(harness, "r1", CommitChange());

		// Assert
		Assert.Equal(ConfigPushOutcome.Unknown, run.Result.Outcome);
		Assert.Equal(DeviceErrorCodes.COMMIT_OUTCOME_UNKNOWN, run.Result.ErrorCode);
		Assert.Null(run.Result.AfterSha256);
		Assert.Equal(1, device.Calls("Send"));
		Assert.Equal(0, device.Calls("Batch"));
	}

	/// <summary>
	/// Verifies that without a backup hash and without a verification there is nothing to read back: the push ends as unknown at once, with the device contacted only for the apply.
	/// </summary>
	[Fact]
	public async Task Push_CommitUnknownWithoutBackupAndVerify_EndsUnknownWithoutReading()
	{
		// Arrange
		await using NetTillerOrchestrationHarness harness = await NetTillerOrchestrationHarness.StartAsync(cancellationToken: TestContext.Current.CancellationToken);
		FakeDevice device = Device(harness, "r1", FakePlatform.CiscoXr, "hostname r1");
		device.OnCommit = _ => Landed(device);
		ConfigChangeV2 change = new(["ntp server 10.0.0.1"])
		{
			CommitAfter = true,
			SaveMode = ConfigPushSaveMode.None,
			BackupBeforeChange = false,
			CaptureAfterChange = false,
			RollbackCommands = ["no ntp server 10.0.0.1"],
		};

		// Act
		HarnessRun<ConfigPushResultV2> run = await PushAsync(harness, "r1", change);

		// Assert
		Assert.Equal(ConfigPushOutcome.Unknown, run.Result.Outcome);
		Assert.Equal(DeviceErrorCodes.COMMIT_OUTCOME_UNKNOWN, run.Result.ErrorCode);
		Assert.False(run.Result.RollbackAttempted);
		Assert.Equal(["Send"], harness.Fleet.Operations("r1"));
	}

	/// <summary>
	/// Verifies that without a backup hash a passing verification is the only evidence, and it decides: applied when it passes, and unknown (never not applied) when it does not.
	/// </summary>
	/// <param name="landed">Whether the commit landed on the device.</param>
	/// <param name="expected">The expected outcome.</param>
	[Theory]
	[InlineData(true, ConfigPushOutcome.Applied)]
	[InlineData(false, ConfigPushOutcome.Unknown)]
	public async Task Push_CommitUnknownWithoutBackup_IsDecidedByTheVerification(bool landed, ConfigPushOutcome expected)
	{
		// Arrange
		await using NetTillerOrchestrationHarness harness = await NetTillerOrchestrationHarness.StartAsync(cancellationToken: TestContext.Current.CancellationToken);
		FakeDevice device = Device(harness, "r1", FakePlatform.CiscoXr, "hostname r1");
		device.OnCommit = _ => landed ? Landed(device) : FakeCommitResult.Unconfirmed;
		ConfigChangeV2 change = CommitChange() with { BackupBeforeChange = false, CaptureAfterChange = false };

		// Act
		HarnessRun<ConfigPushResultV2> run = await PushAsync(harness, "r1", change);

		// Assert
		Assert.Equal(expected, run.Result.Outcome);
		Assert.Equal(0, device.Calls("Get"));
		Assert.Equal(1, device.Calls("Send"));
		Assert.Null(run.Result.BeforeSha256);
	}

	/// <summary>
	/// Verifies that without a verification a changed configuration cannot be proven to be the change (unknown at once), while an unchanged one is still proven not to be applied when the window ends.
	/// </summary>
	/// <param name="landed">Whether the commit landed on the device.</param>
	/// <param name="expected">The expected outcome.</param>
	[Theory]
	[InlineData(true, ConfigPushOutcome.Unknown)]
	[InlineData(false, ConfigPushOutcome.NotApplied)]
	public async Task Push_CommitUnknownWithoutVerify_IsDecidedByTheBackupHash(bool landed, ConfigPushOutcome expected)
	{
		// Arrange
		await using NetTillerOrchestrationHarness harness = await NetTillerOrchestrationHarness.StartAsync(cancellationToken: TestContext.Current.CancellationToken);
		FakeDevice device = Device(harness, "r1", FakePlatform.CiscoXr, "hostname r1");
		device.OnCommit = _ => landed ? Landed(device) : FakeCommitResult.Unconfirmed;
		ConfigChangeV2 change = CommitChange() with { Verify = null, CommitReconcileTimeout = TimeSpan.FromMilliseconds(200) };

		// Act
		HarnessRun<ConfigPushResultV2> run = await PushAsync(harness, "r1", change);

		// Assert
		Assert.Equal(expected, run.Result.Outcome);
		Assert.Equal(DeviceErrorCodes.COMMIT_OUTCOME_UNKNOWN, run.Result.ErrorCode);
		Assert.Equal(1, device.Calls("Send"));
		Assert.Equal(0, device.Calls("Batch"));
	}

	/// <summary>
	/// Verifies that an unchanged configuration outweighs a verification that passes: a verification that the old configuration also satisfies cannot tell the two states apart, so the push is not applied.
	/// </summary>
	[Fact]
	public async Task Push_CommitUnknownAndTheVerificationAlsoPassesBeforeTheChange_EndsNotApplied()
	{
		// Arrange
		await using NetTillerOrchestrationHarness harness = await NetTillerOrchestrationHarness.StartAsync(cancellationToken: TestContext.Current.CancellationToken);
		FakeDevice device = Device(harness, "r1", FakePlatform.CiscoXr, "hostname r1");
		device.OnCommit = _ => FakeCommitResult.Unconfirmed;
		device.OnCommand = (_, _) => "ntp server 10.0.0.1";

		// Act
		HarnessRun<ConfigPushResultV2> run = await PushAsync(harness, "r1", CommitChange());

		// Assert
		Assert.Equal(ConfigPushOutcome.NotApplied, run.Result.Outcome);
		Assert.Equal(0, device.Calls("Batch"));
	}

	#endregion

	#region Commit whose outcome is unknown: rolling back

	/// <summary>
	/// Verifies that a rollback commit that landed but was not confirmed is found by the read-back (the configuration equals the one before the change again) and the push ends as rolled back with the reason of the verification failure.
	/// </summary>
	[Fact]
	public async Task Push_RollbackCommitUnknownButLanded_EndsRolledBack()
	{
		// Arrange
		await using NetTillerOrchestrationHarness harness = await NetTillerOrchestrationHarness.StartAsync(cancellationToken: TestContext.Current.CancellationToken);
		FakeDevice device = Device(harness, "r1", FakePlatform.CiscoXr, "hostname r1");
		device.OnCommand = (_, _) => "not converged";
		device.OnCommit = index => index == 0 ? FakeCommitResult.Confirmed : Landed(device);

		// Act
		HarnessRun<ConfigPushResultV2> run = await PushAsync(harness, "r1", NeverConvergingVerify(CommitChange()));

		// Assert
		ConfigPushResultV2 result = run.Result;
		Assert.Equal(ConfigPushOutcome.RolledBack, result.Outcome);
		Assert.Equal(DeviceErrorCodes.VERIFY_FAILED, result.ErrorCode);
		Assert.True(result.CommitReconciled);
		Assert.True(result.RollbackAttempted);
		Assert.False(result.ChangeApplied);
		Assert.Equal(2, device.Calls("Send"));
		Assert.Equal(["hostname r1"], device.Running);
		Assert.Equal(result.BeforeSha256, result.AfterSha256);
		Assert.Contains("Verification did not pass", result.Error, StringComparison.Ordinal);
	}

	/// <summary>
	/// Verifies that a rollback commit that did not land leaves the push unknown (the change may still be in effect), with no second rollback attempt.
	/// </summary>
	[Fact]
	public async Task Push_RollbackCommitUnknownAndNotLanded_EndsUnknown()
	{
		// Arrange
		await using NetTillerOrchestrationHarness harness = await NetTillerOrchestrationHarness.StartAsync(cancellationToken: TestContext.Current.CancellationToken);
		FakeDevice device = Device(harness, "r1", FakePlatform.CiscoXr, "hostname r1");
		device.OnCommand = (_, _) => "not converged";
		device.OnCommit = index => index == 0 ? FakeCommitResult.Confirmed : FakeCommitResult.Unconfirmed;

		// Act
		HarnessRun<ConfigPushResultV2> run = await PushAsync(harness, "r1", NeverConvergingVerify(CommitChange()));

		// Assert
		ConfigPushResultV2 result = run.Result;
		Assert.Equal(ConfigPushOutcome.Unknown, result.Outcome);
		Assert.Equal(DeviceErrorCodes.COMMIT_OUTCOME_UNKNOWN, result.ErrorCode);
		Assert.True(result.RollbackAttempted);
		Assert.False(result.ChangeApplied);
		Assert.True(result.Committed);
		Assert.Equal(2, device.Calls("Send"));
		Assert.Equal(["hostname r1", "ntp server 10.0.0.1"], device.Running);
	}

	#endregion

	#region Fleet

	/// <summary>
	/// Verifies a fleet that mixes platforms with SaveIfSupported: every device ends as applied, and the save is kept only on the platform that has a save command.
	/// </summary>
	[Fact]
	public async Task FleetPush_MixedPlatforms_AppliesEverywhereAndSavesOnlyWhereSupported()
	{
		// Arrange
		await using NetTillerOrchestrationHarness harness = await NetTillerOrchestrationHarness.StartAsync(cancellationToken: TestContext.Current.CancellationToken);
		FakeDevice xr = Device(harness, "r1", FakePlatform.CiscoXr);
		FakeDevice vyos = Device(harness, "r2", FakePlatform.VyOs);
		FakeDevice junos = Device(harness, "r3", FakePlatform.Junos);
		ConfigChangeV2 change = CommitChange() with { SaveMode = ConfigPushSaveMode.SaveIfSupported };
		FleetPushInputV2 input = new(OrchestrationTestData.Targets(3), change) { CanaryCount = 1, WaveSize = 2, PauseBetweenWaves = TimeSpan.Zero, Retry = OrchestrationTestData.FastRetry };

		// Act
		HarnessRun<FleetPushResultV2> run = await harness.RunAsync<FleetPushResultV2>(ORCH_FLEET_PUSH_NAME, ORCH_FLEET_PUSH_VERSION, input, TestContext.Current.CancellationToken);

		// Assert
		FleetSummaryV2 summary = run.Result.Summary;
		Assert.False(run.Result.CanaryHalted);
		Assert.Equal(3, summary.Succeeded);
		Assert.All(summary.Devices, static entry => Assert.Equal("Applied", entry.Outcome));
		Assert.Equal(["ntp server 10.0.0.1"], vyos.Startup);
		Assert.Empty(xr.Startup);
		Assert.Empty(junos.Startup);
		Assert.All((FakeDevice[])[xr, vyos, junos], static device => Assert.Contains("ntp server 10.0.0.1", device.Running));
	}

	/// <summary>
	/// Verifies that a canary whose commit is unknown halts the rollout before any other device is touched, whether the read-back could not tell (unknown) or proved the change absent (not applied).
	/// </summary>
	/// <param name="withBackup">Whether the change takes a backup, which lets the read-back prove that it is not applied.</param>
	/// <param name="expectedOutcome">The canary's expected outcome.</param>
	[Theory]
	[InlineData(false, "Unknown")]
	[InlineData(true, "NotApplied")]
	public async Task FleetPush_CanaryCommitUnknown_HaltsTheRollout(bool withBackup, string expectedOutcome)
	{
		// Arrange
		await using NetTillerOrchestrationHarness harness = await NetTillerOrchestrationHarness.StartAsync(cancellationToken: TestContext.Current.CancellationToken);
		FakeDevice canary = Device(harness, "r1", FakePlatform.CiscoXr);
		canary.OnCommit = _ => FakeCommitResult.Unconfirmed;
		ConfigChangeV2 change = CommitChange() with { Verify = null, BackupBeforeChange = withBackup, CaptureAfterChange = false, CommitReconcileTimeout = TimeSpan.FromMilliseconds(100) };
		FleetPushInputV2 input = new(OrchestrationTestData.Targets(4), change) { CanaryCount = 1, WaveSize = 3, PauseBetweenWaves = TimeSpan.FromMilliseconds(50), Retry = OrchestrationTestData.FastRetry };

		// Act
		HarnessRun<FleetPushResultV2> run = await harness.RunAsync<FleetPushResultV2>(ORCH_FLEET_PUSH_NAME, ORCH_FLEET_PUSH_VERSION, input, TestContext.Current.CancellationToken);

		// Assert
		FleetSummaryV2 summary = run.Result.Summary;
		Assert.True(run.Result.CanaryHalted);
		Assert.True(summary.Aborted);
		Assert.Contains("Canary device 'r1' failed with CommitOutcomeUnknown", summary.AbortReason, StringComparison.Ordinal);
		FleetDeviceEntryV2 entry = Assert.Single(summary.Devices);
		Assert.Equal(expectedOutcome, entry.Outcome);
		Assert.True(entry.Failed);
		Assert.Equal(DeviceErrorCodes.COMMIT_OUTCOME_UNKNOWN, entry.ErrorCode);
		Assert.Equal(3, summary.NotAttempted);
		Assert.DoesNotContain(harness.Fleet.Log, static call => call.Host != "r1");
	}

	/// <summary>
	/// Verifies that an unknown outcome counts against the failure budget of the regular waves: with no failures allowed, the rollout stops after the wave that contained it.
	/// </summary>
	[Fact]
	public async Task FleetPush_UnknownOutcomeInAWave_CountsAgainstTheBudget()
	{
		// Arrange
		await using NetTillerOrchestrationHarness harness = await NetTillerOrchestrationHarness.StartAsync(cancellationToken: TestContext.Current.CancellationToken);
		foreach (string name in (string[])["r1", "r2", "r3", "r4"])
		{
			_ = Device(harness, name, FakePlatform.CiscoXr);
		}

		FakeDevice unlucky = harness.Fleet.Device("r2");
		unlucky.OnCommit = _ => FakeCommitResult.Unconfirmed;
		ConfigChangeV2 change = CommitChange() with { Verify = null, BackupBeforeChange = false, CaptureAfterChange = false };
		FleetPushInputV2 input = new(OrchestrationTestData.Targets(4), change) { CanaryCount = 0, WaveSize = 2, PauseBetweenWaves = TimeSpan.Zero, MaxFailurePercent = 0, Retry = OrchestrationTestData.FastRetry };

		// Act
		HarnessRun<FleetPushResultV2> run = await harness.RunAsync<FleetPushResultV2>(ORCH_FLEET_PUSH_NAME, ORCH_FLEET_PUSH_VERSION, input, TestContext.Current.CancellationToken);

		// Assert
		FleetSummaryV2 summary = run.Result.Summary;
		Assert.False(run.Result.CanaryHalted);
		Assert.True(summary.Aborted);
		Assert.Equal(1, summary.Failed);
		Assert.Equal(1, summary.Succeeded);
		Assert.Equal(2, summary.NotAttempted);
		Assert.Equal("Unknown", summary.Devices.Single(static entry => entry.Name == "r2").Outcome);
		Assert.Equal("Applied", summary.Devices.Single(static entry => entry.Name == "r1").Outcome);
		Assert.Contains("1 of 4", summary.AbortReason, StringComparison.Ordinal);
		Assert.DoesNotContain(harness.Fleet.Log, static call => call.Host is "r3" or "r4");
	}

	#endregion
}
