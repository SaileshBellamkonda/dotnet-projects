// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Integration.NetTiller.Workflow;

/// <summary>
/// The retry semantics of the read-only steps on the real wire, read from the history (the count of <c>StepScheduled</c> events of the operation): failures the
/// taxonomy calls transient are retried by the durable retry policy, permanent ones are not.
/// </summary>
/// <param name="postgres">The PostgreSQL server that the host of each test runs on.</param>
[Collection(nameof(NetTillerWorkflowPostgreSqlCollection))]
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
[SuppressMessage("Maintainability", "CA1515:Consider making public types internal", Justification = "xUnit test class; must be public for test discovery.")]
public sealed class RetrySemanticsTests(NetTillerPostgreSqlFixture postgres) : IAsyncLifetime
{
	private const int TIMEOUT_MILLISECONDS = 180_000;

	private const string HANG_COMMAND = "show hang";

	private WorkflowIntegrationHost _host = null!;

	private WorkflowIntegrationHost Host => _host;

	public async ValueTask InitializeAsync() => _host = await postgres.StartHostAsync(cancellationToken: TestContext.Current.CancellationToken);

	public async ValueTask DisposeAsync() => await _host.DisposeAsync();

	private static ScriptedServerOptions OnlyAccount(string user, string password) => new() { Accounts = new Dictionary<string, string>(StringComparer.Ordinal) { [user] = password } };

	private static ScriptedServerOptions HangOn(string command) => new() { Stall = line => string.Equals(line.TrimEnd('\r', '\n'), command, StringComparison.Ordinal) };

	/// <summary>Runs a command against a target, allowing the given number of attempts, and returns the run.</summary>
	private Task<WorkflowRun<DeviceRunResultV2>> RunAsync(DeviceTargetV2 target, int attempts, CancellationToken testToken, TimeSpan? readTimeout = null, DeviceCommandOptions options = DeviceCommandOptions.None, string? errorPattern = null, string command = "show version", DeviceCommandIntent intent = DeviceCommandIntent.MayChange) =>
		Host.RunDeviceAsync(
			new DeviceRunInputV2(target, new CommandRunSpecV2([command]) { ReadTimeout = readTimeout, Options = options, ErrorPattern = errorPattern, Intent = intent }) { Retry = WorkflowOperations.Retry(attempts) },
			testToken);

	#region Retried

	/// <summary>
	/// Verifies that a refused connection (<c>ConnectFailed</c>) is run twice when the policy allows two attempts, with a durable timer between the attempts, and that a device that never finishes a command of the caller is not run again
	/// (<c>TimeoutAfterChange</c>): the command was sent and was not declared as reading, so it may have changed the device. The workflow reports the failure.
	/// </summary>
	[Fact(Timeout = TIMEOUT_MILLISECONDS)]
	public async Task Retry_OnConnectFailed_RunsTheStepAgainAndATimeoutAfterACommandDoesNot()
	{
		// Arrange
		await using ScriptedSshServer hanging = await DeviceScenarios.For("cisco_ios").StartServerAsync(HangOn(HANG_COMMAND), cancellationToken: TestContext.Current.CancellationToken);
		DeviceTargetV2 refused = WorkflowOperations.Target(ClosedPorts.Reserve(), "cisco_ios", "refused");
		DeviceTargetV2 timesOut = WorkflowOperations.Target(hanging, "cisco_ios", "times-out");

		CancellationToken testToken = TestContext.Current.CancellationToken;

		// Act
		WorkflowRun<DeviceRunResultV2>[] runs = await Task.WhenAll(
			RunAsync(refused, attempts: 2, testToken),
			RunAsync(timesOut, attempts: 2, testToken, readTimeout: TimeSpan.FromSeconds(2), command: HANG_COMMAND));

		// Assert
		WorkflowRun<DeviceRunResultV2> connectRun = runs[0];
		Assert.Equal(DeviceErrorCodes.CONNECT_FAILED, connectRun.Completed.ErrorCode);
		Assert.Equal(2, connectRun.History.Scheduled(WorkflowOperations.SEND_BATCH));
		Assert.Equal(2, connectRun.History.FailedCount());
		Assert.True(connectRun.History.TimerCreatedCount() >= 1, "The wait between attempts is a durable timer.");

		WorkflowRun<DeviceRunResultV2> timeoutRun = runs[1];
		Assert.Equal(DeviceErrorCodes.TIMEOUT_AFTER_CHANGE, timeoutRun.Completed.ErrorCode);
		Assert.Equal(1, timeoutRun.History.Scheduled(WorkflowOperations.SEND_BATCH));
		Assert.Equal(1, timeoutRun.History.FailedCount());
		Assert.Equal(1, hanging.AcceptedSessions);
	}

