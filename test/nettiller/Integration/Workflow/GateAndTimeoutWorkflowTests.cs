// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Integration.NetTiller.Workflow;

/// <summary>
/// The limits that protect a device and a worker, on the real wire: the per-device session gate (two workflows on one device run one after the other, and a slot that
/// stays taken becomes <c>DeviceBusy</c>), the step timeout (<c>Timeout</c>), and the request-override policy of a single-device domain.
/// </summary>
/// <param name="postgres">The database server of the hosts that the tests start.</param>
[Collection(nameof(NetTillerWorkflowPostgreSqlCollection))]
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
[SuppressMessage("Maintainability", "CA1515:Consider making public types internal", Justification = "xUnit test class; must be public for test discovery.")]
public sealed class GateAndTimeoutWorkflowTests(NetTillerPostgreSqlFixture postgres) : IAsyncLifetime
{
	private const int TIMEOUT_MILLISECONDS = 180_000;

	private const string HOLD = "show hold";

	private static readonly TimeSpan _soon = TimeSpan.FromSeconds(60);

	// The limit of a step counts from its start, so it also pays for the SSH login and the preparation of the session, about a second on an idle machine and several in a busy test run. It has to leave room for that: these tests need the command to reach the
	// device before the limit passes. The read timeout is longer still, so that the limit of the step is what ends the wait.
	private static readonly TimeSpan _stepLimit = TimeSpan.FromSeconds(10);

	private static readonly TimeSpan _readLimit = TimeSpan.FromSeconds(30);

	private WorkflowIntegrationHost _host = null!;

	private WorkflowIntegrationHost Host => _host;

	public async ValueTask InitializeAsync() => _host = await postgres.StartHostAsync(cancellationToken: TestContext.Current.CancellationToken);

	public async ValueTask DisposeAsync() => await _host.DisposeAsync();

	private static DeviceRunInputV2 Input(DeviceTargetV2 target, string command, int attempts, TimeSpan? readTimeout = null) =>
		new(target, new CommandRunSpecV2([command]) { ReadTimeout = readTimeout }) { Retry = WorkflowOperations.Retry(attempts) };

	#region Gate

	/// <summary>
	/// Verifies that two workflows on the same device do not overlap: while the first holds the device's only session slot (its command has not finished), the second
	/// step is waiting for the slot and no second SSH connection reaches the device; once the first is released, the second connects and both succeed.
	/// </summary>
	[Fact(Timeout = TIMEOUT_MILLISECONDS)]
	public async Task RunCommands_TwoWorkflowsOnOneDevice_RunOneAfterTheOther()
	{
		// Arrange
		CancellationToken testToken = TestContext.Current.CancellationToken;
		using HoldLatch latch = new(HOLD);
		await using ScriptedSshServer device = await DeviceScenarios.For("cisco_ios").StartServerAsync(latch.ServerOptions, customize: scripted => scripted.Outputs[HOLD] = ["held output"], cancellationToken: testToken);
		DeviceTargetV2 target = WorkflowOperations.Target(device, "cisco_ios");

		try
		{
			// Act
			WorkflowInstanceId first = await Host.StartWorkflowAsync(NetTillerWorkflowConstants.WORKFLOW_DEVICE_RUN_NAME, NetTillerWorkflowConstants.WORKFLOW_DEVICE_RUN_VERSION, Input(target, HOLD, attempts: 1, readTimeout: TimeSpan.FromSeconds(20)), cancellationToken: testToken);
			await WorkflowIntegrationHost.UntilAsync(() => Task.FromResult(latch.Entered), _soon, "the device to receive the held command", testToken);
			WorkflowInstanceId second = await Host.StartWorkflowAsync(NetTillerWorkflowConstants.WORKFLOW_DEVICE_RUN_NAME, NetTillerWorkflowConstants.WORKFLOW_DEVICE_RUN_VERSION, Input(target, "show version", attempts: 1), cancellationToken: testToken);
			await WorkflowIntegrationHost.UntilAsync(
				async () => (await Host.GetTreeAsync(second.InstanceId, testToken)).Any(static node => node.History.Scheduled(WorkflowOperations.SEND_BATCH) > 0),
				_soon,
				"the second workflow to schedule its step",
				testToken);

			// The second step is running by now and waits for the slot; no second connection may reach the device while the first holds it.
			await WorkflowIntegrationHost.HoldsAsync(() => device.AcceptedSessions == 1, TimeSpan.FromSeconds(1), "only the first session is open while it holds the slot", testToken);
			int sessionsWhileHeld = device.AcceptedSessions;
			latch.Release();

			WorkflowRun<DeviceRunResultV2> firstRun = await Host.WaitAsync<DeviceRunResultV2>(first, WorkflowIntegrationHost.WorkflowDeadline, testToken);
			WorkflowRun<DeviceRunResultV2> secondRun = await Host.WaitAsync<DeviceRunResultV2>(second, WorkflowIntegrationHost.WorkflowDeadline, testToken);

			// Assert
			Assert.Equal(1, sessionsWhileHeld);
			Assert.Equal(DeviceOutcome.Succeeded, firstRun.Completed.Outcome);
			Assert.Equal(DeviceOutcome.Succeeded, secondRun.Completed.Outcome);
			Assert.Contains("held output", Assert.Single(firstRun.Completed.Commands!.Results).Output, StringComparison.Ordinal);
			Assert.Equal(2, device.AcceptedSessions);
		}
		finally
		{
			latch.Release();
		}
	}

