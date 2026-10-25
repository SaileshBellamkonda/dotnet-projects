// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using GoldBull.NetTiller.DTFx.Harness;

using static GoldBull.NetTiller.DTFx.NetTillerDTFxConstants;

namespace GoldBull.NetTiller.DTFx.Orchestrations;

/// <summary>
/// Runs the configuration push where an activity answers without proving what it did: a save that is not confirmed, a verification of a commit of unknown outcome whose commands fail, and a rejected apply that only says it was rolled back.
/// </summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class PushUnprovenResultOrchestrationTests
{
	private static Task<HarnessRun<ConfigPushResultV2>> PushAsync(NetTillerOrchestrationHarness harness, ConfigChangeV2 change)
		=> harness.RunAsync<ConfigPushResultV2>(ORCH_CONFIG_PUSH_NAME, ORCH_CONFIG_PUSH_VERSION, new ConfigPushInputV2(OrchestrationTestData.Target("r1"), change) { Retry = OrchestrationTestData.FastRetry }, TestContext.Current.CancellationToken);

	/// <summary>
	/// Verifies that a save that the device did not confirm ends the push as failed, with the change applied and not reported as saved.
	/// </summary>
	[Fact]
	public async Task Push_SaveNotConfirmed_IsNotReportedAsSaved()
	{
		// Arrange
		await using NetTillerOrchestrationHarness harness = await NetTillerOrchestrationHarness.StartAsync(cancellationToken: TestContext.Current.CancellationToken);
		FakeDevice device = harness.Fleet.Device("r1");
		device.OnSaveConfig = _ => new DeviceConfigSaveResultV2(Saved: false);

		// Act
		HarnessRun<ConfigPushResultV2> run = await PushAsync(harness, OrchestrationTestData.NtpChange);

		// Assert
		Assert.NotEqual(ConfigPushOutcome.Applied, run.Result.Outcome);
		Assert.False(run.Result.Saved);
		Assert.True(run.Result.ChangeApplied);
		Assert.Contains("did not confirm that the configuration was saved", run.Result.Error, StringComparison.Ordinal);
	}

	/// <summary>
	/// Verifies that a commit of unknown outcome is not judged applied when the verification commands fail: the outcome stays unknown.
	/// </summary>
	[Fact]
	public async Task Push_CommitUnknownAndTheVerificationCommandsFail_StaysUnknown()
	{
		// Arrange
		await using NetTillerOrchestrationHarness harness = await NetTillerOrchestrationHarness.StartAsync(cancellationToken: TestContext.Current.CancellationToken);
		FakeDevice device = harness.Fleet.Device("r1");
		device.Platform = FakePlatform.CiscoXr;
		device.Running.Add("hostname r1");
		device.OnCommit = _ =>
		{
			device.CommitCandidate();
			return FakeCommitResult.Unconfirmed;
		};
		device.CommandError = static _ => "% Invalid input";
		ConfigChangeV2 change = OrchestrationTestData.NtpChange with { CommitAfter = true, SaveMode = ConfigPushSaveMode.None, BackupBeforeChange = false, CommitReconcileTimeout = TimeSpan.FromMilliseconds(100) };

		// Act
		HarnessRun<ConfigPushResultV2> run = await PushAsync(harness, change);

		// Assert
		Assert.Equal(ConfigPushOutcome.Unknown, run.Result.Outcome);
		Assert.Equal(DeviceErrorCodes.COMMIT_OUTCOME_UNKNOWN, run.Result.ErrorCode);
		Assert.True(device.Calls("Batch") > 0);
	}

	/// <summary>
	/// Verifies that an apply, or a rollback, that accepts the lines of a committing push without confirming the commit is decided by reading the device back.
	/// </summary>
	/// <param name="rollback">Whether the unconfirmed commit is the one of the rollback.</param>
	[Theory]
	[InlineData(false)]
	[InlineData(true)]
	public async Task Push_AcceptedWithoutAConfirmedCommit_IsDecidedByTheReadBack(bool rollback)
	{
		// Arrange
		await using NetTillerOrchestrationHarness harness = await NetTillerOrchestrationHarness.StartAsync(cancellationToken: TestContext.Current.CancellationToken);
		FakeDevice device = harness.Fleet.Device("r1");
		device.Platform = FakePlatform.CiscoXr;
		device.OnCommand = static (_, _) => "not converged";
		device.OnSendConfig = (index, _) => new DeviceConfigResultV2(Applied: true) { Committed = rollback && index == 0 };
		ConfigChangeV2 change = OrchestrationTestData.NtpChange with
		{
			CommitAfter = true,
			SaveMode = ConfigPushSaveMode.None,
			CommitReconcileTimeout = TimeSpan.FromMilliseconds(100),
			Verify = OrchestrationTestData.NtpVerify with { Timeout = TimeSpan.FromMilliseconds(100) },
		};

		// Act
		HarnessRun<ConfigPushResultV2> run = await PushAsync(harness, change);

		// Assert
		Assert.NotEqual(ConfigPushOutcome.Applied, run.Result.Outcome);
		Assert.True(run.Result.CommitReconciled);
		Assert.Equal(rollback, run.Result.RollbackAttempted);
	}

	/// <summary>
	/// Verifies that a rejected apply that only says the lines were rolled back counts as a rollback that was attempted.
	/// </summary>
	[Fact]
	public async Task Push_RejectedApplyThatOnlySaysRolledBack_CountsTheRollback()
	{
		// Arrange
		await using NetTillerOrchestrationHarness harness = await NetTillerOrchestrationHarness.StartAsync(cancellationToken: TestContext.Current.CancellationToken);
		harness.Fleet.Device("r1").OnSendConfig = static (_, _) => new DeviceConfigResultV2(Applied: false, ErrorDetected: true, ErrorLine: "ntp server 10.0.0.1") { RolledBack = true };

		// Act
		HarnessRun<ConfigPushResultV2> run = await PushAsync(harness, OrchestrationTestData.NtpChange);

		// Assert
		Assert.True(run.Result.RollbackAttempted);
		Assert.False(run.Result.Saved);
		Assert.Equal(DeviceErrorCodes.CONFIG_REJECTED, run.Result.ErrorCode);
	}
}
