// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using GoldBull.NetTiller.Workflow.Harness;

using static GoldBull.NetTiller.Workflow.NetTillerWorkflowConstants;

namespace GoldBull.NetTiller.Workflow.Workflows;

/// <summary>
/// Verifies what a workflow does when a regular expression of the driver or of the prompt runs out of match time on a read (<see cref="DeviceErrorCodes.PATTERN_TIMEOUT"/>): a read that belongs to the product (the guard
/// check and the verification of a push) is repeated within its existing bound and never counts as a success, and a command list of the caller is not run again.
/// </summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class PushPatternTimeoutWorkflowTests
{
	private const string CONVERGED = "ntp server 10.0.0.1";

	private static readonly DeviceConfigGuardV2 _ntpGuard = new("show running-config", SkipIfMatches: "ntp server 10\\.0\\.0\\.1");

	private static Task<HarnessRun<ConfigPushResultV2>> PushAsync(NetTillerWorkflowHarness harness, ConfigChangeV2 change)
		=> harness.RunAsync<ConfigPushResultV2>(WORKFLOW_CONFIG_PUSH_NAME, WORKFLOW_CONFIG_PUSH_VERSION, new ConfigPushInputV2(NetTillerWorkflowTestData.Target("r1"), change) { Retry = NetTillerWorkflowTestData.FastRetry }, TestContext.Current.CancellationToken);

	private static string PatternTimedOut() => throw NetTillerFailure.Create(DeviceErrorCodes.PATTERN_TIMEOUT, "Regular expression evaluation timed out.");

	private static string ReadIncomplete() => throw NetTillerFailure.Create(DeviceErrorCodes.READ_INCOMPLETE, "The output stopped at the pager.");

	/// <summary>
	/// Verifies that a verification read whose pattern ran out of match time once is repeated, so that a good change is applied and saved and never rolled back.
	/// </summary>
	/// <returns>A task that completes when the test has run.</returns>
	[Fact]
	public async Task Push_VerifyPatternTimesOutOnce_ChecksAgainAndApplies()
	{
		// Arrange
		NetTillerWorkflowHarness harness = NetTillerWorkflowHarness.Start();
		FakeDevice device = harness.Fleet.Device("r1");
		device.OnCommand = (index, _) => index == 0 ? PatternTimedOut() : CONVERGED;

		// Act
		HarnessRun<ConfigPushResultV2> run = await PushAsync(harness, NetTillerWorkflowTestData.NtpChange);

		// Assert
		Assert.Equal(ConfigPushOutcome.Applied, run.Result.Outcome);
		Assert.True(run.Result.Saved);
		Assert.False(run.Result.RollbackAttempted);
		Assert.Equal(2, device.Calls("Batch"));
		Assert.Equal(1, device.Calls("Send"));
	}

	/// <summary>
	/// Verifies that the verification loop also repeats a check whose read failed on a pattern at every attempt of the step, until a later check matches.
	/// </summary>
	/// <returns>A task that completes when the test has run.</returns>
	[Fact]
	public async Task Push_VerifyPatternTimesOutBeyondTheRepeatsOfARead_ReChecksUntilItMatches()
	{
		// Arrange
		NetTillerWorkflowHarness harness = NetTillerWorkflowHarness.Start();
		FakeDevice device = harness.Fleet.Device("r1");
		device.OnCommand = (index, _) => index < NetTillerWorkflowTestData.FastRetry.MaxAttempts ? PatternTimedOut() : CONVERGED;

		// Act
		HarnessRun<ConfigPushResultV2> run = await PushAsync(harness, NetTillerWorkflowTestData.NtpChange);

		// Assert
		Assert.Equal(ConfigPushOutcome.Applied, run.Result.Outcome);
		Assert.False(run.Result.RollbackAttempted);
		Assert.Equal(2, run.Result.VerifyAttempts);
		Assert.Equal(1, device.Calls("Send"));
	}

	/// <summary>
	/// Verifies that a verification without a window to re-check in still reads again after a pattern of its read ran out of match time once.
	/// </summary>
	/// <returns>A task that completes when the test has run.</returns>
	[Fact]
	public async Task Push_VerifyWithoutAWindow_WhenAPatternTimesOutOnce_ReadsAgainAndApplies()
	{
		// Arrange
		NetTillerWorkflowHarness harness = NetTillerWorkflowHarness.Start();
		FakeDevice device = harness.Fleet.Device("r1");
		device.OnCommand = (index, _) => index == 0 ? PatternTimedOut() : CONVERGED;
		ConfigChangeV2 change = NetTillerWorkflowTestData.NtpChange with { Verify = NetTillerWorkflowTestData.NtpVerify with { Timeout = TimeSpan.Zero } };

		// Act
		HarnessRun<ConfigPushResultV2> run = await PushAsync(harness, change);

		// Assert
		Assert.Equal(ConfigPushOutcome.Applied, run.Result.Outcome);
		Assert.Equal(1, run.Result.VerifyAttempts);
		Assert.Equal(2, device.Calls("Batch"));
		Assert.False(run.Result.RollbackAttempted);
	}

	/// <summary>
	/// Verifies that the repeats of a read are bounded by the attempts of the retry policy.
	/// </summary>
	/// <returns>A task that completes when the test has run.</returns>
	[Fact]
	public async Task Push_VerifyWithoutAWindow_WhenThePatternAlwaysTimesOut_ReadsTheAttemptsOfThePolicyAndRollsBack()
	{
		// Arrange
		NetTillerWorkflowHarness harness = NetTillerWorkflowHarness.Start();
		FakeDevice device = harness.Fleet.Device("r1");
		device.OnCommand = (_, _) => PatternTimedOut();
		ConfigChangeV2 change = NetTillerWorkflowTestData.NtpChange with { Verify = NetTillerWorkflowTestData.NtpVerify with { Timeout = TimeSpan.Zero } };

		// Act
		HarnessRun<ConfigPushResultV2> run = await PushAsync(harness, change);

		// Assert
		Assert.Equal(ConfigPushOutcome.RolledBack, run.Result.Outcome);
		Assert.Equal(DeviceErrorCodes.PATTERN_TIMEOUT, run.Result.ErrorCode);
		Assert.Equal(NetTillerWorkflowTestData.FastRetry.MaxAttempts, device.Calls("Batch"));
	}

	/// <summary>
	/// Verifies that a verification read that comes back incomplete once, which only reads, is made again and the push is applied.
	/// </summary>
	/// <returns>A task that completes when the test has run.</returns>
	[Fact]
	public async Task Push_VerifyReadIsIncompleteOnce_ChecksAgainAndApplies()
	{
		// Arrange
		NetTillerWorkflowHarness harness = NetTillerWorkflowHarness.Start();
		FakeDevice device = harness.Fleet.Device("r1");
		device.OnCommand = (index, _) => index == 0 ? ReadIncomplete() : CONVERGED;

		// Act
		HarnessRun<ConfigPushResultV2> run = await PushAsync(harness, NetTillerWorkflowTestData.NtpChange with { Verify = NetTillerWorkflowTestData.NtpVerify with { Timeout = TimeSpan.Zero } });

		// Assert
		Assert.Equal(ConfigPushOutcome.Applied, run.Result.Outcome);
		Assert.Equal(2, device.Calls("Batch"));
		Assert.False(run.Result.RollbackAttempted);
	}

	/// <summary>
	/// Verifies that a verification whose read never gets past the pattern is checked until its window ends and is never taken for a pass: the change is rolled back and not saved.
	/// </summary>
	/// <returns>A task that completes when the test has run.</returns>
	[Fact]
	public async Task Push_VerifyPatternAlwaysTimesOut_RollsBackAndNeverApplies()
	{
		// Arrange
		NetTillerWorkflowHarness harness = NetTillerWorkflowHarness.Start();
		FakeDevice device = harness.Fleet.Device("r1");
		device.OnCommand = (_, _) => PatternTimedOut();
		ConfigChangeV2 change = NetTillerWorkflowTestData.NtpChange with { Verify = NetTillerWorkflowTestData.NtpVerify with { Timeout = TimeSpan.FromMilliseconds(300) } };

		// Act
		HarnessRun<ConfigPushResultV2> run = await PushAsync(harness, change);

		// Assert
		Assert.Equal(ConfigPushOutcome.RolledBack, run.Result.Outcome);
		Assert.Equal(DeviceErrorCodes.PATTERN_TIMEOUT, run.Result.ErrorCode);
		Assert.False(run.Result.Saved);
		Assert.True(run.Result.VerifyAttempts >= 2);
		Assert.Equal(0, device.Calls("Save"));
		Assert.Equal(2, device.Calls("Send"));
	}

	/// <summary>
	/// Verifies that the verification read of a push does not repeat a failure that no repeat can fix: a refused login ends the checking at once.
	/// </summary>
	/// <returns>A task that completes when the test has run.</returns>
	[Fact]
	public async Task Push_VerifyReadFailsToAuthenticate_IsNotRepeated()
	{
		// Arrange
		NetTillerWorkflowHarness harness = NetTillerWorkflowHarness.Start();
		FakeDevice device = harness.Fleet.Device("r1");
		device.OnCommand = (_, _) => throw NetTillerFailure.Create(DeviceErrorCodes.AUTH_FAILED, "Authentication was rejected.");

		// Act
		HarnessRun<ConfigPushResultV2> run = await PushAsync(harness, NetTillerWorkflowTestData.NtpChange);

		// Assert
		Assert.Equal(ConfigPushOutcome.RolledBack, run.Result.Outcome);
		Assert.Equal(DeviceErrorCodes.AUTH_FAILED, run.Result.ErrorCode);
		Assert.Equal(1, device.Calls("Batch"));
	}

	/// <summary>
	/// Verifies that the guard check of a push is repeated after a pattern of its read ran out of match time.
	/// </summary>
	/// <returns>A task that completes when the test has run.</returns>
	[Fact]
	public async Task Push_GuardPatternTimesOutOnce_IsRetried()
	{
		// Arrange
		NetTillerWorkflowHarness harness = NetTillerWorkflowHarness.Start();
		FakeDevice device = harness.Fleet.Device("r1");
		int guardReads = 0;
		device.OnCommand = (_, _) => ++guardReads == 1 ? PatternTimedOut() : CONVERGED;
		ConfigChangeV2 change = NetTillerWorkflowTestData.NtpChange with { Guard = _ntpGuard };

		// Act
		HarnessRun<ConfigPushResultV2> run = await PushAsync(harness, change);

		// Assert
		Assert.Equal(ConfigPushOutcome.AlreadyApplied, run.Result.Outcome);
		Assert.Equal(2, device.Calls("Command"));
		Assert.Equal(0, device.Calls("Send"));
	}

	/// <summary>
	/// Verifies that the reads that belong to the product, the guard check and the verification of a push, are declared as reads, so that their failures stay ones that can be repeated.
	/// </summary>
	/// <returns>A task that completes when the test has run.</returns>
	[Fact]
	public async Task Push_ItsOwnReads_AreDeclaredAsReads()
	{
		// Arrange
		NetTillerWorkflowHarness harness = NetTillerWorkflowHarness.Start();
		FakeDevice device = harness.Fleet.Device("r1");
		int reads = 0;
		device.OnCommand = (_, _) => ++reads == 1 ? "no ntp" : CONVERGED;
		ConfigChangeV2 change = NetTillerWorkflowTestData.NtpChange with { Guard = _ntpGuard };

		// Act
		HarnessRun<ConfigPushResultV2> run = await PushAsync(harness, change);

		// Assert
		Assert.Equal(ConfigPushOutcome.Applied, run.Result.Outcome);
		Assert.Equal([DeviceCommandIntent.ReadOnly, DeviceCommandIntent.ReadOnly], device.CommandIntents);
	}

	/// <summary>
	/// Verifies that a verification read that reports a failure after a change, as an input persisted without the read intent does, is read again: the check only reads.
	/// </summary>
	/// <param name="code">The code of the failure.</param>
	/// <returns>A task that completes when the test has run.</returns>
	[Theory]
	[InlineData(DeviceErrorCodes.TIMEOUT_AFTER_CHANGE)]
	[InlineData(DeviceErrorCodes.CONNECTION_LOST_AFTER_CHANGE)]
	[InlineData(DeviceErrorCodes.PROMPT_LOST_AFTER_CHANGE)]
	[InlineData("ParseFailedAfterChange")]
	[InlineData("UnknownAfterChange")]
	public async Task Push_VerifyReportsAFailureAfterAChangeOnce_ChecksAgainAndApplies(string code)
	{
		// Arrange
		NetTillerWorkflowHarness harness = NetTillerWorkflowHarness.Start();
		FakeDevice device = harness.Fleet.Device("r1");
		device.OnCommand = (index, _) => index == 0 ? throw NetTillerFailure.Create(code, "The read failed.") : CONVERGED;
		ConfigChangeV2 change = NetTillerWorkflowTestData.NtpChange with { Verify = NetTillerWorkflowTestData.NtpVerify with { Timeout = TimeSpan.Zero } };

		// Act
		HarnessRun<ConfigPushResultV2> run = await PushAsync(harness, change);

		// Assert
		Assert.Equal(ConfigPushOutcome.Applied, run.Result.Outcome);
		Assert.Equal(2, device.Calls("Batch"));
		Assert.False(run.Result.RollbackAttempted);
	}

	/// <summary>
	/// Verifies that a verification whose read always reports a failure after a change is checked until its window ends, and is rolled back and never taken for a pass.
	/// </summary>
	/// <returns>A task that completes when the test has run.</returns>
	[Fact]
	public async Task Push_VerifyAlwaysTimesOutAfterAChange_RollsBackAtTheEndOfTheWindow()
	{
		// Arrange
		NetTillerWorkflowHarness harness = NetTillerWorkflowHarness.Start();
		FakeDevice device = harness.Fleet.Device("r1");
		device.OnCommand = (_, _) => throw NetTillerFailure.Create(DeviceErrorCodes.TIMEOUT_AFTER_CHANGE, "The read timed out.");
		// A window of seconds, so that a loaded machine still gets to check more than once before the push decides.
		ConfigChangeV2 change = NetTillerWorkflowTestData.NtpChange with { Verify = NetTillerWorkflowTestData.NtpVerify with { Timeout = TimeSpan.FromSeconds(3) } };

		// Act
		HarnessRun<ConfigPushResultV2> run = await PushAsync(harness, change);

		// Assert
		Assert.Equal(ConfigPushOutcome.RolledBack, run.Result.Outcome);
		Assert.Equal(DeviceErrorCodes.TIMEOUT_AFTER_CHANGE, run.Result.ErrorCode);
		Assert.True(run.Result.VerifyAttempts >= 2);
		Assert.Equal(0, device.Calls("Save"));
	}

	/// <summary>
	/// Verifies that a command list of the caller is not run again after a pattern timeout: the commands are free-form and may have changed the device.
	/// </summary>
	/// <returns>A task that completes when the test has run.</returns>
	[Fact]
	public async Task RunCommands_WhenACommandPatternTimesOut_IsNotRetried()
	{
		// Arrange
		NetTillerWorkflowHarness harness = NetTillerWorkflowHarness.Start();
		FakeDevice device = harness.Fleet.Device("r1");
		device.OnCommand = (_, _) => PatternTimedOut();
		DeviceRunInputV2 input = new(NetTillerWorkflowTestData.Target("r1"), NetTillerWorkflowTestData.ShowSpec) { Retry = NetTillerWorkflowTestData.FastRetry };

		// Act
		HarnessRun<DeviceRunResultV2> run = await harness.RunAsync<DeviceRunResultV2>(WORKFLOW_DEVICE_RUN_NAME, WORKFLOW_DEVICE_RUN_VERSION, input, TestContext.Current.CancellationToken);

		// Assert
		Assert.Equal(DeviceOutcome.Failed, run.Result.Outcome);
		Assert.Equal(DeviceErrorCodes.PATTERN_TIMEOUT, run.Result.ErrorCode);
		Assert.Equal(1, device.Calls("Batch"));
		Assert.Equal([DeviceCommandIntent.MayChange], device.CommandIntents);
	}
}