	/// <summary>
	/// Verifies that a slot that stays taken longer than the acquire timeout is <c>DeviceBusy</c> on the wire, and that the code is a retriable one: the second workflow is
	/// scheduled twice when its policy allows two attempts, and each attempt fails on the gate without ever opening a connection of its own.
	/// </summary>
	[Fact(Timeout = TIMEOUT_MILLISECONDS)]
	public async Task RunCommands_WhenTheSlotStaysTakenPastTheAcquireTimeout_FailsDeviceBusyAndIsRetried()
	{
		// Arrange
		CancellationToken testToken = TestContext.Current.CancellationToken;
		WorkflowHostOptions options = new() { Domains = [WorkflowDomain.Default], ConfigureCore = static (_, core) => core.SessionAcquireTimeout = TimeSpan.FromSeconds(1) };
		await using WorkflowIntegrationHost host = await postgres.StartHostAsync(options, testToken);
		using HoldLatch latch = new(HOLD);
		await using ScriptedSshServer device = await DeviceScenarios.For("cisco_ios").StartServerAsync(latch.ServerOptions, cancellationToken: testToken);
		DeviceTargetV2 target = WorkflowOperations.Target(device, "cisco_ios");

		try
		{
			// Act
			WorkflowInstanceId first = await host.StartWorkflowAsync(NetTillerWorkflowConstants.WORKFLOW_DEVICE_RUN_NAME, NetTillerWorkflowConstants.WORKFLOW_DEVICE_RUN_VERSION, Input(target, HOLD, attempts: 1, readTimeout: TimeSpan.FromSeconds(20)), cancellationToken: testToken);
			await WorkflowIntegrationHost.UntilAsync(() => Task.FromResult(latch.Entered), _soon, "the device to receive the held command", testToken);
			WorkflowRun<DeviceRunResultV2> second = await host.RunDeviceAsync(Input(target, "show version", attempts: 2), testToken);
			latch.Release();
			WorkflowRun<DeviceRunResultV2> firstRun = await host.WaitAsync<DeviceRunResultV2>(first, WorkflowIntegrationHost.WorkflowDeadline, testToken);

			// Assert
			Assert.Equal(DeviceErrorCodes.DEVICE_BUSY, second.Completed.ErrorCode);
			Assert.Equal(2, second.History.Scheduled(WorkflowOperations.SEND_BATCH));
			Assert.Equal(2, second.History.FailedCount());
			Assert.Single(device.Devices);

			// The first workflow is not the subject of this test: it only has to end (its command was released and it either finished or ran into its own read timeout).
			Assert.True(firstRun.Snapshot.Status == WorkflowStatus.Completed);
		}
		finally
		{
			latch.Release();
		}
	}

	#endregion

	#region Timeout

