// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using DurableTask.Core.History;

using GoldBull.NetTiller.DTFx.Harness;

using static GoldBull.NetTiller.DTFx.NetTillerDTFxConstants;

namespace GoldBull.NetTiller.DTFx.Orchestrations;

/// <summary>
/// Runs the single-device orchestrations (wait until reachable, run commands, backup) on the real in-process engine
/// against fake activities. Every run's history is also replayed offline by the harness.
/// </summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class DeviceOrchestrationTests
{
	private static readonly TimeSpan _millis20 = TimeSpan.FromMilliseconds(20);
	private static readonly TimeSpan _millis50 = TimeSpan.FromMilliseconds(50);

	#region DeviceWaitUntilReachableOrchestration

	/// <summary>
	/// Verifies that a device that fails its first probes and then answers is reported connected, with one durable timer per wait.
	/// </summary>
	[Fact]
	public async Task WaitUntilReachable_DeviceComesUpAfterFailures_ReturnsConnectedAfterTimers()
	{
		// Arrange
		await using NetTillerOrchestrationHarness harness = await NetTillerOrchestrationHarness.StartAsync(cancellationToken: TestContext.Current.CancellationToken);
		harness.Fleet.Device("r1").OnProbe = index => index < 2
			? new DeviceProbeResultV2(false, "r1", 22, ErrorCode: DeviceErrorCodes.CONNECT_FAILED)
			: new DeviceProbeResultV2(true, "r1", 22);
		DeviceWaitInputV2 input = new(OrchestrationTestData.Target("r1")) { Timeout = TimeSpan.FromSeconds(30), Interval = _millis20, BackoffCoefficient = 1.0, MaxInterval = _millis50 };

		// Act
		HarnessRun<DeviceProbeResultV2> run = await harness.RunAsync<DeviceProbeResultV2>(ORCH_DEVICE_WAIT_NAME, ORCH_DEVICE_WAIT_VERSION, input, TestContext.Current.CancellationToken);

		// Assert
		Assert.True(run.Result.Connected);
		Assert.Equal(3, harness.Fleet.Device("r1").Calls("Probe"));
		Assert.Equal(2, OrchestrationTestData.TimerCount(await harness.GetHistoryAsync(run.Instance)));
	}

	/// <summary>
	/// Verifies that a non-retriable probe failure ends the wait at once, without a timer.
	/// </summary>
	[Fact]
	public async Task WaitUntilReachable_NonRetriableProbeResult_StopsWithoutWaiting()
	{
		// Arrange
		await using NetTillerOrchestrationHarness harness = await NetTillerOrchestrationHarness.StartAsync(cancellationToken: TestContext.Current.CancellationToken);
		harness.Fleet.Device("r1").OnProbe = _ => new DeviceProbeResultV2(false, "r1", 22, ErrorCode: DeviceErrorCodes.AUTH_FAILED);
		DeviceWaitInputV2 input = new(OrchestrationTestData.Target("r1")) { Timeout = TimeSpan.FromSeconds(30), Interval = _millis20 };

		// Act
		HarnessRun<DeviceProbeResultV2> run = await harness.RunAsync<DeviceProbeResultV2>(ORCH_DEVICE_WAIT_NAME, ORCH_DEVICE_WAIT_VERSION, input, TestContext.Current.CancellationToken);

		// Assert
		Assert.False(run.Result.Connected);
		Assert.Equal(DeviceErrorCodes.AUTH_FAILED, run.Result.ErrorCode);
		Assert.Equal(1, harness.Fleet.Device("r1").Calls("Probe"));
		Assert.Equal(0, OrchestrationTestData.TimerCount(await harness.GetHistoryAsync(run.Instance)));
	}

	/// <summary>
	/// Verifies that an activity failure with a non-retriable code is returned as a failed probe rather than thrown.
	/// </summary>
	[Fact]
	public async Task WaitUntilReachable_ActivityThrowsNonRetriable_ReturnsFailedProbe()
	{
		// Arrange
		await using NetTillerOrchestrationHarness harness = await NetTillerOrchestrationHarness.StartAsync(cancellationToken: TestContext.Current.CancellationToken);
		harness.Fleet.Device("r1").OnProbe = _ => throw NetTillerFailure.Create(DeviceErrorCodes.UNSUPPORTED, "Not supported.");
		DeviceWaitInputV2 input = new(OrchestrationTestData.Target("r1")) { Timeout = TimeSpan.FromSeconds(30), Interval = _millis20 };

		// Act
		HarnessRun<DeviceProbeResultV2> run = await harness.RunAsync<DeviceProbeResultV2>(ORCH_DEVICE_WAIT_NAME, ORCH_DEVICE_WAIT_VERSION, input, TestContext.Current.CancellationToken);

		// Assert
		Assert.Equal(OrchestrationStatus.Completed, run.State.OrchestrationStatus);
		Assert.False(run.Result.Connected);
		Assert.Equal(DeviceErrorCodes.UNSUPPORTED, run.Result.ErrorCode);
		Assert.Equal(1, harness.Fleet.Device("r1").Calls("Probe"));
	}

	/// <summary>
	/// Verifies that a device that never answers is probed repeatedly and then given up on at the deadline with the last error.
	/// </summary>
	[Fact]
	public async Task WaitUntilReachable_NeverReachable_GivesUpAtDeadline()
	{
		// Arrange
		await using NetTillerOrchestrationHarness harness = await NetTillerOrchestrationHarness.StartAsync(cancellationToken: TestContext.Current.CancellationToken);
		harness.Fleet.Device("r1").OnProbe = _ => throw NetTillerFailure.Create(DeviceErrorCodes.TIMEOUT, "The device did not answer.");
		TimeSpan deadline = TimeSpan.FromSeconds(2);
		DeviceWaitInputV2 input = new(OrchestrationTestData.Target("r1")) { Timeout = deadline, Interval = _millis50, BackoffCoefficient = 1.0, MaxInterval = _millis50 };

		// Act
		HarnessRun<DeviceProbeResultV2> run = await harness.RunAsync<DeviceProbeResultV2>(ORCH_DEVICE_WAIT_NAME, ORCH_DEVICE_WAIT_VERSION, input, TestContext.Current.CancellationToken);

		// Assert
		Assert.False(run.Result.Connected);
		Assert.Equal(DeviceErrorCodes.TIMEOUT, run.Result.ErrorCode);
		Assert.True(run.Result.Duration >= deadline, $"Waited only {run.Result.Duration}.");
		Assert.True(harness.Fleet.Device("r1").Calls("Probe") >= 2);
		Assert.True(OrchestrationTestData.TimerCount(await harness.GetHistoryAsync(run.Instance)) >= 1);
	}

	/// <summary>
	/// Verifies that a probe uses the credential domain named by the target's service key.
	/// </summary>
	[Fact]
	public async Task WaitUntilReachable_KeyedTarget_UsesCredentialDomainActivities()
	{
		// Arrange
		HarnessOptions options = new();
		options.Domains.Add("lab");
		await using NetTillerOrchestrationHarness harness = await NetTillerOrchestrationHarness.StartAsync(options, TestContext.Current.CancellationToken);
		DeviceWaitInputV2 input = new(OrchestrationTestData.Target("r1", serviceKey: "lab")) { Timeout = TimeSpan.FromSeconds(30) };

		// Act
		HarnessRun<DeviceProbeResultV2> run = await harness.RunAsync<DeviceProbeResultV2>(ORCH_DEVICE_WAIT_NAME, ORCH_DEVICE_WAIT_VERSION, input, TestContext.Current.CancellationToken);

		// Assert
		Assert.True(run.Result.Connected);
		Assert.Equal(["lab"], harness.Fleet.Log.Select(static call => call.Domain).Distinct());
	}

	/// <summary>
	/// Verifies that an input the orchestration cannot honor fails it with a clear message before anything is probed.
	/// </summary>
	[Fact]
	public async Task WaitUntilReachable_InvalidSchedule_FailsBeforeProbing()
	{
		// Arrange
		await using NetTillerOrchestrationHarness harness = await NetTillerOrchestrationHarness.StartAsync(cancellationToken: TestContext.Current.CancellationToken);
		DeviceWaitInputV2 input = new(OrchestrationTestData.Target("r1")) { Interval = TimeSpan.Zero };

		// Act
		HarnessRun<DeviceProbeResultV2> run = await harness.RunAsync<DeviceProbeResultV2>(ORCH_DEVICE_WAIT_NAME, ORCH_DEVICE_WAIT_VERSION, input, TestContext.Current.CancellationToken);

		// Assert
		Assert.Equal(OrchestrationStatus.Failed, run.State.OrchestrationStatus);
		Assert.Contains("polling intervals must be positive", run.State.Output, StringComparison.Ordinal);
		Assert.Empty(harness.Fleet.Log);
	}

	/// <summary>
	/// Verifies that a polling interval, a longest interval, or a timeout beyond the bound on a wait (366 days) fails the orchestration with a clear message
	/// before anything is probed: <c>CurrentUtcDateTime + delay</c> would overflow on the first failed probe, and again on every replay.
	/// </summary>
	/// <param name="setting">The setting that is out of bounds.</param>
	/// <param name="expectedMessage">The expected fragment of the message.</param>
	[Theory]
	[InlineData("interval", "polling intervals must not exceed 366 days")]
	[InlineData("maxInterval", "polling intervals must not exceed 366 days")]
	[InlineData("timeout", "timeout must not exceed 366 days")]
	public async Task WaitUntilReachable_TimingsBeyondTheBound_FailBeforeProbing(string setting, string expectedMessage)
	{
		// Arrange
		ArgumentNullException.ThrowIfNull(setting);
		await using NetTillerOrchestrationHarness harness = await NetTillerOrchestrationHarness.StartAsync(cancellationToken: TestContext.Current.CancellationToken);
		DeviceWaitInputV2 input = new(OrchestrationTestData.Target("r1"))
		{
			Interval = setting == "interval" ? TimeSpan.MaxValue : TimeSpan.FromSeconds(1),
			MaxInterval = setting == "maxInterval" ? TimeSpan.MaxValue : TimeSpan.FromSeconds(1),
			Timeout = setting == "timeout" ? TimeSpan.MaxValue : TimeSpan.FromSeconds(1),
		};

		// Act
		HarnessRun<DeviceProbeResultV2> run = await harness.RunAsync<DeviceProbeResultV2>(ORCH_DEVICE_WAIT_NAME, ORCH_DEVICE_WAIT_VERSION, input, TestContext.Current.CancellationToken);

		// Assert
		Assert.Equal(OrchestrationStatus.Failed, run.State.OrchestrationStatus);
		Assert.Contains(expectedMessage, run.State.Output, StringComparison.Ordinal);
		Assert.Empty(harness.Fleet.Log);
	}

	#endregion

	#region DeviceRunCommandsOrchestration

	/// <summary>
	/// Verifies the happy path: the batch runs once and its result is wrapped as a success.
	/// </summary>
	[Fact]
	public async Task RunCommands_HappyPath_ReturnsSucceededWithBatch()
	{
		// Arrange
		await using NetTillerOrchestrationHarness harness = await NetTillerOrchestrationHarness.StartAsync(cancellationToken: TestContext.Current.CancellationToken);
		harness.Fleet.Device("r1").Running.Add("hostname r1");
		DeviceRunInputV2 input = new(OrchestrationTestData.Target("r1"), new CommandRunSpecV2(["show running-config", "show version"]));

		// Act
		HarnessRun<DeviceRunResultV2> run = await harness.RunAsync<DeviceRunResultV2>(ORCH_DEVICE_RUN_NAME, ORCH_DEVICE_RUN_VERSION, input, TestContext.Current.CancellationToken);

		// Assert
		Assert.Equal(DeviceOutcome.Succeeded, run.Result.Outcome);
		Assert.Equal("r1", run.Result.DeviceName);
		Assert.Null(run.Result.ErrorCode);
		Assert.Equal(2, run.Result.Commands!.Results.Count);
		Assert.Equal("hostname r1", run.Result.Commands.Results[0].Output);
		Assert.Equal(1, harness.Fleet.Device("r1").Calls("Batch"));
	}

	/// <summary>
	/// Verifies that a device-level failure is returned as a value: the orchestration completes instead of faulting.
	/// </summary>
	[Fact]
	public async Task RunCommands_DeviceFailure_IsReturnedNotThrown()
	{
		// Arrange
		await using NetTillerOrchestrationHarness harness = await NetTillerOrchestrationHarness.StartAsync(cancellationToken: TestContext.Current.CancellationToken);
		harness.Fleet.Device("r1");
		DeviceRunInputV2 input = new(OrchestrationTestData.Target("r1"), OrchestrationTestData.ShowSpec) { Retry = OrchestrationTestData.FastRetry };
		harness.Fleet.Device("r1").OnCommand = (_, _) => throw NetTillerFailure.Create(DeviceErrorCodes.AUTH_FAILED, "Authentication was rejected.");

		// Act
		HarnessRun<DeviceRunResultV2> run = await harness.RunAsync<DeviceRunResultV2>(ORCH_DEVICE_RUN_NAME, ORCH_DEVICE_RUN_VERSION, input, TestContext.Current.CancellationToken);

		// Assert
		Assert.Equal(OrchestrationStatus.Completed, run.State.OrchestrationStatus);
		Assert.Equal(DeviceOutcome.Failed, run.Result.Outcome);
		Assert.Equal(DeviceErrorCodes.AUTH_FAILED, run.Result.ErrorCode);
		Assert.Contains("[NT:AuthFailed]", run.Result.Error, StringComparison.Ordinal);
		Assert.Null(run.Result.Commands);
	}

	/// <summary>
	/// Verifies that a non-retriable failure is attempted once, however generous the retry policy is.
	/// </summary>
	[Fact]
	public async Task RunCommands_NonRetriableCode_IsNotRetried()
	{
		// Arrange
		await using NetTillerOrchestrationHarness harness = await NetTillerOrchestrationHarness.StartAsync(cancellationToken: TestContext.Current.CancellationToken);
		harness.Fleet.Device("r1").OnCommand = (_, _) => throw NetTillerFailure.Create(DeviceErrorCodes.AUTH_FAILED, "Authentication was rejected.");
		DeviceRunInputV2 input = new(OrchestrationTestData.Target("r1"), OrchestrationTestData.ShowSpec) { Retry = OrchestrationTestData.FastRetry };

		// Act
		HarnessRun<DeviceRunResultV2> run = await harness.RunAsync<DeviceRunResultV2>(ORCH_DEVICE_RUN_NAME, ORCH_DEVICE_RUN_VERSION, input, TestContext.Current.CancellationToken);

		// Assert
		Assert.Equal(DeviceOutcome.Failed, run.Result.Outcome);
		Assert.Equal(1, harness.Fleet.Device("r1").Calls("Batch"));
		Assert.Equal(0, OrchestrationTestData.TimerCount(await harness.GetHistoryAsync(run.Instance)));
	}

	/// <summary>
	/// Verifies that a read that hit the worker's buffer limit is attempted once, however generous the retry policy is: the same command floods the same
	/// buffer again, and every attempt could buffer the limit once more.
	/// </summary>
	[Fact]
	public async Task RunCommands_OutputLimitExceeded_IsNotRetried()
	{
		// Arrange
		await using NetTillerOrchestrationHarness harness = await NetTillerOrchestrationHarness.StartAsync(cancellationToken: TestContext.Current.CancellationToken);
		harness.Fleet.Device("r1").OnCommand = (_, _) => throw NetTillerFailure.Create(DeviceErrorCodes.OUTPUT_LIMIT_EXCEEDED, "The device sent more than 16777216 characters while one read was in progress.");
		DeviceRunInputV2 input = new(OrchestrationTestData.Target("r1"), OrchestrationTestData.ShowSpec) { Retry = OrchestrationTestData.FastRetry };

		// Act
		HarnessRun<DeviceRunResultV2> run = await harness.RunAsync<DeviceRunResultV2>(ORCH_DEVICE_RUN_NAME, ORCH_DEVICE_RUN_VERSION, input, TestContext.Current.CancellationToken);

		// Assert
		Assert.Equal(DeviceOutcome.Failed, run.Result.Outcome);
		Assert.Equal(DeviceErrorCodes.OUTPUT_LIMIT_EXCEEDED, run.Result.ErrorCode);
		Assert.Equal(1, harness.Fleet.Device("r1").Calls("Batch"));
		Assert.Equal(0, OrchestrationTestData.TimerCount(await harness.GetHistoryAsync(run.Instance)));
	}

	/// <summary>
	/// Verifies that a retriable failure is retried after durable timers until the activity succeeds.
	/// </summary>
	[Fact]
	public async Task RunCommands_RetriableCode_IsRetriedUntilSuccess()
	{
		// Arrange
		await using NetTillerOrchestrationHarness harness = await NetTillerOrchestrationHarness.StartAsync(cancellationToken: TestContext.Current.CancellationToken);
		harness.Fleet.Device("r1").OnCommand = (index, _) => index < 2
			? throw NetTillerFailure.Create(DeviceErrorCodes.CONNECT_FAILED, "The connection failed.")
			: "ok";
		DeviceRunInputV2 input = new(OrchestrationTestData.Target("r1"), OrchestrationTestData.ShowSpec) { Retry = OrchestrationTestData.FastRetry };

		// Act
		HarnessRun<DeviceRunResultV2> run = await harness.RunAsync<DeviceRunResultV2>(ORCH_DEVICE_RUN_NAME, ORCH_DEVICE_RUN_VERSION, input, TestContext.Current.CancellationToken);

		// Assert
		Assert.Equal(DeviceOutcome.Succeeded, run.Result.Outcome);
		Assert.Equal(3, harness.Fleet.Device("r1").Calls("Batch"));
		Assert.Equal(2, OrchestrationTestData.TimerCount(await harness.GetHistoryAsync(run.Instance)));
	}

	/// <summary>
	/// Verifies that a retriable failure that never clears is retried up to the policy's attempts and then returned.
	/// </summary>
	[Fact]
	public async Task RunCommands_RetriableCodeNeverClears_ReturnsFailureAfterMaxAttempts()
	{
		// Arrange
		await using NetTillerOrchestrationHarness harness = await NetTillerOrchestrationHarness.StartAsync(cancellationToken: TestContext.Current.CancellationToken);
		harness.Fleet.Device("r1").OnCommand = (_, _) => throw NetTillerFailure.Create(DeviceErrorCodes.CONNECT_FAILED, "The connection failed.");
		DeviceRunInputV2 input = new(OrchestrationTestData.Target("r1"), OrchestrationTestData.ShowSpec) { Retry = OrchestrationTestData.FastRetry };

		// Act
		HarnessRun<DeviceRunResultV2> run = await harness.RunAsync<DeviceRunResultV2>(ORCH_DEVICE_RUN_NAME, ORCH_DEVICE_RUN_VERSION, input, TestContext.Current.CancellationToken);

		// Assert
		Assert.Equal(DeviceOutcome.Failed, run.Result.Outcome);
		Assert.Equal(DeviceErrorCodes.CONNECT_FAILED, run.Result.ErrorCode);
		Assert.Equal(3, harness.Fleet.Device("r1").Calls("Batch"));
	}

	/// <summary>
	/// Verifies that a policy of one attempt disables retries.
	/// </summary>
	[Fact]
	public async Task RunCommands_SingleAttemptPolicy_DoesNotRetry()
	{
		// Arrange
		await using NetTillerOrchestrationHarness harness = await NetTillerOrchestrationHarness.StartAsync(cancellationToken: TestContext.Current.CancellationToken);
		harness.Fleet.Device("r1").OnCommand = (_, _) => throw NetTillerFailure.Create(DeviceErrorCodes.CONNECT_FAILED, "The connection failed.");
		DeviceRunInputV2 input = new(OrchestrationTestData.Target("r1"), OrchestrationTestData.ShowSpec) { Retry = new DeviceRetryPolicyV2 { MaxAttempts = 1 } };

		// Act
		HarnessRun<DeviceRunResultV2> run = await harness.RunAsync<DeviceRunResultV2>(ORCH_DEVICE_RUN_NAME, ORCH_DEVICE_RUN_VERSION, input, TestContext.Current.CancellationToken);

		// Assert
		Assert.Equal(DeviceOutcome.Failed, run.Result.Outcome);
		Assert.Equal(1, harness.Fleet.Device("r1").Calls("Batch"));
	}

	/// <summary>
	/// Verifies that a command the device rejects (reported in the batch result) is a failure carrying that command's code.
	/// </summary>
	[Fact]
	public async Task RunCommands_CommandRejectedInBatch_ReportsItsCode()
	{
		// Arrange
		await using NetTillerOrchestrationHarness harness = await NetTillerOrchestrationHarness.StartAsync(cancellationToken: TestContext.Current.CancellationToken);
		harness.Fleet.Device("r1").CommandError = static command => command == "bad command" ? DeviceErrorCodes.COMMAND_REJECTED : null;
		DeviceRunInputV2 input = new(OrchestrationTestData.Target("r1"), new CommandRunSpecV2(["show version", "bad command", "show clock"]));

		// Act
		HarnessRun<DeviceRunResultV2> run = await harness.RunAsync<DeviceRunResultV2>(ORCH_DEVICE_RUN_NAME, ORCH_DEVICE_RUN_VERSION, input, TestContext.Current.CancellationToken);

		// Assert
		Assert.Equal(DeviceOutcome.Failed, run.Result.Outcome);
		Assert.Equal(DeviceErrorCodes.COMMAND_REJECTED, run.Result.ErrorCode);
		Assert.Equal(2, run.Result.Commands!.Results.Count);
		Assert.Equal(1, harness.Fleet.Device("r1").Calls("Batch"));
	}

	/// <summary>
	/// Verifies that a target's service key routes the activity to that credential domain's registration.
	/// </summary>
	[Fact]
	public async Task RunCommands_KeyedTarget_UsesCredentialDomainActivities()
	{
		// Arrange
		HarnessOptions options = new();
		options.Domains.Add("prod-core");
		await using NetTillerOrchestrationHarness harness = await NetTillerOrchestrationHarness.StartAsync(options, TestContext.Current.CancellationToken);
		DeviceRunInputV2 input = new(OrchestrationTestData.Target("r1", serviceKey: "prod-core"), OrchestrationTestData.ShowSpec);

		// Act
		HarnessRun<DeviceRunResultV2> run = await harness.RunAsync<DeviceRunResultV2>(ORCH_DEVICE_RUN_NAME, ORCH_DEVICE_RUN_VERSION, input, TestContext.Current.CancellationToken);

		// Assert
		Assert.Equal(DeviceOutcome.Succeeded, run.Result.Outcome);
		Assert.Equal(["prod-core"], harness.Fleet.Log.Select(static call => call.Domain).Distinct());
	}

	/// <summary>
	/// Verifies that an empty command list fails the orchestration with a clear message before any activity runs.
	/// </summary>
	[Fact]
	public async Task RunCommands_EmptyCommandList_FailsBeforeRunning()
	{
		// Arrange
		await using NetTillerOrchestrationHarness harness = await NetTillerOrchestrationHarness.StartAsync(cancellationToken: TestContext.Current.CancellationToken);
		DeviceRunInputV2 input = new(OrchestrationTestData.Target("r1"), new CommandRunSpecV2([]));

		// Act
		HarnessRun<DeviceRunResultV2> run = await harness.RunAsync<DeviceRunResultV2>(ORCH_DEVICE_RUN_NAME, ORCH_DEVICE_RUN_VERSION, input, TestContext.Current.CancellationToken);

		// Assert
		Assert.Equal(OrchestrationStatus.Failed, run.State.OrchestrationStatus);
		Assert.Contains("At least one line is required", run.State.Output, StringComparison.Ordinal);
		Assert.Empty(harness.Fleet.Log);
	}

	#endregion

	#region ConfigBackupOrchestration

	/// <summary>
	/// Verifies that the first backup (no previous hash) is reported as changed and carries the hash of the configuration.
	/// </summary>
	[Fact]
	public async Task Backup_FirstBackup_IsChangedAndCarriesHash()
	{
		// Arrange
		await using NetTillerOrchestrationHarness harness = await NetTillerOrchestrationHarness.StartAsync(cancellationToken: TestContext.Current.CancellationToken);
		harness.Fleet.Device("r1").Running.AddRange(["hostname r1", "ntp server 10.0.0.1"]);

		// Act
		HarnessRun<ConfigBackupResultV2> run = await harness.RunAsync<ConfigBackupResultV2>(ORCH_CONFIG_BACKUP_NAME, ORCH_CONFIG_BACKUP_VERSION, new ConfigBackupInputV2(OrchestrationTestData.Target("r1")), TestContext.Current.CancellationToken);

		// Assert
		Assert.Equal(DeviceOutcome.Succeeded, run.Result.Outcome);
		Assert.True(run.Result.Changed);
		Assert.Equal(64, run.Result.Sha256!.Length);
		Assert.Null(run.Result.PreviousSha256);
		ConfigBackupSnapshotV2 snapshot = Assert.Single(run.Result.Snapshots);
		Assert.Equal(DeviceConfigSource.Running, snapshot.Source);
		Assert.Null(snapshot.Text);
	}

	/// <summary>
	/// Verifies that a backup whose hash equals the previous one is reported unchanged, and one that differs as changed.
	/// </summary>
	[Fact]
	[SuppressMessage("Globalization", "CA1308:Normalize strings to uppercase", Justification = "The test deliberately supplies a lower-case hash to prove that the comparison ignores case.")]
	public async Task Backup_PreviousHash_DecidesChangedFlag()
	{
		// Arrange
		await using NetTillerOrchestrationHarness harness = await NetTillerOrchestrationHarness.StartAsync(cancellationToken: TestContext.Current.CancellationToken);
		harness.Fleet.Device("r1").Running.Add("hostname r1");
		ConfigBackupResultV2 first = (await harness.RunAsync<ConfigBackupResultV2>(ORCH_CONFIG_BACKUP_NAME, ORCH_CONFIG_BACKUP_VERSION, new ConfigBackupInputV2(OrchestrationTestData.Target("r1")), TestContext.Current.CancellationToken)).Result;

		// Act
		ConfigBackupResultV2 unchanged = (await harness.RunAsync<ConfigBackupResultV2>(ORCH_CONFIG_BACKUP_NAME, ORCH_CONFIG_BACKUP_VERSION, new ConfigBackupInputV2(OrchestrationTestData.Target("r1")) { PreviousSha256 = first.Sha256!.ToLower(CultureInfo.InvariantCulture) }, TestContext.Current.CancellationToken)).Result;
		harness.Fleet.Device("r1").Running.Add("ntp server 10.0.0.1");
		ConfigBackupResultV2 changed = (await harness.RunAsync<ConfigBackupResultV2>(ORCH_CONFIG_BACKUP_NAME, ORCH_CONFIG_BACKUP_VERSION, new ConfigBackupInputV2(OrchestrationTestData.Target("r1")) { PreviousSha256 = first.Sha256 }, TestContext.Current.CancellationToken)).Result;

		// Assert
		Assert.False(unchanged.Changed);
		Assert.Equal(first.Sha256, unchanged.Sha256);
		Assert.True(changed.Changed);
		Assert.NotEqual(first.Sha256, changed.Sha256);
	}

	/// <summary>
	/// Verifies that every requested source is read, in order, and that text is included only on request.
	/// </summary>
	[Fact]
	public async Task Backup_RunningAndStartup_ReadsBothAndHonorsIncludeText()
	{
		// Arrange
		await using NetTillerOrchestrationHarness harness = await NetTillerOrchestrationHarness.StartAsync(cancellationToken: TestContext.Current.CancellationToken);
		harness.Fleet.Device("r1").Running.AddRange(["hostname r1", "ntp server 10.0.0.1"]);
		harness.Fleet.Device("r1").Startup.Add("hostname r1");
		ConfigBackupInputV2 input = new(OrchestrationTestData.Target("r1")) { Sources = [DeviceConfigSource.Running, DeviceConfigSource.Startup], IncludeText = true };

		// Act
		HarnessRun<ConfigBackupResultV2> run = await harness.RunAsync<ConfigBackupResultV2>(ORCH_CONFIG_BACKUP_NAME, ORCH_CONFIG_BACKUP_VERSION, input, TestContext.Current.CancellationToken);

		// Assert
		Assert.Equal(2, run.Result.Snapshots.Count);
		Assert.Equal(run.Result.Snapshots[0].Sha256, run.Result.Sha256);
		Assert.NotEqual(run.Result.Snapshots[0].Sha256, run.Result.Snapshots[1].Sha256);
		Assert.Equal("hostname r1\nntp server 10.0.0.1", run.Result.Snapshots[0].Text);
		Assert.Equal(2, harness.Fleet.Device("r1").Calls("Get"));
	}

	/// <summary>
	/// Verifies that a failed read is returned as a failed backup carrying the code, after retrying transient errors.
	/// </summary>
	[Fact]
	public async Task Backup_ReadFails_ReturnsFailureAfterRetries()
	{
		// Arrange
		await using NetTillerOrchestrationHarness harness = await NetTillerOrchestrationHarness.StartAsync(cancellationToken: TestContext.Current.CancellationToken);
		harness.Fleet.Device("r1").OnGetConfig = (_, _) => throw NetTillerFailure.Create(DeviceErrorCodes.CONNECT_FAILED, "The connection failed.");
		ConfigBackupInputV2 input = new(OrchestrationTestData.Target("r1")) { Retry = OrchestrationTestData.FastRetry };

		// Act
		HarnessRun<ConfigBackupResultV2> run = await harness.RunAsync<ConfigBackupResultV2>(ORCH_CONFIG_BACKUP_NAME, ORCH_CONFIG_BACKUP_VERSION, input, TestContext.Current.CancellationToken);

		// Assert
		Assert.Equal(OrchestrationStatus.Completed, run.State.OrchestrationStatus);
		Assert.Equal(DeviceOutcome.Failed, run.Result.Outcome);
		Assert.Equal(DeviceErrorCodes.CONNECT_FAILED, run.Result.ErrorCode);
		Assert.Null(run.Result.Sha256);
		Assert.Equal(3, harness.Fleet.Device("r1").Calls("Get"));
	}

	#endregion
}
