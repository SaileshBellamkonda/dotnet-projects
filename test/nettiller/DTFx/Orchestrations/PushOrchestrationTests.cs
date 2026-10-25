// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using DurableTask.Core.History;

using GoldBull.NetTiller.DTFx.Harness;

using static GoldBull.NetTiller.DTFx.NetTillerDTFxConstants;

namespace GoldBull.NetTiller.DTFx.Orchestrations;

/// <summary>
/// Runs the safe configuration push (guard, backup, apply, verify, rollback, save) for one device and the rolling fleet
/// push (canary, waves, pauses, failure budget) on the real in-process engine against fake, stateful devices. Every
/// run's history is also replayed offline by the harness.
/// </summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class PushOrchestrationTests
{
	private static readonly string[] _failingDevices = ["r3", "r4", "r5"];
	private static readonly string[] _wave1 = ["r2", "r3", "r4"];
	private static readonly string[] _wave2 = ["r5", "r6", "r7"];
	private static readonly DeviceConfigGuardV2 _ntpGuard = new("show running-config", SkipIfMatches: "ntp server 10\\.0\\.0\\.1");

	private static ConfigPushInputV2 PushOf(string device, ConfigChangeV2 change) => new(OrchestrationTestData.Target(device), change) { Retry = OrchestrationTestData.FastRetry };

	private static Task<HarnessRun<ConfigPushResultV2>> PushAsync(NetTillerOrchestrationHarness harness, ConfigPushInputV2 input)
		=> harness.RunAsync<ConfigPushResultV2>(ORCH_CONFIG_PUSH_NAME, ORCH_CONFIG_PUSH_VERSION, input, TestContext.Current.CancellationToken);

	private static FleetDeviceEntryV2 Entry(FleetSummaryV2 summary, string name) => summary.Devices.Single(entry => entry.Name == name);

	#region ConfigPushOrchestration

	/// <summary>
	/// Verifies the happy path: guard, backup, apply, verify, save, and an after-hash, in that order, with the change saved.
	/// </summary>
	[Fact]
	public async Task Push_HappyPath_AppliesVerifiesAndSaves()
	{
		// Arrange
		await using NetTillerOrchestrationHarness harness = await NetTillerOrchestrationHarness.StartAsync(cancellationToken: TestContext.Current.CancellationToken);
		FakeDevice device = harness.Fleet.Device("r1");
		device.Running.Add("hostname r1");
		device.Startup.Add("hostname r1");
		ConfigChangeV2 change = OrchestrationTestData.NtpChange with { Guard = _ntpGuard };

		// Act
		HarnessRun<ConfigPushResultV2> run = await PushAsync(harness, PushOf("r1", change));

		// Assert
		ConfigPushResultV2 result = run.Result;
		Assert.Equal(ConfigPushOutcome.Applied, result.Outcome);
		Assert.Null(result.ErrorCode);
		Assert.True(result.ChangeApplied);
		Assert.True(result.Saved);
		Assert.False(result.RollbackAttempted);
		Assert.Equal(1, result.VerifyAttempts);
		Assert.NotNull(result.BeforeSha256);
		Assert.NotNull(result.AfterSha256);
		Assert.NotEqual(result.BeforeSha256, result.AfterSha256);
		Assert.Equal(["Command", "Get", "Send", "Batch", "Save", "Get"], harness.Fleet.Operations("r1"));
		Assert.Equal(["hostname r1", "ntp server 10.0.0.1"], device.Startup);
	}

	/// <summary>
	/// Verifies that a guard whose skip pattern matches ends the push as already applied, having only read the device.
	/// </summary>
	[Fact]
	public async Task Push_GuardSkipMatches_ReturnsAlreadyAppliedWithoutChanging()
	{
		// Arrange
		await using NetTillerOrchestrationHarness harness = await NetTillerOrchestrationHarness.StartAsync(cancellationToken: TestContext.Current.CancellationToken);
		harness.Fleet.Device("r1").Running.Add("ntp server 10.0.0.1");
		ConfigChangeV2 change = OrchestrationTestData.NtpChange with { Guard = _ntpGuard };

		// Act
		HarnessRun<ConfigPushResultV2> run = await PushAsync(harness, PushOf("r1", change));

		// Assert
		Assert.Equal(ConfigPushOutcome.AlreadyApplied, run.Result.Outcome);
		Assert.False(run.Result.ChangeApplied);
		Assert.Null(run.Result.BeforeSha256);
		Assert.Equal(["Command"], harness.Fleet.Operations("r1"));
	}

	/// <summary>
	/// Verifies that an unmet guard precondition fails the push with VerifyFailed before the device is changed.
	/// </summary>
	[Fact]
	public async Task Push_GuardRequirementNotMet_FailsWithoutChanging()
	{
		// Arrange
		await using NetTillerOrchestrationHarness harness = await NetTillerOrchestrationHarness.StartAsync(cancellationToken: TestContext.Current.CancellationToken);
		harness.Fleet.Device("r1").Running.Add("hostname r1");
		ConfigChangeV2 change = OrchestrationTestData.NtpChange with { Guard = new DeviceConfigGuardV2("show running-config", RequireMatches: "hostname r9") };

		// Act
		HarnessRun<ConfigPushResultV2> run = await PushAsync(harness, PushOf("r1", change));

		// Assert
		Assert.Equal(ConfigPushOutcome.Failed, run.Result.Outcome);
		Assert.Equal(DeviceErrorCodes.VERIFY_FAILED, run.Result.ErrorCode);
		Assert.False(run.Result.RollbackAttempted);
		Assert.Equal(["Command"], harness.Fleet.Operations("r1"));
	}

	/// <summary>
	/// Verifies that a rejected line that the applying session already rolled back ends as rolled back, with no second apply and no save.
	/// </summary>
	[Fact]
	public async Task Push_LineRejectedAndRolledBackInSession_ReturnsRolledBack()
	{
		// Arrange
		await using NetTillerOrchestrationHarness harness = await NetTillerOrchestrationHarness.StartAsync(cancellationToken: TestContext.Current.CancellationToken);
		harness.Fleet.Device("r1").Running.Add("hostname r1");
		ConfigChangeV2 change = OrchestrationTestData.NtpChange with { Commands = ["ntp server 10.0.0.1", FakeDevice.REJECT_MARKER + " bad line"] };

		// Act
		HarnessRun<ConfigPushResultV2> run = await PushAsync(harness, PushOf("r1", change));

		// Assert
		Assert.Equal(ConfigPushOutcome.RolledBack, run.Result.Outcome);
		Assert.Equal(DeviceErrorCodes.CONFIG_REJECTED, run.Result.ErrorCode);
		Assert.True(run.Result.RollbackAttempted);
		Assert.False(run.Result.ChangeApplied);
		Assert.Equal(["Get", "Send", "Get"], harness.Fleet.Operations("r1"));
	}

	/// <summary>
	/// Verifies how the push reads what the worker reports after a rejected line with several lines written and no rollback in the session: a worker that reports that the
	/// device holds none of the earlier lines (a discarded candidate, a FortiOS block that was aborted) ends the push as failed WITHOUT the partial flag, one that reports a
	/// positive count is partial, and one that does not report it (an older worker) is read by the line count, as it always was.
	/// </summary>
	/// <param name="retained">The retained line count the worker reports, or <see langword="null"/> when it does not.</param>
	/// <param name="expectedPartiallyApplied">Whether the result flags a partial change.</param>
	[Theory]
	[InlineData(0, false)]
	[InlineData(2, true)]
	[InlineData(null, true)]
	public async Task Push_RejectedLineAfterEarlierLines_ReadsTheRetainedLineCountWhenTheWorkerReportsIt(int? retained, bool expectedPartiallyApplied)
	{
		// Arrange
		await using NetTillerOrchestrationHarness harness = await NetTillerOrchestrationHarness.StartAsync(cancellationToken: TestContext.Current.CancellationToken);
		harness.Fleet.Device("r1").OnSendConfig = (_, _) => new DeviceConfigResultV2(Applied: false, ErrorDetected: true, ErrorLine: "bad") { LinesSent = 3, RetainedLineCount = retained };
		ConfigChangeV2 change = new(["a", "b", "c"]) { SaveMode = ConfigPushSaveMode.None };

		// Act
		HarnessRun<ConfigPushResultV2> run = await PushAsync(harness, PushOf("r1", change));

		// Assert
		Assert.Equal(ConfigPushOutcome.Failed, run.Result.Outcome);
		Assert.Equal(DeviceErrorCodes.CONFIG_REJECTED, run.Result.ErrorCode);
		Assert.Equal(expectedPartiallyApplied, run.Result.PartiallyApplied);
		Assert.False(run.Result.ChangeApplied);
		Assert.False(run.Result.RollbackAttempted);
	}

	/// <summary>
	/// Verifies that a rejected line with no rollback commands ends as failed with ConfigRejected.
	/// </summary>
	[Fact]
	public async Task Push_LineRejectedWithoutRollbackCommands_Fails()
	{
		// Arrange
		await using NetTillerOrchestrationHarness harness = await NetTillerOrchestrationHarness.StartAsync(cancellationToken: TestContext.Current.CancellationToken);
		ConfigChangeV2 change = new([FakeDevice.REJECT_MARKER + " bad line"]) { SaveMode = ConfigPushSaveMode.None };

		// Act
		HarnessRun<ConfigPushResultV2> run = await PushAsync(harness, PushOf("r1", change));

		// Assert
		Assert.Equal(ConfigPushOutcome.Failed, run.Result.Outcome);
		Assert.Equal(DeviceErrorCodes.CONFIG_REJECTED, run.Result.ErrorCode);
		Assert.False(run.Result.RollbackAttempted);
		Assert.Equal(1, harness.Fleet.Device("r1").Calls("Send"));
		Assert.Equal(0, harness.Fleet.Device("r1").Calls("Save"));
	}

	/// <summary>
	/// Verifies that <see cref="ConfigChangeV2.NoDefaultErrorPattern"/> reaches the apply request's <see cref="DeviceConfigRequestV2.Options"/>
	/// as <see cref="DeviceConfigOptions.NoDefaultErrorPattern"/>, and that the default (<see langword="false"/>) leaves it unset.
	/// </summary>
	/// <param name="noDefaultErrorPattern">The change's <see cref="ConfigChangeV2.NoDefaultErrorPattern"/>.</param>
	[Theory]
	[InlineData(false)]
	[InlineData(true)]
	public async Task Push_NoDefaultErrorPattern_ReachesTheApplyRequestsOptions(bool noDefaultErrorPattern)
	{
		// Arrange
		await using NetTillerOrchestrationHarness harness = await NetTillerOrchestrationHarness.StartAsync(cancellationToken: TestContext.Current.CancellationToken);
		FakeDevice device = harness.Fleet.Device("r1");
		ConfigChangeV2 change = OrchestrationTestData.NtpChange with { NoDefaultErrorPattern = noDefaultErrorPattern };

		// Act
		await PushAsync(harness, PushOf("r1", change));

		// Assert
		DeviceConfigRequestV2 apply = Assert.Single(device.ConfigRequests);
		Assert.Equal(noDefaultErrorPattern, apply.Options.HasFlag(DeviceConfigOptions.NoDefaultErrorPattern));
	}

	/// <summary>
	/// Verifies that <see cref="ConfigChangeV2.NoDefaultErrorPattern"/> reaches the in-session rollback request's
	/// <see cref="DeviceConfigRequestV2.Options"/> too, not only the apply request's.
	/// </summary>
	[Fact]
	public async Task Push_NoDefaultErrorPatternTrue_ReachesTheRollbackRequestsOptionsToo()
	{
		// Arrange: the device never reports convergence, and a zero verification timeout allows only one attempt, so verify fails at once and
		// triggers the in-session rollback (NtpChange carries RollbackCommands) - the same shape as Push_VerifyFailsWithoutRollbackCommands_FailsAndKeepsTheChange.
		await using NetTillerOrchestrationHarness harness = await NetTillerOrchestrationHarness.StartAsync(cancellationToken: TestContext.Current.CancellationToken);
		FakeDevice device = harness.Fleet.Device("r1");
		device.OnCommand = (_, _) => "not converged";
		ConfigChangeV2 change = OrchestrationTestData.NtpChange with { NoDefaultErrorPattern = true, Verify = OrchestrationTestData.NtpVerify with { Timeout = TimeSpan.Zero } };

		// Act
		HarnessRun<ConfigPushResultV2> run = await PushAsync(harness, PushOf("r1", change));

		// Assert
		Assert.Equal(ConfigPushOutcome.RolledBack, run.Result.Outcome);
		Assert.Equal(2, device.ConfigRequests.Count);
		Assert.All(device.ConfigRequests, static request => Assert.True(request.Options.HasFlag(DeviceConfigOptions.NoDefaultErrorPattern)));
	}

	/// <summary>
	/// Verifies that a verification that passes only after some re-checks does not roll the change back: it waits on durable timers and then saves.
	/// </summary>
	[Fact]
	public async Task Push_VerifyConvergesAfterRetries_AppliesAndSaves()
	{
		// Arrange
		await using NetTillerOrchestrationHarness harness = await NetTillerOrchestrationHarness.StartAsync(cancellationToken: TestContext.Current.CancellationToken);
		FakeDevice device = harness.Fleet.Device("r1");
		device.OnCommand = (index, _) => index >= 2 ? "ntp server 10.0.0.1" : "not converged yet";

		// Act
		HarnessRun<ConfigPushResultV2> run = await PushAsync(harness, PushOf("r1", OrchestrationTestData.NtpChange));

		// Assert
		Assert.Equal(ConfigPushOutcome.Applied, run.Result.Outcome);
		Assert.Equal(3, run.Result.VerifyAttempts);
		Assert.Equal(3, device.Calls("Batch"));
		Assert.Equal(1, device.Calls("Save"));
		Assert.Equal(2, OrchestrationTestData.TimerCount(await harness.GetHistoryAsync(run.Instance)));
	}

	/// <summary>
	/// Verifies that a verification that never passes is repeated until its timeout and then rolled back in a new session, without saving.
	/// </summary>
	[Fact]
	public async Task Push_VerifyNeverConverges_RollsBackWithoutSaving()
	{
		// Arrange
		await using NetTillerOrchestrationHarness harness = await NetTillerOrchestrationHarness.StartAsync(cancellationToken: TestContext.Current.CancellationToken);
		FakeDevice device = harness.Fleet.Device("r1");
		device.Running.Add("hostname r1");
		device.OnCommand = (_, _) => "not converged";
		ConfigChangeV2 change = OrchestrationTestData.NtpChange with { Verify = OrchestrationTestData.NtpVerify with { Timeout = TimeSpan.FromMilliseconds(300) } };

		// Act
		HarnessRun<ConfigPushResultV2> run = await PushAsync(harness, PushOf("r1", change));

		// Assert
		ConfigPushResultV2 result = run.Result;
		Assert.Equal(ConfigPushOutcome.RolledBack, result.Outcome);
		Assert.Equal(DeviceErrorCodes.VERIFY_FAILED, result.ErrorCode);
		Assert.True(result.RollbackAttempted);
		Assert.False(result.ChangeApplied);
		Assert.False(result.Saved);
		Assert.True(result.VerifyAttempts >= 2);
		Assert.Equal(2, device.Calls("Send"));
		Assert.Equal(0, device.Calls("Save"));
		Assert.Equal(["hostname r1"], device.Running);
		Assert.Equal(result.BeforeSha256, result.AfterSha256);
	}

	/// <summary>
	/// Verifies that an unverified change with no rollback commands ends as failed, leaving the change applied and unsaved.
	/// </summary>
	[Fact]
	public async Task Push_VerifyFailsWithoutRollbackCommands_FailsAndKeepsTheChange()
	{
		// Arrange
		await using NetTillerOrchestrationHarness harness = await NetTillerOrchestrationHarness.StartAsync(cancellationToken: TestContext.Current.CancellationToken);
		FakeDevice device = harness.Fleet.Device("r1");
		device.OnCommand = (_, _) => "not converged";
		ConfigChangeV2 change = OrchestrationTestData.NtpChange with { RollbackCommands = null, Verify = OrchestrationTestData.NtpVerify with { Timeout = TimeSpan.Zero } };

		// Act
		HarnessRun<ConfigPushResultV2> run = await PushAsync(harness, PushOf("r1", change));

		// Assert
		Assert.Equal(ConfigPushOutcome.Failed, run.Result.Outcome);
		Assert.Equal(DeviceErrorCodes.VERIFY_FAILED, run.Result.ErrorCode);
		Assert.True(run.Result.ChangeApplied);
		Assert.False(run.Result.RollbackAttempted);
		Assert.Equal(1, run.Result.VerifyAttempts);
		Assert.Equal(1, device.Calls("Send"));
		Assert.Equal(0, device.Calls("Save"));
	}

	/// <summary>
	/// Verifies that a verification command the device rejects (a non-retriable code) stops the re-checking at once and rolls back.
	/// </summary>
	[Fact]
	public async Task Push_VerifyCommandRejected_StopsCheckingAndRollsBack()
	{
		// Arrange
		await using NetTillerOrchestrationHarness harness = await NetTillerOrchestrationHarness.StartAsync(cancellationToken: TestContext.Current.CancellationToken);
		FakeDevice device = harness.Fleet.Device("r1");
		device.CommandError = static command => command == "show running-config" ? DeviceErrorCodes.COMMAND_REJECTED : null;

		// Act
		HarnessRun<ConfigPushResultV2> run = await PushAsync(harness, PushOf("r1", OrchestrationTestData.NtpChange));

		// Assert
		Assert.Equal(ConfigPushOutcome.RolledBack, run.Result.Outcome);
		Assert.Equal(DeviceErrorCodes.COMMAND_REJECTED, run.Result.ErrorCode);
		Assert.Equal(1, run.Result.VerifyAttempts);
		Assert.Equal(0, OrchestrationTestData.TimerCount(await harness.GetHistoryAsync(run.Instance)));
	}

	/// <summary>
	/// Verifies that a backup that cannot be read stops the push before the device is changed.
	/// </summary>
	[Fact]
	public async Task Push_BackupFails_DoesNotApply()
	{
		// Arrange
		await using NetTillerOrchestrationHarness harness = await NetTillerOrchestrationHarness.StartAsync(cancellationToken: TestContext.Current.CancellationToken);
		harness.Fleet.Device("r1").OnGetConfig = (_, _) => throw NetTillerFailure.Create(DeviceErrorCodes.AUTH_FAILED, "Authentication was rejected.");

		// Act
		HarnessRun<ConfigPushResultV2> run = await PushAsync(harness, PushOf("r1", OrchestrationTestData.NtpChange));

		// Assert
		Assert.Equal(ConfigPushOutcome.Failed, run.Result.Outcome);
		Assert.Equal(DeviceErrorCodes.AUTH_FAILED, run.Result.ErrorCode);
		Assert.False(run.Result.ChangeApplied);
		Assert.Equal(["Get"], harness.Fleet.Operations("r1"));
	}

	/// <summary>
	/// Verifies that the read-only backup is retried after a transient failure, and that the change is then applied exactly once.
	/// </summary>
	[Fact]
	public async Task Push_TransientBackupFailure_IsRetriedAndApplyRunsOnce()
	{
		// Arrange
		await using NetTillerOrchestrationHarness harness = await NetTillerOrchestrationHarness.StartAsync(cancellationToken: TestContext.Current.CancellationToken);
		FakeDevice device = harness.Fleet.Device("r1");
		device.OnGetConfig = (index, _) => index == 0 ? throw NetTillerFailure.Create(DeviceErrorCodes.CONNECT_FAILED, "The connection failed.") : "config";

		// Act
		HarnessRun<ConfigPushResultV2> run = await PushAsync(harness, PushOf("r1", OrchestrationTestData.NtpChange));

		// Assert
		Assert.Equal(ConfigPushOutcome.Applied, run.Result.Outcome);
		Assert.Equal(3, device.Calls("Get"));
		Assert.Equal(1, device.Calls("Send"));
	}

	/// <summary>
	/// Verifies that the applying activity is never retried by the orchestration, even for a retriable failure.
	/// </summary>
	[Fact]
	public async Task Push_ApplyActivityFails_IsNotRetried()
	{
		// Arrange
		await using NetTillerOrchestrationHarness harness = await NetTillerOrchestrationHarness.StartAsync(cancellationToken: TestContext.Current.CancellationToken);
		FakeDevice device = harness.Fleet.Device("r1");
		device.OnSendConfig = (_, _) => throw NetTillerFailure.Create(DeviceErrorCodes.CONNECT_FAILED, "The connection failed.");

		// Act
		HarnessRun<ConfigPushResultV2> run = await PushAsync(harness, PushOf("r1", OrchestrationTestData.NtpChange));

		// Assert
		Assert.Equal(ConfigPushOutcome.Failed, run.Result.Outcome);
		Assert.Equal(DeviceErrorCodes.CONNECT_FAILED, run.Result.ErrorCode);
		Assert.Equal(1, device.Calls("Send"));
		Assert.Equal(0, device.Calls("Batch"));
		Assert.Equal(0, device.Calls("Save"));
	}

	/// <summary>
	/// Verifies that a failed save is reported as a failure that leaves the change applied but not saved.
	/// </summary>
	[Fact]
	public async Task Push_SaveFails_ReportsFailureWithChangeApplied()
	{
		// Arrange
		await using NetTillerOrchestrationHarness harness = await NetTillerOrchestrationHarness.StartAsync(cancellationToken: TestContext.Current.CancellationToken);
		harness.Fleet.Device("r1").OnSaveConfig = _ => throw NetTillerFailure.Create(DeviceErrorCodes.TIMEOUT, "The save timed out.");

		// Act
		HarnessRun<ConfigPushResultV2> run = await PushAsync(harness, PushOf("r1", OrchestrationTestData.NtpChange));

		// Assert
		Assert.Equal(ConfigPushOutcome.Failed, run.Result.Outcome);
		Assert.Equal(DeviceErrorCodes.TIMEOUT, run.Result.ErrorCode);
		Assert.True(run.Result.ChangeApplied);
		Assert.False(run.Result.Saved);
		Assert.Equal(1, harness.Fleet.Device("r1").Calls("Save"));
	}

	/// <summary>
	/// Verifies that only the apply of a push that must save asks to be refused where the save could not follow: its rollback does not, and neither does a push that saves where it can or not at all.
	/// </summary>
	/// <param name="mode">The save mode of the push.</param>
	/// <param name="required">Whether the apply asks for a save to be possible.</param>
	/// <returns>A task that completes when the test has run.</returns>
	[Theory]
	[InlineData(ConfigPushSaveMode.Save, true)]
	[InlineData(ConfigPushSaveMode.SaveIfSupported, false)]
	[InlineData(ConfigPushSaveMode.None, false)]
	public async Task Push_OnlyTheApplyOfAPushThatMustSaveAsksForASaveToBePossible(ConfigPushSaveMode mode, bool required)
	{
		// Arrange
		await using NetTillerOrchestrationHarness harness = await NetTillerOrchestrationHarness.StartAsync(cancellationToken: TestContext.Current.CancellationToken);
		FakeDevice device = harness.Fleet.Device("r1");
		device.OnCommand = (_, _) => "not converged";
		ConfigChangeV2 change = OrchestrationTestData.NtpChange with { SaveMode = mode, Verify = OrchestrationTestData.NtpVerify with { Timeout = TimeSpan.Zero } };

		// Act
		_ = await PushAsync(harness, PushOf("r1", change));

		// Assert
		Assert.Equal(2, device.ConfigRequests.Count);
		Assert.Equal(required, device.ConfigRequests[0].RequireSaveSupport);
		Assert.False(device.ConfigRequests[1].RequireSaveSupport);
	}

	/// <summary>
	/// Verifies what a push that asks to save does where the refusal comes from the save itself: the change is applied first and the push then fails, with the change applied. Only a push that commits on a platform where a commit persists and there is no save command is refused up front.
	/// </summary>
	/// <returns>A task that completes when the test has run.</returns>
	[Fact]
	public async Task Push_SaveUnsupportedAfterApply_FailsWithTheChangeApplied()
	{
		// Arrange
		await using NetTillerOrchestrationHarness harness = await NetTillerOrchestrationHarness.StartAsync(cancellationToken: TestContext.Current.CancellationToken);
		harness.Fleet.Device("r1").OnSaveConfig = _ => throw NetTillerFailure.Create(DeviceErrorCodes.UNSUPPORTED, "The platform has no save command.");

		// Act
		HarnessRun<ConfigPushResultV2> run = await PushAsync(harness, PushOf("r1", OrchestrationTestData.NtpChange));

		// Assert
		Assert.Equal(ConfigPushOutcome.Failed, run.Result.Outcome);
		Assert.Equal(DeviceErrorCodes.UNSUPPORTED, run.Result.ErrorCode);
		Assert.True(run.Result.ChangeApplied);
		Assert.False(run.Result.Saved);
	}

	/// <summary>
	/// Verifies that choosing not to save leaves the change in the running configuration only.
	/// </summary>
	[Fact]
	public async Task Push_SaveModeNone_DoesNotSave()
	{
		// Arrange
		await using NetTillerOrchestrationHarness harness = await NetTillerOrchestrationHarness.StartAsync(cancellationToken: TestContext.Current.CancellationToken);
		ConfigChangeV2 change = OrchestrationTestData.NtpChange with { SaveMode = ConfigPushSaveMode.None };

		// Act
		HarnessRun<ConfigPushResultV2> run = await PushAsync(harness, PushOf("r1", change));

		// Assert
		Assert.Equal(ConfigPushOutcome.Applied, run.Result.Outcome);
		Assert.False(run.Result.Saved);
		Assert.Equal(0, harness.Fleet.Device("r1").Calls("Save"));
	}

	/// <summary>
	/// Verifies that a change with no guard, backup, verification, or save reduces to one apply call.
	/// </summary>
	[Fact]
	public async Task Push_WithoutGuardBackupVerifyOrSave_JustApplies()
	{
		// Arrange
		await using NetTillerOrchestrationHarness harness = await NetTillerOrchestrationHarness.StartAsync(cancellationToken: TestContext.Current.CancellationToken);
		ConfigChangeV2 change = new(["ntp server 10.0.0.1"]) { BackupBeforeChange = false, CaptureAfterChange = false, SaveMode = ConfigPushSaveMode.None };

		// Act
		HarnessRun<ConfigPushResultV2> run = await PushAsync(harness, PushOf("r1", change));

		// Assert
		Assert.Equal(ConfigPushOutcome.Applied, run.Result.Outcome);
		Assert.Null(run.Result.BeforeSha256);
		Assert.Null(run.Result.AfterSha256);
		Assert.Equal(["Send"], harness.Fleet.Operations("r1"));
	}

	/// <summary>
	/// Verifies that an invalid verification pattern fails the orchestration before any activity runs.
	/// </summary>
	[Fact]
	public async Task Push_InvalidVerifyPattern_FailsBeforeAnyActivity()
	{
		// Arrange
		await using NetTillerOrchestrationHarness harness = await NetTillerOrchestrationHarness.StartAsync(cancellationToken: TestContext.Current.CancellationToken);
		ConfigChangeV2 change = OrchestrationTestData.NtpChange with { Verify = new ConfigVerifyV2(["show running-config"], ["ntp ("]) };

		// Act
		HarnessRun<ConfigPushResultV2> run = await PushAsync(harness, PushOf("r1", change));

		// Assert
		Assert.Equal(OrchestrationStatus.Failed, run.State.OrchestrationStatus);
		Assert.Contains("not a valid regular expression", run.State.Output, StringComparison.Ordinal);
		Assert.Empty(harness.Fleet.Log);
	}

	/// <summary>
	/// Verifies that a <see langword="null"/> entry in the expected patterns fails the push at its input validation, before any activity runs: it could never match, so
	/// the verification would fail after the change was applied and roll back a change that is in effect.
	/// </summary>
	[Fact]
	public async Task Push_NullExpectPattern_FailsBeforeAnyActivity()
	{
		// Arrange
		await using NetTillerOrchestrationHarness harness = await NetTillerOrchestrationHarness.StartAsync(cancellationToken: TestContext.Current.CancellationToken);
		ConfigChangeV2 change = OrchestrationTestData.NtpChange with { Verify = new ConfigVerifyV2(["show running-config"], ["ntp server", null!]) };

		// Act
		HarnessRun<ConfigPushResultV2> run = await PushAsync(harness, PushOf("r1", change));

		// Assert
		Assert.Equal(OrchestrationStatus.Failed, run.State.OrchestrationStatus);
		Assert.Contains("verification expect pattern #1 must not be null", run.State.Output, StringComparison.Ordinal);
		Assert.Empty(harness.Fleet.Log);
	}

	/// <summary>
	/// Verifies that the push uses the credential domain named by the target's service key for every step.
	/// </summary>
	[Fact]
	public async Task Push_KeyedTarget_UsesCredentialDomainActivities()
	{
		// Arrange
		HarnessOptions options = new();
		options.Domains.Add("prod-core");
		await using NetTillerOrchestrationHarness harness = await NetTillerOrchestrationHarness.StartAsync(options, TestContext.Current.CancellationToken);
		ConfigPushInputV2 input = new(OrchestrationTestData.Target("r1", "prod-core"), OrchestrationTestData.NtpChange);

		// Act
		HarnessRun<ConfigPushResultV2> run = await PushAsync(harness, input);

		// Assert
		Assert.Equal(ConfigPushOutcome.Applied, run.Result.Outcome);
		Assert.Equal(["prod-core"], harness.Fleet.Log.Select(static call => call.Domain).Distinct());
	}

	#endregion

	#region FleetPushOrchestration

	/// <summary>
	/// Verifies the rollout order: the canary completes before any wave starts, waves run in order, and each regular wave after the canary waits on a durable timer.
	/// </summary>
	[Fact]
	public async Task FleetPush_CanaryThenWaves_RunsInOrderWithPauseTimers()
	{
		// Arrange
		await using NetTillerOrchestrationHarness harness = await NetTillerOrchestrationHarness.StartAsync(cancellationToken: TestContext.Current.CancellationToken);
		DeviceTargetV2[] targets = OrchestrationTestData.Targets(7);
		FleetPushInputV2 input = new(targets, OrchestrationTestData.NtpChange) { CanaryCount = 1, WaveSize = 3, PauseBetweenWaves = TimeSpan.FromMilliseconds(150), Retry = OrchestrationTestData.FastRetry };

		// Act
		HarnessRun<FleetPushResultV2> run = await harness.RunAsync<FleetPushResultV2>(ORCH_FLEET_PUSH_NAME, ORCH_FLEET_PUSH_VERSION, input, TestContext.Current.CancellationToken);

		// Assert
		FleetSummaryV2 summary = run.Result.Summary;
		Assert.False(run.Result.CanaryHalted);
		Assert.False(summary.Aborted);
		Assert.Equal(7, summary.Succeeded);
		Assert.Equal(2, summary.WavesCompleted);
		Assert.All(summary.Devices, static entry => Assert.Equal("Applied", entry.Outcome));
		Assert.All(summary.Devices, static entry => Assert.NotNull(entry.BeforeSha256));
		IReadOnlyList<FakeCall> log = harness.Fleet.Log;
		int Last(string host) => log.Where(call => call.Host == host).Max(static call => call.Sequence);
		int First(string host) => log.Where(call => call.Host == host).Min(static call => call.Sequence);
		Assert.True(Last("r1") < _wave1.Min(First), "The canary must finish before the first wave starts.");
		Assert.True(_wave1.Max(Last) < _wave2.Min(First), "Wave 1 must finish before wave 2 starts.");
		IReadOnlyList<HistoryEvent> history = await harness.GetHistoryAsync(run.Instance);
		Assert.Equal(2, OrchestrationTestData.TimerCount(history));
		Assert.Equal(7, OrchestrationTestData.ChildCount(history));
	}

	/// <summary>
	/// Verifies that a failing canary halts the rollout before any regular wave, and that the rest of the fleet is left untouched.
	/// </summary>
	[Fact]
	public async Task FleetPush_CanaryFails_HaltsBeforeAnyWave()
	{
		// Arrange
		await using NetTillerOrchestrationHarness harness = await NetTillerOrchestrationHarness.StartAsync(cancellationToken: TestContext.Current.CancellationToken);
		harness.Fleet.Device("r1").OnSendConfig = (_, _) => new DeviceConfigResultV2(Applied: false, ErrorDetected: true, ErrorLine: "bad", RolledBack: true) { RollbackAttempted = true, Rollback = NetTillerRollbackOutcome.RolledBack };
		FleetPushInputV2 input = new(OrchestrationTestData.Targets(4), OrchestrationTestData.NtpChange) { PauseBetweenWaves = TimeSpan.FromMilliseconds(50) };

		// Act
		HarnessRun<FleetPushResultV2> run = await harness.RunAsync<FleetPushResultV2>(ORCH_FLEET_PUSH_NAME, ORCH_FLEET_PUSH_VERSION, input, TestContext.Current.CancellationToken);

		// Assert
		FleetSummaryV2 summary = run.Result.Summary;
		Assert.True(run.Result.CanaryHalted);
		Assert.True(summary.Aborted);
		Assert.Contains("Canary device 'r1' failed", summary.AbortReason, StringComparison.Ordinal);
		Assert.Single(summary.Devices);
		Assert.Equal("RolledBack", summary.Devices[0].Outcome);
		Assert.Equal(DeviceErrorCodes.CONFIG_REJECTED, summary.Devices[0].ErrorCode);
		Assert.Equal(3, summary.NotAttempted);
		Assert.DoesNotContain(harness.Fleet.Log, static call => call.Host != "r1");
		Assert.Equal(0, OrchestrationTestData.TimerCount(await harness.GetHistoryAsync(run.Instance)));
	}

	/// <summary>
	/// Verifies that failures within the budget do not stop the rollout, and that the rollout stops once the budget is exceeded.
	/// </summary>
	[Fact]
	public async Task FleetPush_FailureBudgetExceeded_StopsAfterTheWave()
	{
		// Arrange
		await using NetTillerOrchestrationHarness harness = await NetTillerOrchestrationHarness.StartAsync(cancellationToken: TestContext.Current.CancellationToken);
		foreach (string name in _failingDevices)
		{
			harness.Fleet.Device(name).OnSendConfig = (_, _) => throw NetTillerFailure.Create(DeviceErrorCodes.TIMEOUT, "The device did not answer.");
		}

		FleetPushInputV2 input = new(OrchestrationTestData.Targets(8), OrchestrationTestData.NtpChange)
		{
			CanaryCount = 0,
			WaveSize = 2,
			PauseBetweenWaves = TimeSpan.Zero,
			MaxFailurePercent = 25,
		};

		// Act
		HarnessRun<FleetPushResultV2> run = await harness.RunAsync<FleetPushResultV2>(ORCH_FLEET_PUSH_NAME, ORCH_FLEET_PUSH_VERSION, input, TestContext.Current.CancellationToken);

		// Assert
		FleetSummaryV2 summary = run.Result.Summary;
		Assert.False(run.Result.CanaryHalted);
		Assert.True(summary.Aborted);
		Assert.Contains("3 of 8", summary.AbortReason, StringComparison.Ordinal);
		Assert.Equal(6, summary.Devices.Count);
		Assert.Equal(2, summary.NotAttempted);
		Assert.Equal(3, summary.Failed);
		Assert.Equal(DeviceErrorCodes.TIMEOUT, Entry(summary, "r4").ErrorCode);
		Assert.DoesNotContain(harness.Fleet.Log, static call => call.Host is "r7" or "r8");
	}

	/// <summary>
	/// Verifies that devices that already have the change count as successes, not failures.
	/// </summary>
	[Fact]
	public async Task FleetPush_AlreadyAppliedDevices_AreNotFailures()
	{
		// Arrange
		await using NetTillerOrchestrationHarness harness = await NetTillerOrchestrationHarness.StartAsync(cancellationToken: TestContext.Current.CancellationToken);
		harness.Fleet.Device("r2").Running.Add("ntp server 10.0.0.1");
		ConfigChangeV2 change = OrchestrationTestData.NtpChange with { Guard = _ntpGuard };
		FleetPushInputV2 input = new(OrchestrationTestData.Targets(3), change) { CanaryCount = 0, WaveSize = 3, PauseBetweenWaves = TimeSpan.Zero };

		// Act
		HarnessRun<FleetPushResultV2> run = await harness.RunAsync<FleetPushResultV2>(ORCH_FLEET_PUSH_NAME, ORCH_FLEET_PUSH_VERSION, input, TestContext.Current.CancellationToken);

		// Assert
		FleetSummaryV2 summary = run.Result.Summary;
		Assert.Equal(3, summary.Succeeded);
		Assert.Equal(0, summary.Failed);
		Assert.Equal("AlreadyApplied", Entry(summary, "r2").Outcome);
		Assert.Equal("Applied", Entry(summary, "r1").Outcome);
	}

	/// <summary>
	/// Verifies that the rollout continues as new every N devices, keeps the canary-first order, and still pauses before regular waves in later executions.
	/// </summary>
	[Fact]
	public async Task FleetPush_ContinueAsNew_KeepsOrderAndPauses()
	{
		// Arrange
		await using NetTillerOrchestrationHarness harness = await NetTillerOrchestrationHarness.StartAsync(cancellationToken: TestContext.Current.CancellationToken);
		DeviceTargetV2[] targets = OrchestrationTestData.Targets(5);
		FleetPushInputV2 input = new(targets, OrchestrationTestData.NtpChange) { CanaryCount = 1, WaveSize = 2, PauseBetweenWaves = TimeSpan.FromMilliseconds(30), ContinueAsNewEvery = 2 };

		// Act
		HarnessRun<FleetPushResultV2> run = await harness.RunAsync<FleetPushResultV2>(ORCH_FLEET_PUSH_NAME, ORCH_FLEET_PUSH_VERSION, input, TestContext.Current.CancellationToken);

		// Assert
		IReadOnlyList<OrchestrationState> executions = await harness.GetExecutionsAsync(run.Instance.InstanceId);
		Assert.Equal(2, executions.Count);
		FleetSummaryV2 summary = run.Result.Summary;
		Assert.Equal(targets.Select(static target => target.Name), summary.Devices.Select(static entry => entry.Name));
		Assert.Equal(5, summary.Succeeded);
		Assert.Equal(2, summary.WavesCompleted);
		Assert.Equal(1, OrchestrationTestData.TimerCount(await harness.GetHistoryAsync(executions[0].OrchestrationInstance)));
		Assert.Equal(1, OrchestrationTestData.TimerCount(await harness.GetHistoryAsync(executions[1].OrchestrationInstance)));
	}

	/// <summary>
	/// Verifies that a repeated device name is rejected before any device is touched.
	/// </summary>
	[Fact]
	public async Task FleetPush_DuplicateTargetNames_FailsBeforeScheduling()
	{
		// Arrange
		await using NetTillerOrchestrationHarness harness = await NetTillerOrchestrationHarness.StartAsync(cancellationToken: TestContext.Current.CancellationToken);
		FleetPushInputV2 input = new([OrchestrationTestData.Target("r1"), OrchestrationTestData.Target("r1")], OrchestrationTestData.NtpChange);

		// Act
		HarnessRun<FleetPushResultV2> run = await harness.RunAsync<FleetPushResultV2>(ORCH_FLEET_PUSH_NAME, ORCH_FLEET_PUSH_VERSION, input, TestContext.Current.CancellationToken);

		// Assert
		Assert.Equal(OrchestrationStatus.Failed, run.State.OrchestrationStatus);
		Assert.Contains("repeats the name", run.State.Output, StringComparison.Ordinal);
		Assert.Empty(harness.Fleet.Log);
	}

	/// <summary>
	/// Verifies that a child push orchestration that faults is recorded as a failed device with its code and does not fault the rollout.
	/// </summary>
	[Fact]
	public async Task FleetPush_FaultingChild_IsRecordedAsFailedDevice()
	{
		// Arrange
		HarnessOptions options = new() { OrchestrationTypes = [typeof(FleetPushOrchestration), typeof(FaultingConfigPushOrchestration)] };
		await using NetTillerOrchestrationHarness harness = await NetTillerOrchestrationHarness.StartAsync(options, TestContext.Current.CancellationToken);
		FleetPushInputV2 input = new(OrchestrationTestData.Targets(2), OrchestrationTestData.NtpChange) { CanaryCount = 0, WaveSize = 2, PauseBetweenWaves = TimeSpan.Zero, MaxFailurePercent = 100 };

		// Act
		HarnessRun<FleetPushResultV2> run = await harness.RunAsync<FleetPushResultV2>(ORCH_FLEET_PUSH_NAME, ORCH_FLEET_PUSH_VERSION, input, TestContext.Current.CancellationToken);

		// Assert
		Assert.Equal(OrchestrationStatus.Completed, run.State.OrchestrationStatus);
		FleetSummaryV2 summary = run.Result.Summary;
		Assert.Equal(1, summary.Failed);
		Assert.Equal("Failed", Entry(summary, "r2").Outcome);
		Assert.Equal(DeviceErrorCodes.CONNECT_FAILED, Entry(summary, "r2").ErrorCode);
		Assert.Equal("Applied", Entry(summary, "r1").Outcome);
	}

	#endregion

	/// <summary>
	/// A stand-in for the per-device push orchestration whose instance for <c>r2</c> faults with a coded message.
	/// </summary>
	[Orchestration(Name = ORCH_CONFIG_PUSH_NAME, Version = ORCH_CONFIG_PUSH_VERSION)]
	[SuppressMessage("Performance", "CA1812:Avoid uninstantiated internal classes", Justification = "This class is instantiated via reflection by the DTFx runtime, so it is not actually unused.")]
	private sealed class FaultingConfigPushOrchestration : OrchestrationBase<ConfigPushInputV2, ConfigPushResultV2>
	{
		protected override Task<ConfigPushResultV2> ExecuteAsync(EOrchestrationContext context, ConfigPushInputV2 input)
			=> input.Target.Name == "r2"
				? throw new InvalidOperationException("[NT:ConnectFailed] The child orchestration failed.")
				: Task.FromResult(new ConfigPushResultV2(input.Target.Name, ConfigPushOutcome.Applied));
	}
}