	/// <summary>
	/// Verifies the step limit under the default retry policy: a device that echoes a command and never answers would hold the step for the whole read timeout; the step's own limit cuts it off first. The command was not declared
	/// as reading, so the run ends as <c>TimeoutAfterChange</c>, with the limit named in the message, and the device gets the command once although the default policy allows three attempts.
	/// (The engine's own dispatcher token only observes a lost lease or a worker shutdown, neither of which happens here, so this test proves the step's own internal deadline, not cooperative cancellation from the engine.)
	/// </summary>
	[Fact(Timeout = TIMEOUT_MILLISECONDS)]
	public async Task RunCommands_WhenTheDeviceNeverAnswersAndTheStepLimitPasses_DoesNotSendTheCommandAgain()
	{
		// Arrange
		CancellationToken testToken = TestContext.Current.CancellationToken;
		WorkflowHostOptions options = new() { Domains = [WorkflowDomain.Default], ConfigureSteps = static (_, step) => step.StepTimeout = _stepLimit };
		await using WorkflowIntegrationHost host = await postgres.StartHostAsync(options, testToken);
		await using ScriptedSshServer device = await DeviceScenarios.For("cisco_ios").StartServerAsync(new ScriptedServerOptions { Stall = static line => line.StartsWith("show hang", StringComparison.Ordinal) }, cancellationToken: testToken);
		DeviceRunInputV2 input = new(WorkflowOperations.Target(device, "cisco_ios"), new CommandRunSpecV2(["show hang"]) { ReadTimeout = _readLimit });
		long start = Stopwatch.GetTimestamp();

		// Act
		WorkflowRun<DeviceRunResultV2> run = await host.RunDeviceAsync(input, testToken);
		TimeSpan elapsed = Stopwatch.GetElapsedTime(start);

		// Assert
		Assert.Null(input.Retry);
		DeviceRunResultV2 result = run.Completed;
		Assert.Equal(DeviceOutcome.Failed, result.Outcome);
		Assert.Equal("TimeoutAfterChange", result.ErrorCode);
		Assert.Contains("exceeded its timeout", result.Error, StringComparison.Ordinal);
		Assert.Equal(1, run.History.Scheduled(WorkflowOperations.SEND_BATCH));
		Assert.Equal(["show hang"], device.StalledLines);
		Assert.True(elapsed < TimeSpan.FromSeconds(60), $"The run took {elapsed.TotalSeconds:F1} s.");
	}

	/// <summary>
	/// Verifies the other side of the same limit: a run that declares its command as only reading keeps <c>Timeout</c>, so the step is run again and the device gets the command again.
	/// </summary>
	[Fact(Timeout = TIMEOUT_MILLISECONDS)]
	public async Task RunCommands_DeclaredAsReading_WhenTheStepLimitPasses_RunsTheStepAgain()
	{
		// Arrange
		CancellationToken testToken = TestContext.Current.CancellationToken;
		WorkflowHostOptions options = new() { Domains = [WorkflowDomain.Default], ConfigureSteps = static (_, step) => step.StepTimeout = _stepLimit };
		await using WorkflowIntegrationHost host = await postgres.StartHostAsync(options, testToken);
		await using ScriptedSshServer device = await DeviceScenarios.For("cisco_ios").StartServerAsync(new ScriptedServerOptions { Stall = static line => line.StartsWith("show hang", StringComparison.Ordinal) }, cancellationToken: testToken);
		DeviceRunInputV2 input = new(WorkflowOperations.Target(device, "cisco_ios"), new CommandRunSpecV2(["show hang"]) { ReadTimeout = _readLimit, Intent = DeviceCommandIntent.ReadOnly }) { Retry = WorkflowOperations.Retry(2) };

		// Act
		WorkflowRun<DeviceRunResultV2> run = await host.RunDeviceAsync(input, testToken);

		// Assert
		Assert.Equal(DeviceErrorCodes.TIMEOUT, run.Completed.ErrorCode);
		Assert.Equal(2, run.History.Scheduled(WorkflowOperations.SEND_BATCH));
		Assert.Equal(["show hang", "show hang"], device.StalledLines);
	}

