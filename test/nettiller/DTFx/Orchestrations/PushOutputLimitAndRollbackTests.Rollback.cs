// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using GoldBull.NetTiller.DTFx.Harness;

using static GoldBull.NetTiller.DTFx.NetTillerDTFxConstants;

namespace GoldBull.NetTiller.DTFx.Orchestrations;

public sealed partial class PushOutputLimitAndRollbackTests
{
	#region Rollback reported by the activity

	/// <summary>
	/// Verifies that an activity that raised after it rolled back in its own session (a lost prompt, a read timeout) ends the push as rolled back: the device is restored, as it is
	/// after a rejected line that the session rolled back, and the outcome carries the failure's own code. The orchestration reads the rollback from the failure's structured token (the
	/// engine delivers only the reason) and sends nothing more.
	/// </summary>
	[Fact]
	public async Task Push_ApplyFailsAfterTheActivityRolledBack_EndsRolledBackWithTheCodeOfTheFailure()
	{
		// Arrange
		await using NetTillerOrchestrationHarness harness = await NetTillerOrchestrationHarness.StartAsync(cancellationToken: TestContext.Current.CancellationToken);
		FakeDevice device = harness.Fleet.Device("r1");
		device.OnSendConfig = (_, _) => throw NetTillerFailure.Create(DeviceErrorCodes.TIMEOUT, "The device stopped answering.", NetTillerRollbackOutcome.RolledBack);

		// Act
		HarnessRun<ConfigPushResultV2> run = await PushAsync(harness, "r1", OrchestrationTestData.NtpChange);

		// Assert
		Assert.Equal(ConfigPushOutcome.RolledBack, run.Result.Outcome);
		Assert.Equal(DeviceErrorCodes.TIMEOUT, run.Result.ErrorCode);
		Assert.True(run.Result.RollbackAttempted);
		Assert.False(run.Result.ChangeApplied);
		Assert.False(run.Result.PartiallyApplied);
		Assert.Equal(1, device.Calls("Send"));
		Assert.DoesNotContain("pre-change state", run.Result.Error, StringComparison.Ordinal);
	}

	/// <summary>
	/// Verifies that an activity whose own rollback was sent and did not succeed (the token reads as a failed rollback) is reported with <c>RollbackAttempted</c> and as a failed push that
	/// may have left part of the change on the device, even when the reason carries no partial token: an unknown rollback is an unknown device, never a clean one.
	/// </summary>
	[Fact]
	public async Task Push_ApplyFailsAfterARollbackThatFailed_ReportsTheAttemptAndAnUnknownDevice()
	{
		// Arrange
		await using NetTillerOrchestrationHarness harness = await NetTillerOrchestrationHarness.StartAsync(cancellationToken: TestContext.Current.CancellationToken);
		FakeDevice device = harness.Fleet.Device("r1");
		device.OnSendConfig = (_, _) => throw NetTillerFailure.Create(DeviceErrorCodes.TIMEOUT, "The device stopped answering.", NetTillerRollbackOutcome.Unknown, partiallyApplied: false, rollbackAttempted: true);

		// Act
		HarnessRun<ConfigPushResultV2> run = await PushAsync(harness, "r1", OrchestrationTestData.NtpChange);

		// Assert
		Assert.Equal(ConfigPushOutcome.Failed, run.Result.Outcome);
		Assert.Equal(DeviceErrorCodes.TIMEOUT, run.Result.ErrorCode);
		Assert.True(run.Result.RollbackAttempted);
		Assert.True(run.Result.PartiallyApplied);
		Assert.False(run.Result.ChangeApplied);
		Assert.Equal(1, device.Calls("Send"));
	}