	/// <summary>
	/// Verifies the other side of the same failure: a command that never finishes and that the run declares as only reading keeps the retriable code (<c>Timeout</c>), so the retry policy runs the step again
	/// and the device gets the command again, on a session of its own. The workflow reports the failure when no attempt succeeds.
	/// </summary>
	[Fact(Timeout = TIMEOUT_MILLISECONDS)]
	public async Task Retry_OnATimeoutAfterADeclaredRead_RunsTheStepAgain()
	{
		// Arrange
		await using ScriptedSshServer hanging = await DeviceScenarios.For("cisco_ios").StartServerAsync(HangOn(HANG_COMMAND), cancellationToken: TestContext.Current.CancellationToken);
		DeviceTargetV2 timesOut = WorkflowOperations.Target(hanging, "cisco_ios", "times-out-reading");

		// Act
		WorkflowRun<DeviceRunResultV2> run = await RunAsync(timesOut, attempts: 2, TestContext.Current.CancellationToken, readTimeout: TimeSpan.FromSeconds(2), command: HANG_COMMAND, intent: DeviceCommandIntent.ReadOnly);

		// Assert
		Assert.Equal(DeviceErrorCodes.TIMEOUT, run.Completed.ErrorCode);
		Assert.Equal(2, run.History.Scheduled(WorkflowOperations.SEND_BATCH));
		Assert.Equal(2, run.History.FailedCount());
		Assert.Equal(2, hanging.AcceptedSessions);
		Assert.Equal(["show hang", "show hang"], hanging.StalledLines);
	}

	#endregion

	#region Not retried