	/// <summary>
	/// Verifies that the guard read of a push, which the workflow declares as only reading, keeps the retriable code at the step limit: it is made again, and no line of the change is sent.
	/// </summary>
	[Fact(Timeout = TIMEOUT_MILLISECONDS)]
	public async Task Push_WhenTheGuardReadPassesTheStepLimit_ReadsAgainAndSendsNothing()
	{
		// Arrange
		CancellationToken testToken = TestContext.Current.CancellationToken;
		WorkflowHostOptions options = new() { Domains = [WorkflowDomain.Default], ConfigureSteps = static (_, step) => step.StepTimeout = _stepLimit };
		await using WorkflowIntegrationHost host = await postgres.StartHostAsync(options, testToken);
		await using ScriptedSshServer device = await DeviceScenarios.For("cisco_ios").StartServerAsync(new ScriptedServerOptions { Stall = static line => line.StartsWith("show hang", StringComparison.Ordinal) }, cancellationToken: testToken);
		ConfigChangeV2 change = new(["ntp server 10.0.0.1"]) { Guard = new DeviceConfigGuardV2("show hang", SkipIfMatches: "never-matches"), CommitAfter = false, BackupBeforeChange = false, CaptureAfterChange = false, SaveMode = ConfigPushSaveMode.None };

		// Act
		WorkflowRun<ConfigPushResultV2> run = await host.RunPushAsync(new ConfigPushInputV2(WorkflowOperations.Target(device, "cisco_ios"), change) { Retry = WorkflowOperations.Retry(2) }, testToken);

		// Assert
		Assert.Equal(ConfigPushOutcome.Failed, run.Completed.Outcome);
		Assert.Equal(DeviceErrorCodes.TIMEOUT, run.Completed.ErrorCode);
		Assert.Equal(2, run.History.Scheduled(WorkflowOperations.SEND_COMMAND));
		Assert.Equal(0, run.History.Scheduled(WorkflowOperations.SEND_CONFIG));
		Assert.Equal(["show hang", "show hang"], device.StalledLines);
	}

	#endregion

	#region Request override

	/// <summary>
	/// Verifies a single-device domain with request overrides switched off: the workflow always sends the host, port and device type of its target, and because they equal
	/// the domain's configured ones that is not an override, so the run works; a target that names another port is refused as <c>Unsupported</c> and is not retried.
	/// </summary>
	[Fact(Timeout = TIMEOUT_MILLISECONDS)]
	public async Task RunCommands_WithRequestOverridesOffOnASingleDeviceDomain_RunsTheConfiguredDeviceAndRefusesAnother()
	{
		// Arrange
		CancellationToken testToken = TestContext.Current.CancellationToken;
		await using ScriptedSshServer device = await DeviceScenarios.For("cisco_ios").StartServerAsync(cancellationToken: testToken);
		await using ScriptedSshServer other = await DeviceScenarios.For("cisco_ios").StartServerAsync(cancellationToken: testToken);
		WorkflowHostOptions options = new()
		{
			Domains = [WorkflowDomain.Default],
			ConfigureCore = (_, core) =>
			{
				core.Host = ScriptedSshServer.Host;
				core.Port = device.Port;
				core.DeviceType = "cisco_ios";
			},
			ConfigureSteps = static (_, step) => step.AllowRequestConnectionOverride = false,
		};
		await using WorkflowIntegrationHost host = await postgres.StartHostAsync(options, testToken);

		// Act
		WorkflowRun<DeviceRunResultV2> configured = await host.RunDeviceAsync(Input(WorkflowOperations.Target(device, "cisco_ios"), "show version", attempts: 1), testToken);
		WorkflowRun<DeviceRunResultV2> another = await host.RunDeviceAsync(Input(WorkflowOperations.Target(other, "cisco_ios"), "show version", attempts: 3), testToken);

		// Assert
		Assert.Equal(DeviceOutcome.Succeeded, configured.Completed.Outcome);
		Assert.Equal(DeviceOutcome.Failed, another.Completed.Outcome);
		Assert.Equal(DeviceErrorCodes.UNSUPPORTED, another.Completed.ErrorCode);
		Assert.Equal(1, another.History.Scheduled(WorkflowOperations.SEND_BATCH));
		Assert.Equal(0, other.AcceptedSessions);
	}

	#endregion
}