	/// <summary>
	/// Verifies that an activity that raised without a rollback (nothing was sent, or none was configured) is reported without one.
	/// </summary>
	[Fact]
	public async Task Push_ApplyFailsWithoutARollback_DoesNotReportRollbackAttempted()
	{
		// Arrange
		await using NetTillerOrchestrationHarness harness = await NetTillerOrchestrationHarness.StartAsync(cancellationToken: TestContext.Current.CancellationToken);
		FakeDevice device = harness.Fleet.Device("r1");
		device.OnSendConfig = (_, _) => throw NetTillerFailure.Create(DeviceErrorCodes.TIMEOUT, "The device stopped answering.");

		// Act
		HarnessRun<ConfigPushResultV2> run = await PushAsync(harness, "r1", OrchestrationTestData.NtpChange);

		// Assert
		Assert.Equal(ConfigPushOutcome.Failed, run.Result.Outcome);
		Assert.False(run.Result.RollbackAttempted);
	}

	/// <summary>
	/// Verifies that an activity that raised after it had accepted lines and could not roll them back says so in its reason, and the orchestration flags the
	/// result as partially applied while <c>ChangeApplied</c> stays false: the device is not in its pre-change state, and the complete change is not in effect.
	/// </summary>
	/// <param name="attempted">Whether the activity sent rollback lines that did not succeed.</param>
	[Theory]
	[InlineData(false)]
	[InlineData(true)]
	public async Task Push_ApplyFailsAndTheReasonSaysTheDeviceMayHoldPartOfTheChange_IsPartiallyApplied(bool attempted)
	{
		// Arrange
		await using NetTillerOrchestrationHarness harness = await NetTillerOrchestrationHarness.StartAsync(cancellationToken: TestContext.Current.CancellationToken);
		FakeDevice device = harness.Fleet.Device("r1");
		device.OnSendConfig = (_, _) => throw NetTillerFailure.Create(DeviceErrorCodes.CONFIG_REJECTED, "The device rejected the configuration line.", NetTillerRollbackOutcome.Unknown, partiallyApplied: true, rollbackAttempted: attempted);

		// Act
		HarnessRun<ConfigPushResultV2> run = await PushAsync(harness, "r1", OrchestrationTestData.NtpChange);

		// Assert
		Assert.Equal(ConfigPushOutcome.Failed, run.Result.Outcome);
		Assert.Equal(DeviceErrorCodes.CONFIG_REJECTED, run.Result.ErrorCode);
		Assert.True(run.Result.PartiallyApplied);
		Assert.False(run.Result.ChangeApplied);
		Assert.Equal(attempted, run.Result.RollbackAttempted);
	}

	/// <summary>
	/// Verifies what a push that commits ends as when the applying activity was cut off by its deadline while a line was still to be written: the activity raises
	/// a plain timeout with the partial token (nothing was committed, because the commit follows the last line), so the push ends as failed and flagged, with the
	/// reason as the code, and does not go to the read-back of an unconfirmed commit (no timer, no reconcile), which would find the device unchanged and end as
	/// not applied without saying that lines may be pending in the candidate.
	/// </summary>
	[Fact]
	public async Task Push_CommitPushWhoseApplyTimedOutBeforeTheLastLine_EndsFailedAndFlaggedWithoutAReadBack()
	{
		// Arrange
		await using NetTillerOrchestrationHarness harness = await NetTillerOrchestrationHarness.StartAsync(cancellationToken: TestContext.Current.CancellationToken);
		FakeDevice device = harness.Fleet.Device("r1");
		device.Platform = FakePlatform.Junos;
		device.Running.Add("hostname r1");
		device.OnSendConfig = (_, _) => throw NetTillerFailure.Create(DeviceErrorCodes.TIMEOUT, "The activity exceeded its timeout.", NetTillerRollbackOutcome.Unknown, partiallyApplied: true);
		ConfigChangeV2 change = OrchestrationTestData.NtpChange with
		{
			CommitAfter = true,
			SaveMode = ConfigPushSaveMode.None,
			CommitReconcileTimeout = _window,
		};

		// Act
		HarnessRun<ConfigPushResultV2> run = await PushAsync(harness, "r1", change);

		// Assert
		ConfigPushResultV2 result = run.Result;
		Assert.Equal(ConfigPushOutcome.Failed, result.Outcome);
		Assert.Equal(DeviceErrorCodes.TIMEOUT, result.ErrorCode);
		Assert.True(result.PartiallyApplied);
		Assert.False(result.ChangeApplied);
		Assert.False(result.Committed);
		Assert.False(result.CommitReconciled);
		Assert.Equal(0, OrchestrationTestData.TimerCount(await harness.GetHistoryAsync(run.Instance)));
	}