	/// <summary>
	/// Verifies that the permanent failures are not retried although the policy allows three attempts, because retrying them cannot help and some (a wrong password) would
	/// lock the account: a refused login (<c>AuthFailed</c>), a host key that does not match the pin (<c>HostKeyRejected</c>), a source the driver does not have
	/// (<c>Unsupported</c>), a command output that matches the error pattern (<c>CommandRejected</c>) and a command with no template (<c>TemplateNotFound</c>). Each is scheduled exactly once.
	/// </summary>
	[Fact(Timeout = TIMEOUT_MILLISECONDS)]
	public async Task Retry_OnPermanentFailures_RunsTheStepExactlyOnce()
	{
		// Arrange
		DeviceScenario ios = DeviceScenarios.For("cisco_ios");
		await using ScriptedSshServer refusesLogin = await ios.StartServerAsync(OnlyAccount("somebody-else", "another-password"), cancellationToken: TestContext.Current.CancellationToken);
		await using ScriptedSshServer wrongPin = await ios.StartServerAsync(cancellationToken: TestContext.Current.CancellationToken);
		await using ScriptedSshServer rejects = await ios.StartServerAsync(customize: device => device.Outputs["show bogus"] = ["% Invalid input detected at '^' marker."], cancellationToken: TestContext.Current.CancellationToken);
		await using ScriptedSshServer noTemplate = await ios.StartServerAsync(customize: device => device.Outputs["show something-no-template-has"] = ["some output"], cancellationToken: TestContext.Current.CancellationToken);
		await using ScriptedSshServer xr = await ScriptedSshServer.StartAsync(SimulatedDevices.CommitModel("cisco_xr", new ConfigStore()), cancellationToken: TestContext.Current.CancellationToken);
		CancellationToken testToken = TestContext.Current.CancellationToken;

		// Act
		Task<WorkflowRun<DeviceRunResultV2>> authFailedTask = RunAsync(WorkflowOperations.Target(refusesLogin, "cisco_ios"), attempts: 3, testToken);
		Task<WorkflowRun<DeviceRunResultV2>> hostKeyRejectedTask = RunAsync(WorkflowOperations.Target(wrongPin, "cisco_ios", serviceKey: WorkflowDomain.BAD_PIN), attempts: 3, testToken);
		Task<WorkflowRun<DeviceRunResultV2>> commandRejectedTask = RunAsync(WorkflowOperations.Target(rejects, "cisco_ios"), attempts: 3, testToken, options: DeviceCommandOptions.OnErrorRaiseException, errorPattern: "Invalid input", command: "show bogus");
		Task<WorkflowRun<DeviceRunResultV2>> templateNotFoundTask = RunAsync(WorkflowOperations.Target(noTemplate, "cisco_ios"), attempts: 3, testToken, options: DeviceCommandOptions.ParseOutput | DeviceCommandOptions.OnErrorRaiseException, command: "show something-no-template-has");
		Task<WorkflowRun<ConfigBackupResultV2>> unsupportedTask = Host.RunBackupAsync(new ConfigBackupInputV2(WorkflowOperations.Target(xr, "cisco_xr")) { Sources = [DeviceConfigSource.Startup], Retry = WorkflowOperations.Retry(3) }, testToken);
		await Task.WhenAll(authFailedTask, hostKeyRejectedTask, commandRejectedTask, templateNotFoundTask, unsupportedTask);
		WorkflowRun<DeviceRunResultV2> authFailed = await authFailedTask;
		WorkflowRun<DeviceRunResultV2> hostKeyRejected = await hostKeyRejectedTask;
		WorkflowRun<DeviceRunResultV2> commandRejected = await commandRejectedTask;
		WorkflowRun<DeviceRunResultV2> templateNotFound = await templateNotFoundTask;
		WorkflowRun<ConfigBackupResultV2> unsupported = await unsupportedTask;

		// Assert
		Assert.Equal(DeviceErrorCodes.AUTH_FAILED, authFailed.Completed.ErrorCode);
		Assert.Equal(1, authFailed.History.Scheduled(WorkflowOperations.SEND_BATCH));

		Assert.Equal(DeviceErrorCodes.HOST_KEY_REJECTED, hostKeyRejected.Completed.ErrorCode);
		Assert.Equal(1, hostKeyRejected.History.Scheduled(WorkflowOperations.SEND_BATCH));

		Assert.Equal(DeviceErrorCodes.COMMAND_REJECTED, commandRejected.Completed.ErrorCode);
		Assert.Equal(1, commandRejected.History.Scheduled(WorkflowOperations.SEND_BATCH));

		Assert.Equal(DeviceErrorCodes.TEMPLATE_NOT_FOUND, templateNotFound.Completed.ErrorCode);
		Assert.Equal(1, templateNotFound.History.Scheduled(WorkflowOperations.SEND_BATCH));

		Assert.Equal(DeviceErrorCodes.UNSUPPORTED, unsupported.Completed.ErrorCode);
		Assert.Equal(1, unsupported.History.Scheduled(WorkflowOperations.GET_CONFIG));

		// Every failed step is in the history once, and one login attempt reached the device that refuses it (the lockout risk of a retry).
		Assert.Equal(1, authFailed.History.FailedCount());
		Assert.Equal(1, refusesLogin.AcceptedSessions);
	}

