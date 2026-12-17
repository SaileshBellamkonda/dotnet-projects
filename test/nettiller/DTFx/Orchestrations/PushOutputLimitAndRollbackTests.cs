// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using GoldBull.NetTiller.DTFx.Harness;

using static GoldBull.NetTiller.DTFx.NetTillerDTFxConstants;

namespace GoldBull.NetTiller.DTFx.Orchestrations;

/// <summary>
/// Runs the safe configuration push on the real in-process engine for two safety rules of its verdicts: a check that read output the worker
/// cut is never judged as if it had read everything (guard, verification, and the read-back of an unconfirmed commit), and what the applying
/// activity did in its own session (its rollback, the number of lines it sent) reaches the result structurally.
/// </summary>
/// <remarks>
/// Every run's history is replayed offline by the harness, so each branch is also proven deterministic.
/// </remarks>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed partial class PushOutputLimitAndRollbackTests
{
	private static readonly TimeSpan _window = TimeSpan.FromMilliseconds(300);

	private static Task<HarnessRun<ConfigPushResultV2>> PushAsync(NetTillerOrchestrationHarness harness, string device, ConfigChangeV2 change)
		=> harness.RunAsync<ConfigPushResultV2>(ORCH_CONFIG_PUSH_NAME, ORCH_CONFIG_PUSH_VERSION, new ConfigPushInputV2(OrchestrationTestData.Target(device), change) { Retry = OrchestrationTestData.FastRetry }, TestContext.Current.CancellationToken);

	private static ConfigVerifyV2 Verify(IReadOnlyList<string> expect, IReadOnlyList<string>? forbid = null, TimeSpan? timeout = null)
		=> OrchestrationTestData.NtpVerify with { ExpectPatterns = expect, ForbidPatterns = forbid, Timeout = timeout ?? _window };

	#region Verification on cut output

	/// <summary>
	/// Verifies that a verification whose output was cut and does not show the expected pattern is not judged a mismatch that is worth re-checking: it is a
	/// non-retriable Unsupported fault, so there is no waiting, the change is rolled back, and the reason says the output was cut. (An output cut before the
	/// pattern would otherwise roll back a correct change.)
	/// </summary>
	[Fact]
	public async Task Push_VerifyOutputCutAndTheExpectedPatternMissing_FailsClosedWithoutRepeatingAndRollsBack()
	{
		// Arrange
		await using NetTillerOrchestrationHarness harness = await NetTillerOrchestrationHarness.StartAsync(cancellationToken: TestContext.Current.CancellationToken);
		FakeDevice device = harness.Fleet.Device("r1");
		device.Running.Add("hostname r1");
		device.OutputCut = static command => command == "show running-config";
		device.OnCommand = (_, _) => "hostname r1";
		ConfigChangeV2 change = OrchestrationTestData.NtpChange with { Verify = Verify(["ntp server 10\\.0\\.0\\.1"], timeout: TimeSpan.FromSeconds(30)) };

		// Act
		HarnessRun<ConfigPushResultV2> run = await PushAsync(harness, "r1", change);

		// Assert
		ConfigPushResultV2 result = run.Result;
		Assert.Equal(ConfigPushOutcome.RolledBack, result.Outcome);
		Assert.Equal(DeviceErrorCodes.UNSUPPORTED, result.ErrorCode);
		Assert.Contains("cut", result.Error, StringComparison.Ordinal);
		Assert.Equal(1, result.VerifyAttempts);
		Assert.True(result.RollbackAttempted);
		Assert.Equal(0, OrchestrationTestData.TimerCount(await harness.GetHistoryAsync(run.Instance)));
	}

	/// <summary>
	/// Verifies that an output that was cut never passes a verification that has forbidden patterns: none matched what is left, but one may lie beyond the
	/// cut, so the push fails closed (and, with no rollback commands, keeps the change flagged as applied) instead of ending as applied and saved.
	/// </summary>
	[Fact]
	public async Task Push_VerifyOutputCutWithForbidPatterns_NeverPasses()
	{
		// Arrange
		await using NetTillerOrchestrationHarness harness = await NetTillerOrchestrationHarness.StartAsync(cancellationToken: TestContext.Current.CancellationToken);
		FakeDevice device = harness.Fleet.Device("r1");
		device.OutputCut = static command => command == "show running-config";
		device.OnCommand = (_, _) => "ntp server 10.0.0.1";
		ConfigChangeV2 change = OrchestrationTestData.NtpChange with
		{
			RollbackCommands = null,
			Verify = Verify(["ntp server 10\\.0\\.0\\.1"], ["shutdown"]),
		};

		// Act
		HarnessRun<ConfigPushResultV2> run = await PushAsync(harness, "r1", change);

		// Assert
		Assert.Equal(ConfigPushOutcome.Failed, run.Result.Outcome);
		Assert.Equal(DeviceErrorCodes.UNSUPPORTED, run.Result.ErrorCode);
		Assert.True(run.Result.ChangeApplied);
		Assert.False(run.Result.Saved);
		Assert.Equal(0, device.Calls("Save"));
	}

	/// <summary>
	/// Verifies that a forbidden pattern that matches what is left of a cut output is not a definite mismatch either (a pattern that ends in a boundary matches
	/// where the text was cut, and a mismatch would roll a good change back): the check cannot be judged, and it is the same fault, with no re-check.
	/// </summary>
	[Fact]
	public async Task Push_VerifyOutputCutButAForbiddenPatternMatches_IsNotJudgedEither()
	{
		// Arrange
		await using NetTillerOrchestrationHarness harness = await NetTillerOrchestrationHarness.StartAsync(cancellationToken: TestContext.Current.CancellationToken);
		FakeDevice device = harness.Fleet.Device("r1");
		device.OutputCut = static command => command == "show running-config";
		device.OnCommand = (_, _) => "ntp server 10.0.0.1\nshutdown";
		ConfigChangeV2 change = OrchestrationTestData.NtpChange with
		{
			RollbackCommands = null,
			Verify = Verify(["ntp server 10\\.0\\.0\\.1"], ["shutdown"], TimeSpan.FromSeconds(30)),
		};

		// Act
		HarnessRun<ConfigPushResultV2> run = await PushAsync(harness, "r1", change);

		// Assert
		Assert.Equal(ConfigPushOutcome.Failed, run.Result.Outcome);
		Assert.Equal(DeviceErrorCodes.UNSUPPORTED, run.Result.ErrorCode);
		Assert.Equal(1, run.Result.VerifyAttempts);
		Assert.Equal(0, OrchestrationTestData.TimerCount(await harness.GetHistoryAsync(run.Instance)));
	}

	/// <summary>
	/// Verifies that a cut output does not pass a verification even when every expected pattern matched what is left and nothing is forbidden: the match can
	/// be an artifact of the cut, so the change is rolled back as unverified, never called applied.
	/// </summary>
	[Fact]
	public async Task Push_VerifyOutputCutButEveryExpectedPatternMatchesAndNothingIsForbidden_IsNotJudgedEither()
	{
		// Arrange
		await using NetTillerOrchestrationHarness harness = await NetTillerOrchestrationHarness.StartAsync(cancellationToken: TestContext.Current.CancellationToken);
		FakeDevice device = harness.Fleet.Device("r1");
		device.OutputCut = static command => command == "show running-config";
		device.OnCommand = (_, _) => "ntp server 10.0.0.1";
		ConfigChangeV2 change = OrchestrationTestData.NtpChange with { Verify = Verify(["ntp server 10\\.0\\.0\\.1"]), SaveMode = ConfigPushSaveMode.None };

		// Act
		HarnessRun<ConfigPushResultV2> run = await PushAsync(harness, "r1", change);

		// Assert
		Assert.Equal(ConfigPushOutcome.RolledBack, run.Result.Outcome);
		Assert.Equal(DeviceErrorCodes.UNSUPPORTED, run.Result.ErrorCode);
		Assert.False(run.Result.ChangeApplied);
	}

	/// <summary>
	/// Verifies the scenario of the finding through the whole orchestration: the device prints <c>ntp server 10.0.0.12</c>, the worker cuts it to <c>ntp server
	/// 10.0.0.1</c>, and the verification expects <c>ntp server 10.0.0.1$</c>. The pattern matches only because of the cut, so the push must not end as applied
	/// and saved.
	/// </summary>
	[Fact]
	public async Task Push_VerifyOutputCutWhereAnAnchoredExpectedPatternMatchesOnlyBecauseOfTheCut_DoesNotPassAndIsNotSaved()
	{
		// Arrange
		await using NetTillerOrchestrationHarness harness = await NetTillerOrchestrationHarness.StartAsync(cancellationToken: TestContext.Current.CancellationToken);
		FakeDevice device = harness.Fleet.Device("r1");
		device.OutputCut = static command => command == "show running-config";
		device.OnCommand = (_, _) => "ntp server 10.0.0.1";
		ConfigChangeV2 change = OrchestrationTestData.NtpChange with
		{
			RollbackCommands = null,
			Verify = Verify(["ntp server 10\\.0\\.0\\.1$"]),
		};

		// Act
		HarnessRun<ConfigPushResultV2> run = await PushAsync(harness, "r1", change);

		// Assert
		Assert.Equal(ConfigPushOutcome.Failed, run.Result.Outcome);
		Assert.Equal(DeviceErrorCodes.UNSUPPORTED, run.Result.ErrorCode);
		Assert.False(run.Result.Saved);
		Assert.Equal(0, device.Calls("Save"));
	}

	/// <summary>
	/// Verifies the mirror image: a forbidden pattern that ends in a word boundary matches the cut text only because of the cut, and must not be the definite
	/// mismatch that waits for the verification timeout and then rolls the change back as a verification failure.
	/// </summary>
	[Fact]
	public async Task Push_VerifyOutputCutWhereAForbiddenAnchoredPatternMatchesOnlyBecauseOfTheCut_IsNotAMismatch()
	{
		// Arrange
		await using NetTillerOrchestrationHarness harness = await NetTillerOrchestrationHarness.StartAsync(cancellationToken: TestContext.Current.CancellationToken);
		FakeDevice device = harness.Fleet.Device("r1");
		device.OutputCut = static command => command == "show running-config";
		device.OnCommand = (_, _) => "hostname r1\nntp server 10.0.0.1";
		ConfigChangeV2 change = OrchestrationTestData.NtpChange with
		{
			RollbackCommands = null,
			Verify = Verify(["hostname r1"], ["ntp server 10\\.0\\.0\\.1\\b"], TimeSpan.FromSeconds(30)),
		};

		// Act
		HarnessRun<ConfigPushResultV2> run = await PushAsync(harness, "r1", change);

		// Assert
		Assert.Equal(ConfigPushOutcome.Failed, run.Result.Outcome);
		Assert.Equal(DeviceErrorCodes.UNSUPPORTED, run.Result.ErrorCode);
		Assert.Equal(1, run.Result.VerifyAttempts);
		Assert.Equal(0, OrchestrationTestData.TimerCount(await harness.GetHistoryAsync(run.Instance)));
	}

	#endregion
}