	/// <summary>
	/// Verifies that a raised failure that reports nothing to undo (no token: nothing was accepted, the failure came before the first line) is not flagged, and that its text carries no advice
	/// about the state of the device.
	/// </summary>
	[Fact]
	public async Task Push_ApplyFailsWithNothingToUndo_IsNotPartiallyApplied()
	{
		// Arrange
		await using NetTillerOrchestrationHarness harness = await NetTillerOrchestrationHarness.StartAsync(cancellationToken: TestContext.Current.CancellationToken);
		FakeDevice device = harness.Fleet.Device("r1");
		device.OnSendConfig = (_, _) => throw NetTillerFailure.Create(DeviceErrorCodes.TIMEOUT, "The device stopped answering.", NetTillerRollbackOutcome.NotNeeded);

		// Act
		HarnessRun<ConfigPushResultV2> run = await PushAsync(harness, "r1", OrchestrationTestData.NtpChange);

		// Assert
		Assert.Equal(ConfigPushOutcome.Failed, run.Result.Outcome);
		Assert.False(run.Result.PartiallyApplied);
		Assert.DoesNotContain("pre-change state", run.Result.Error, StringComparison.Ordinal);
	}

	/// <summary>
	/// Verifies that a failure of the apply step that carries no code of the activity (the worker was lost, the activity crashed) is an unknown device, not an untouched one: the code is
	/// unknown, the push is flagged as partially applied, and the operator is told to read the device. Nothing here says that the device was not changed, so nothing may claim it.
	/// </summary>
	[Fact]
	public async Task Push_ApplyFailsWithoutACodeOfTheActivity_IsAnUnknownDevice()
	{
		// Arrange
		await using NetTillerOrchestrationHarness harness = await NetTillerOrchestrationHarness.StartAsync(cancellationToken: TestContext.Current.CancellationToken);
		FakeDevice device = harness.Fleet.Device("r1");
		device.OnSendConfig = (_, _) => throw new InvalidOperationException("The worker went away.");

		// Act
		HarnessRun<ConfigPushResultV2> run = await PushAsync(harness, "r1", OrchestrationTestData.NtpChange);

		// Assert
		Assert.Equal(ConfigPushOutcome.Failed, run.Result.Outcome);
		Assert.Equal(DeviceErrorCodes.UNKNOWN, run.Result.ErrorCode);
		Assert.True(run.Result.PartiallyApplied);
		Assert.False(run.Result.ChangeApplied);
		Assert.StartsWith("The device may not be in its pre-change state.", run.Result.Error, StringComparison.Ordinal);
	}

	#endregion

	#region Partially applied