	/// <summary>
	/// Verifies the retry class of a parse that fails once the command ran, by the same count, with a policy that allows three attempts: a command that was not declared as reading ends as <c>ParseFailedAfterChange</c> and the device gets it once, because it may have
	/// changed the device; a declared read ends as <c>ParseFailed</c> and the step is run again until the attempts are used up. The workflow reports the failure.
	/// </summary>
	[Fact(Timeout = TIMEOUT_MILLISECONDS)]
	public async Task Retry_OnAParseFailureAfterTheCommandRan_RunsOnlyADeclaredReadAgain()
	{
		// Arrange: a command that has a template, answered with a line that no rule of the template takes.
		DeviceScenario ios = DeviceScenarios.For("cisco_ios");
		await using ScriptedSshServer changes = await ios.StartServerAsync(customize: static device => device.Outputs["show clock"] = ["nothing that a clock template reads"], cancellationToken: TestContext.Current.CancellationToken);
		await using ScriptedSshServer reads = await ios.StartServerAsync(customize: static device => device.Outputs["show clock"] = ["nothing that a clock template reads"], cancellationToken: TestContext.Current.CancellationToken);
		const DeviceCommandOptions PARSE_AND_RAISE = DeviceCommandOptions.ParseOutput | DeviceCommandOptions.OnErrorRaiseException;
		CancellationToken testToken = TestContext.Current.CancellationToken;

		// Act
		Task<WorkflowRun<DeviceRunResultV2>> changeTask = RunAsync(WorkflowOperations.Target(changes, "cisco_ios", "unreadable-change"), attempts: 3, testToken, options: PARSE_AND_RAISE, command: "show clock");
		Task<WorkflowRun<DeviceRunResultV2>> readTask = RunAsync(WorkflowOperations.Target(reads, "cisco_ios", "unreadable-read"), attempts: 3, testToken, options: PARSE_AND_RAISE, command: "show clock", intent: DeviceCommandIntent.ReadOnly);
		await Task.WhenAll(changeTask, readTask);
		WorkflowRun<DeviceRunResultV2> change = await changeTask;
		WorkflowRun<DeviceRunResultV2> read = await readTask;

		// Assert
		Assert.Equal("ParseFailedAfterChange", change.Completed.ErrorCode);
		Assert.Equal(1, change.History.Scheduled(WorkflowOperations.SEND_BATCH));
		Assert.Equal(1, changes.AcceptedSessions);

		Assert.Equal(DeviceErrorCodes.PARSE_FAILED, read.Completed.ErrorCode);
		Assert.Equal(3, read.History.Scheduled(WorkflowOperations.SEND_BATCH));
		Assert.Equal(3, reads.AcceptedSessions);
	}

	/// <summary>
	/// Verifies, by the same count on the change path, that a configuration the guard refuses (<c>ConfigRejected</c>) is one step and no more: a push is not retried at all,
	/// because sending a change twice is not safe, and the refusal is reported as the outcome.
	/// </summary>
	[Fact(Timeout = TIMEOUT_MILLISECONDS)]
	public async Task Retry_OnAConfigurationTheGuardRefuses_SendsTheChangeAtMostOnce()
	{
		// Arrange
		ConfigStore store = new();
		await using ScriptedSshServer junos = await ScriptedSshServer.StartAsync(SimulatedDevices.CommitModel("juniper_junos", store), cancellationToken: TestContext.Current.CancellationToken);
		ConfigChangeV2 change = new(SimulatedDevices.ChangeLines("juniper_junos", "nt-it-guard")) { CommitAfter = false, BackupBeforeChange = false, CaptureAfterChange = false, SaveMode = ConfigPushSaveMode.None };

		// Act
		WorkflowRun<ConfigPushResultV2> run = await Host.RunPushAsync(new ConfigPushInputV2(WorkflowOperations.Target(junos, "juniper_junos"), change) { Retry = WorkflowOperations.Retry(3) }, TestContext.Current.CancellationToken);

		// Assert
		ConfigPushResultV2 result = run.Completed;
		Assert.Equal(ConfigPushOutcome.Failed, result.Outcome);
		Assert.Equal(DeviceErrorCodes.CONFIG_REJECTED, result.ErrorCode);
		Assert.Equal(1, run.History.Scheduled(WorkflowOperations.SEND_CONFIG));
		Assert.Equal(0, junos.AcceptedSessions);
	}

	#endregion
}
