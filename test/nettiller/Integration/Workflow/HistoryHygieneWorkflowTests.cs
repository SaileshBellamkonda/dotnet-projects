// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Integration.NetTiller.Workflow;

/// <summary>
/// What every kind of run leaves behind in workflow storage and in the worker's logs: no credential of the worker (passwords, enable secrets, private-key material)
/// anywhere, and no event or history beyond a bound. The workload covers successes and each kind of failure, the change path, the configuration snapshot and a fleet, and the
/// scan covers every instance of it, child workflows included.
/// </summary>
/// <param name="postgres">The PostgreSQL fixture of the assembly, injected by xUnit.</param>
[Collection(nameof(NetTillerWorkflowPostgreSqlCollection))]
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
[SuppressMessage("Maintainability", "CA1515:Consider making public types internal", Justification = "xUnit test class; must be public for test discovery.")]
public sealed class HistoryHygieneWorkflowTests(NetTillerPostgreSqlFixture postgres) : IAsyncLifetime
{
	private const int TIMEOUT_MILLISECONDS = 180_000;

	private static readonly string[] _configSecrets = ["hunter2pass", "$1$vK3d$Qm4zTb8LcWn2PdYe6RjXa1", "S3cretComm"];

	private WorkflowIntegrationHost _host = null!;

	private WorkflowIntegrationHost Host => _host;

	/// <inheritdoc/>
	public async ValueTask InitializeAsync() => _host = await postgres.StartHostAsync(cancellationToken: TestContext.Current.CancellationToken);

	/// <inheritdoc/>
	public async ValueTask DisposeAsync() => await _host.DisposeAsync();

	private static ScriptedServerOptions OnlyAccount(string user, string password) => new() { Accounts = new Dictionary<string, string>(StringComparer.Ordinal) { [user] = password } };