	/// <summary>
	/// Verifies that a rejected line after earlier lines, with no rollback, is flagged as partially applied while <c>ChangeApplied</c> stays false: the
	/// device is not in its pre-change state, and the complete change is not in effect.
	/// </summary>
	[Fact]
	public async Task Push_LineRejectedAfterEarlierLinesWithoutARollback_IsPartiallyApplied()
	{
		// Arrange
		await using NetTillerOrchestrationHarness harness = await NetTillerOrchestrationHarness.StartAsync(cancellationToken: TestContext.Current.CancellationToken);
		FakeDevice device = harness.Fleet.Device("r1");
		ConfigChangeV2 change = new(["ntp server 10.0.0.1", FakeDevice.REJECT_MARKER + " bad line"]) { SaveMode = ConfigPushSaveMode.None, BackupBeforeChange = false };

		// Act
		HarnessRun<ConfigPushResultV2> run = await PushAsync(harness, "r1", change);

		// Assert
		Assert.Equal(ConfigPushOutcome.Failed, run.Result.Outcome);
		Assert.Equal(DeviceErrorCodes.CONFIG_REJECTED, run.Result.ErrorCode);
		Assert.False(run.Result.ChangeApplied);
		Assert.True(run.Result.PartiallyApplied);
		Assert.Contains("ntp server 10.0.0.1", device.Running);
	}

	/// <summary>
	/// Verifies that a rejection of the very first line, after which the device holds none of the change, is not flagged.
	/// </summary>
	[Fact]
	public async Task Push_FirstLineRejected_IsNotPartiallyApplied()
	{
		// Arrange
		await using NetTillerOrchestrationHarness harness = await NetTillerOrchestrationHarness.StartAsync(cancellationToken: TestContext.Current.CancellationToken);
		ConfigChangeV2 change = new([FakeDevice.REJECT_MARKER + " bad line", "ntp server 10.0.0.1"]) { SaveMode = ConfigPushSaveMode.None, BackupBeforeChange = false };

		// Act
		HarnessRun<ConfigPushResultV2> run = await PushAsync(harness, "r1", change);

		// Assert
		Assert.Equal(ConfigPushOutcome.Failed, run.Result.Outcome);
		Assert.False(run.Result.ChangeApplied);
		Assert.False(run.Result.PartiallyApplied);
	}

	/// <summary>
	/// Verifies that a rejected line that the session rolled back is not flagged: the rollback restored the device.
	/// </summary>
	[Fact]
	public async Task Push_LineRejectedAndRolledBack_IsNotPartiallyApplied()
	{
		// Arrange
		await using NetTillerOrchestrationHarness harness = await NetTillerOrchestrationHarness.StartAsync(cancellationToken: TestContext.Current.CancellationToken);
		ConfigChangeV2 change = OrchestrationTestData.NtpChange with { Commands = ["ntp server 10.0.0.1", FakeDevice.REJECT_MARKER + " bad line"], BackupBeforeChange = false };

		// Act
		HarnessRun<ConfigPushResultV2> run = await PushAsync(harness, "r1", change);

		// Assert
		Assert.Equal(ConfigPushOutcome.RolledBack, run.Result.Outcome);
		Assert.False(run.Result.PartiallyApplied);
		Assert.True(run.Result.RollbackAttempted);
	}

	/// <summary>
	/// Verifies that a worker that predates the line count (it reports zero) is read as "earlier lines may be there", the safe reading of an unknown.
	/// </summary>
	[Fact]
	public async Task Push_LineRejectedByAWorkerThatDoesNotReportTheLineCount_IsFlaggedAsPartiallyApplied()
	{
		// Arrange
		await using NetTillerOrchestrationHarness harness = await NetTillerOrchestrationHarness.StartAsync(cancellationToken: TestContext.Current.CancellationToken);
		FakeDevice device = harness.Fleet.Device("r1");
		device.OnSendConfig = (_, _) => new DeviceConfigResultV2(Applied: false, ErrorDetected: true, ErrorLine: "bad line");
		ConfigChangeV2 change = new(["ntp server 10.0.0.1"]) { SaveMode = ConfigPushSaveMode.None, BackupBeforeChange = false };

		// Act
		HarnessRun<ConfigPushResultV2> run = await PushAsync(harness, "r1", change);

		// Assert
		Assert.Equal(ConfigPushOutcome.Failed, run.Result.Outcome);
		Assert.True(run.Result.PartiallyApplied);
		Assert.False(run.Result.ChangeApplied);
	}

	#endregion
}
