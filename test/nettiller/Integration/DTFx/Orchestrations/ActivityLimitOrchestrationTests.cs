// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using GoldBull.NetTiller.DTFx;

namespace GoldBull.Integration.NetTiller.DTFx;

/// <summary>
/// The activity limit, on the real wire: a device that never answers is cut off at the limit of the activity (<c>Timeout</c>), and what happens next depends on
/// whether the run declared its command as reading.
/// </summary>
/// <remarks>
/// These tests wait for a wall-clock limit, and the limit spans the whole activity: the session slot, the connection, the SSH handshake, the login and the send. A
/// whole-project run starts one host per core of the machine at once, so the first attempt of a test can need longer than any short limit for that, and the retry then
/// sends the command, not the attempt the test counts. They therefore run in a collection of their own (<see cref="ActivityLimitCollectionDefinition"/>), which runs
/// after the parallel collections and never beside another one.
/// </remarks>
[Collection(ActivityLimitCollectionDefinition.NAME)]
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class ActivityLimitOrchestrationTests
{
	private const int TIMEOUT_MILLISECONDS = 180_000;

	// The activity limit of the tests that let it pass. Keep it above the time the first attempt needs to deliver the command (connect,
	// handshake, login, send: about 2 s on an idle machine) and below that time plus the read timeout of the test, or the error code is a
	// read timeout and not the activity's.
	private static readonly TimeSpan _activityLimit = TimeSpan.FromSeconds(6);

	// The work-item lock of the host. These tests stop no worker, so nothing here waits for a lock to run out, and a lock must not run out during a test, which lasts up to a
	// few minutes: the storage lets an activity's lock lapse at the same setting as the orchestration's. Only the restart tests need a short one.
	private static readonly TimeSpan _lockTimeout = TimeSpan.FromMinutes(10);

	/// <summary>
	/// Verifies the activity limit under the default retry policy: a device that echoes a command and never answers would hold the activity for the whole read timeout; the activity's own limit cuts it off first. The command was not declared
	/// as reading, so the run ends as <c>TimeoutAfterChange</c>, with the limit named in the message, and the device gets the command once although the default policy allows three attempts.
	/// (DTFx itself never cancels an activity, so this limit is the only protection.)
	/// </summary>
	[Fact(Timeout = TIMEOUT_MILLISECONDS)]
	public async Task RunCommands_WhenTheDeviceNeverAnswersAndTheActivityLimitPasses_DoesNotSendTheCommandAgain()
	{
		// Arrange
		CancellationToken testToken = TestContext.Current.CancellationToken;
		DtfxHostOptions options = new() { Domains = [DtfxDomain.Default], WorkItemLockTimeout = _lockTimeout, ConfigureActivities = static (_, activity) => activity.ActivityTimeout = _activityLimit };
		await using DtfxHost host = await DtfxHost.StartAsync(options, testToken);
		await using ScriptedSshServer device = await DeviceScenarios.For("cisco_ios").StartServerAsync(new ScriptedServerOptions { Stall = static line => line.StartsWith("show hang", StringComparison.Ordinal) }, cancellationToken: testToken);
		DeviceRunInputV2 input = new(DtfxOperations.Target(device, "cisco_ios"), new CommandRunSpecV2(["show hang"]) { ReadTimeout = TimeSpan.FromSeconds(8) });
		long start = Stopwatch.GetTimestamp();

		// Act
		DtfxRun<DeviceRunResultV2> run = await host.RunDeviceAsync(input, testToken);
		TimeSpan elapsed = Stopwatch.GetElapsedTime(start);

		// Assert
		Assert.Null(input.Retry);
		DeviceRunResultV2 result = run.Completed;
		Assert.Equal(DeviceOutcome.Failed, result.Outcome);
		Assert.Equal("TimeoutAfterChange", result.ErrorCode);
		Assert.Contains("exceeded its timeout", result.Error, StringComparison.Ordinal);
		Assert.Equal(1, run.History.Scheduled(DtfxOperations.SEND_BATCH));
		Assert.Equal(["show hang"], device.StalledLines);
		Assert.True(elapsed < TimeSpan.FromSeconds(60), $"The run took {elapsed.TotalSeconds:F1} s.");
	}

	/// <summary>
	/// Verifies the other side of the same limit: a run that declares its command as only reading keeps <c>Timeout</c>, so the activity is run again and the device gets the command again.
	/// </summary>
	[Fact(Timeout = TIMEOUT_MILLISECONDS)]
	public async Task RunCommands_DeclaredAsReading_WhenTheActivityLimitPasses_RunsTheActivityAgain()
	{
		// Arrange
		CancellationToken testToken = TestContext.Current.CancellationToken;
		DtfxHostOptions options = new() { Domains = [DtfxDomain.Default], WorkItemLockTimeout = _lockTimeout, ConfigureActivities = static (_, activity) => activity.ActivityTimeout = _activityLimit };
		await using DtfxHost host = await DtfxHost.StartAsync(options, testToken);
		await using ScriptedSshServer device = await DeviceScenarios.For("cisco_ios").StartServerAsync(new ScriptedServerOptions { Stall = static line => line.StartsWith("show hang", StringComparison.Ordinal) }, cancellationToken: testToken);
		DeviceRunInputV2 input = new(DtfxOperations.Target(device, "cisco_ios"), new CommandRunSpecV2(["show hang"]) { ReadTimeout = TimeSpan.FromSeconds(8), Intent = DeviceCommandIntent.ReadOnly }) { Retry = DtfxOperations.Retry(2) };

		// Act
		DtfxRun<DeviceRunResultV2> run = await host.RunDeviceAsync(input, testToken);

		// Assert
		Assert.Equal(DeviceErrorCodes.TIMEOUT, run.Completed.ErrorCode);
		Assert.Equal(2, run.History.Scheduled(DtfxOperations.SEND_BATCH));
		Assert.Equal(["show hang", "show hang"], device.StalledLines);
	}

	/// <summary>
	/// Verifies that the guard read of a push, which the orchestration declares as only reading, keeps the retriable code at the activity limit: it is made again, and no line of the change is sent.
	/// </summary>
	[Fact(Timeout = TIMEOUT_MILLISECONDS)]
	public async Task Push_WhenTheGuardReadPassesTheActivityLimit_ReadsAgainAndSendsNothing()
	{
		// Arrange
		CancellationToken testToken = TestContext.Current.CancellationToken;
		DtfxHostOptions options = new() { Domains = [DtfxDomain.Default], WorkItemLockTimeout = _lockTimeout, ConfigureActivities = static (_, activity) => activity.ActivityTimeout = _activityLimit };
		await using DtfxHost host = await DtfxHost.StartAsync(options, testToken);
		await using ScriptedSshServer device = await DeviceScenarios.For("cisco_ios").StartServerAsync(new ScriptedServerOptions { Stall = static line => line.StartsWith("show hang", StringComparison.Ordinal) }, cancellationToken: testToken);
		ConfigChangeV2 change = new(["ntp server 10.0.0.1"]) { Guard = new DeviceConfigGuardV2("show hang", SkipIfMatches: "never-matches"), CommitAfter = false, BackupBeforeChange = false, CaptureAfterChange = false, SaveMode = ConfigPushSaveMode.None };

		// Act
		DtfxRun<ConfigPushResultV2> run = await host.RunPushAsync(new ConfigPushInputV2(DtfxOperations.Target(device, "cisco_ios"), change) { Retry = DtfxOperations.Retry(2) }, testToken);

		// Assert
		Assert.Equal(ConfigPushOutcome.Failed, run.Completed.Outcome);
		Assert.Equal(DeviceErrorCodes.TIMEOUT, run.Completed.ErrorCode);
		Assert.Equal(2, run.History.Scheduled(DtfxOperations.SEND_COMMAND));
		Assert.Equal(0, run.History.Scheduled(DtfxOperations.SEND_CONFIG));
		Assert.Equal(["show hang", "show hang"], device.StalledLines);
	}

}
