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
public sealed partial class PushOrchestrationTests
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