	/// <summary>
	/// Verifies the secrecy invariant over a workload: after a successful run, a refused login, a wrong host-key pin, a refused connection, a snapshot of a configuration full of
	/// secrets, a push and a fleet, no history event, input, output or status of any instance (and no line the worker logged) contains a configured password, the enable secret, a private-key
	/// marker or a secret of the device's configuration. The scan is proven able to find them by scanning a text that holds them.
	/// </summary>
	[Fact(Timeout = TIMEOUT_MILLISECONDS)]
	public async Task Workload_OfEveryKind_LeavesNoCredentialInAnyHistoryOutputStatusOrLog()
	{
		// Arrange
		CancellationToken testToken = TestContext.Current.CancellationToken;
		DeviceScenario ios = DeviceScenarios.For("cisco_ios");
		ConfigStore linuxStore = new();
		await using ScriptedSshServer healthy = await ScriptedSshServer.StartAsync(SimulatedDevices.Ios(new ConfigStore()), cancellationToken: testToken);
		await using ScriptedSshServer refusesLogin = await ios.StartServerAsync(OnlyAccount("somebody-else", "another-password"), cancellationToken: testToken);
		await using ScriptedSshServer wrongPin = await ios.StartServerAsync(cancellationToken: testToken);
		await using ScriptedSshServer linux = await ScriptedSshServer.StartAsync(SimulatedDevices.Linux(linuxStore), cancellationToken: testToken);
		await using ScriptedSshServer labDevice = await ios.StartServerAsync(OnlyAccount(ScriptedCredentials.LAB_USER, ScriptedCredentials.LAB_PASSWORD), cancellationToken: testToken);
		string[] scanned = [.. Host.Secrets, .. _configSecrets];

		// The scan itself: a text with each secret must be reported, or "clean" would prove nothing.
		Assert.Equal(scanned.Length, SecretScan.Find(string.Join(' ', scanned), scanned).Count);
		Assert.Contains(Host.Secrets, static secret => secret == ScriptedCredentials.PASSWORD);
		Assert.Contains(Host.Secrets, static secret => secret == ScriptedCredentials.SECRET);
		Assert.Contains(Host.Secrets, static secret => secret == ScriptedCredentials.LAB_PASSWORD);

		// Act
		List<string> instanceIds = [];
		async Task<WorkflowRun<TResult>> Track<TResult>(Task<WorkflowRun<TResult>> run)
		{
			WorkflowRun<TResult> finished = await run;
			instanceIds.Add(finished.InstanceId);
			return finished;
		}

		DeviceRunInputV2 Run(DeviceTargetV2 target, int attempts = 1) => new(target, new CommandRunSpecV2(["show version"])) { Retry = WorkflowOperations.Retry(attempts) };

		_ = await Track(Host.RunDeviceAsync(Run(WorkflowOperations.Target(healthy, "cisco_ios")), testToken));
		_ = await Track(Host.RunDeviceAsync(Run(WorkflowOperations.Target(refusesLogin, "cisco_ios"), attempts: 2), testToken));
		_ = await Track(Host.RunDeviceAsync(Run(WorkflowOperations.Target(wrongPin, "cisco_ios", serviceKey: WorkflowDomain.BAD_PIN)), testToken));
		_ = await Track(Host.RunDeviceAsync(Run(WorkflowOperations.Target(ClosedPorts.Reserve(), "cisco_ios", "closed"), attempts: 2), testToken));
		_ = await Track(Host.RunDeviceAsync(Run(WorkflowOperations.Target(labDevice, "cisco_ios", serviceKey: WorkflowDomain.LAB)), testToken));
		_ = await Track(Host.RunBackupAsync(new ConfigBackupInputV2(WorkflowOperations.Target(healthy, "cisco_ios")) { IncludeText = true, Retry = WorkflowOperations.Retry(1) }, testToken));
		_ = await Track(Host.RunPushAsync(
			new ConfigPushInputV2(
				WorkflowOperations.Target(linux, "linux"),
				new ConfigChangeV2([$"echo 'hygiene=1' >> {SimulatedDevices.LINUX_CONFIG_PATH}"]) { SaveMode = ConfigPushSaveMode.None, ErrorPattern = "command not found" })
			{
				Retry = WorkflowOperations.Retry(1),
			},
			testToken));
		_ = await Track(Host.RunFleetAsync(new FleetRunInputV2([WorkflowOperations.Target(healthy, "cisco_ios", "a"), WorkflowOperations.Target(refusesLogin, "cisco_ios", "b")], new CommandRunSpecV2(["show version"])) { IncludeOutputs = true, Retry = WorkflowOperations.Retry(1) }, testToken));

		// Assert
		int events = 0;
		int largest = 0;
		foreach (string id in instanceIds)
		{
			foreach ((WorkflowSnapshot state, WorkflowHistory history) in await Host.GetTreeAsync(id, testToken))
			{
				for (int index = 0; index < history.EventJsons.Count; index++)
				{
					string json = history.EventJsons[index];
					events++;
					largest = Math.Max(largest, json.Length);
					SecretScan.AssertClean($"an event ({history.Events[index].EventType}) of {state.Instance.InstanceId}", json, scanned);
				}

				SecretScan.AssertClean($"the input of {state.Instance.InstanceId}", state.Input, scanned);
				SecretScan.AssertClean($"the output of {state.Instance.InstanceId}", state.Output, scanned);
				SecretScan.AssertClean($"the status of {state.Instance.InstanceId}", state.CustomStatus, scanned);
				Assert.True(history.Json.Length < 2_000_000, $"The history of {state.Instance.InstanceId} has {history.Json.Length} characters.");
			}
		}

		SecretScan.AssertClean("the worker log", Host.Logs.Text(), scanned);
		Assert.True(events > 20, "The scan should have covered the histories of the whole workload.");
		Assert.True(largest < 100_000, $"The largest event of the workload has {largest} characters.");
	}

	/// <summary>
	/// Verifies that the request DTOs of the steps cannot carry a credential, on the wire: the step input recorded in the history of a run is exactly the host, port and
	/// device type of the target and the request itself, with no user name, password or secret member.
	/// </summary>
	[Fact(Timeout = TIMEOUT_MILLISECONDS)]
	public async Task StepInputs_InTheHistory_CarryTheTargetAndTheRequestButNoCredentialMember()
	{
		// Arrange
		await using ScriptedSshServer device = await DeviceScenarios.For("cisco_ios").StartServerAsync(cancellationToken: TestContext.Current.CancellationToken);

		// Act
		WorkflowRun<DeviceRunResultV2> run = await Host.RunDeviceAsync(new DeviceRunInputV2(WorkflowOperations.Target(device, "cisco_ios"), new CommandRunSpecV2(["show version"])) { Retry = WorkflowOperations.Retry(1) }, TestContext.Current.CancellationToken);

		// Assert
		string input = Assert.Single(run.History.Events.OfType<StepScheduledRecord>()).Input!;
		Assert.Contains("\"connection\"", input, StringComparison.Ordinal);
		Assert.Contains("127.0.0.1", input, StringComparison.Ordinal);
		foreach (string member in (string[])["password", "secret", "username", "credential", "privateKey"])
		{
			Assert.DoesNotContain(member, input, StringComparison.OrdinalIgnoreCase);
		}
	}
}
