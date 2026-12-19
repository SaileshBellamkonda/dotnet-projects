// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using DurableTask.Core.History;

using GoldBull.NetTiller.DTFx.Harness;

using static GoldBull.NetTiller.DTFx.NetTillerDTFxConstants;

namespace GoldBull.NetTiller.DTFx.Orchestrations;

public sealed partial class PushOrchestrationTests
{
	#region ConfigPushOrchestration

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
	/// Verifies what a push ends as when the worker refuses its apply step because a platform without a default error pattern got no pattern and no opt-out (the refusal comes before any line is
	/// sent): it ends as failed with the change not applied and not partial, the rollback is not attempted, and the request is not sent again (the refusal is not retriable). The refusal is scripted on the
	/// fake device: that the real step makes it is proven with the step tests.
	/// </summary>
	/// <returns>A task that completes when the test has run.</returns>
	[Fact]
	public async Task Push_ApplyRefusedForMissingErrorPattern_FailsWithTheDeviceUntouchedAndIsNotRetried()
	{
		// Arrange
		await using NetTillerOrchestrationHarness harness = await NetTillerOrchestrationHarness.StartAsync(cancellationToken: TestContext.Current.CancellationToken);
		FakeDevice device = harness.Fleet.Device("r1");
		device.OnSendConfig = (_, _) => throw NetTillerFailure.Create(DeviceErrorCodes.UNSUPPORTED, "Device type 'linux' has no default error pattern. Set ErrorPattern, or DeviceConfigOptions.NoDefaultErrorPattern to opt out.", NetTillerRollbackOutcome.NotNeeded, partiallyApplied: false, rollbackAttempted: false);

		// Act
		HarnessRun<ConfigPushResultV2> run = await PushAsync(harness, PushOf("r1", OrchestrationTestData.NtpChange));

		// Assert
		Assert.Equal(ConfigPushOutcome.Failed, run.Result.Outcome);
		Assert.Equal(DeviceErrorCodes.UNSUPPORTED, run.Result.ErrorCode);
		Assert.False(run.Result.ChangeApplied);
		Assert.False(run.Result.PartiallyApplied);
		Assert.False(run.Result.RollbackAttempted);
		Assert.Contains("NoDefaultErrorPattern", run.Result.Error, StringComparison.Ordinal);
		Assert.Equal(1, device.Calls("Send"));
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
}
