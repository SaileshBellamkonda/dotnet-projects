// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Integration.NetTiller.Workflow;

/// <summary>
/// <c>NetTiller/Device/RunCommands</c>, over the whole stack: the workflow, the real steps, the real Core client, real SSH, and a scripted
/// Cisco IOS device (or one of every other driver).
/// </summary>
/// <param name="postgres">The PostgreSQL fixture of the assembly, injected by xUnit.</param>
[Collection(nameof(NetTillerWorkflowPostgreSqlCollection))]
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
[SuppressMessage("Maintainability", "CA1515:Consider making public types internal", Justification = "xUnit test class; must be public for test discovery.")]
public sealed class DeviceRunWorkflowTests(NetTillerPostgreSqlFixture postgres) : IAsyncLifetime
{
	private const int TIMEOUT_MILLISECONDS = 180_000;

	private WorkflowIntegrationHost _host = null!;

	private WorkflowIntegrationHost Host => _host;

	/// <inheritdoc/>
	public async ValueTask InitializeAsync() => _host = await postgres.StartHostAsync(cancellationToken: TestContext.Current.CancellationToken);

	/// <inheritdoc/>
	public async ValueTask DisposeAsync() => await _host.DisposeAsync();

	/// <summary>
	/// Verifies that one command runs end to end: the output comes back without the echoed command, the prompt is the privileged one (the domain's enable secret was used), the
	/// device was contacted over exactly one SSH connection, and the history shows one scheduled step and no failure.
	/// </summary>
	[Fact(Timeout = TIMEOUT_MILLISECONDS)]
	public async Task RunCommands_OnCiscoIos_ReturnsTheOutputOverRealPostgresAndSsh()
	{
		// Arrange
		await using ScriptedSshServer device = await DeviceScenarios.For("cisco_ios").StartServerAsync(cancellationToken: TestContext.Current.CancellationToken);
		DeviceRunInputV2 input = new(WorkflowOperations.Target(device, "cisco_ios"), new CommandRunSpecV2(["show version"])) { Retry = WorkflowOperations.Retry(1) };

		// Act
		WorkflowRun<DeviceRunResultV2> run = await Host.RunDeviceAsync(input, TestContext.Current.CancellationToken);

		// Assert
		DeviceRunResultV2 result = run.Completed;
		Assert.Equal(DeviceOutcome.Succeeded, result.Outcome);
		Assert.Null(result.ErrorCode);
		DeviceCommandResultV2 command = Assert.Single(result.Commands!.Results);
		Assert.Contains("15.2(4)M", command.Output, StringComparison.Ordinal);
		Assert.DoesNotContain("show version", command.Output, StringComparison.Ordinal);
		Assert.Equal("router#", command.Prompt);
		Assert.True(result.Commands.Completed);
		Assert.Equal(1, device.AcceptedSessions);
		Assert.Equal([ScriptedCredentials.USER], device.Logins);
		Assert.Empty(device.Errors);
		Assert.Equal(1, run.History.Scheduled(WorkflowOperations.SEND_BATCH));
		Assert.Equal(0, run.History.FailedCount());
	}

	/// <summary>
	/// Verifies that <c>ParseOutput</c> parses the output of a real Cisco IOS <c>show version</c> with the bundled template, in the step, and that the
	/// records cross the wire and the workflow result intact.
	/// </summary>
	[Fact(Timeout = TIMEOUT_MILLISECONDS)]
	public async Task RunCommands_WithParseOutput_ReturnsTheRecordsOfTheBundledTemplate()
	{
		// Arrange
		await using ScriptedSshServer device = await DeviceScenarios.For("cisco_ios").StartServerAsync(customize: scripted => scripted.Outputs["show version"] = RealisticShowVersion.Lines, cancellationToken: TestContext.Current.CancellationToken);
		DeviceRunInputV2 input = new(WorkflowOperations.Target(device, "cisco_ios"), new CommandRunSpecV2(["show version"]) { Options = DeviceCommandOptions.ParseOutput }) { Retry = WorkflowOperations.Retry(1) };

		// Act
		WorkflowRun<DeviceRunResultV2> run = await Host.RunDeviceAsync(input, TestContext.Current.CancellationToken);

		// Assert
		DeviceCommandResultV2 command = Assert.Single(run.Succeeded().Commands!.Results);
		Assert.Null(command.ErrorCode);
		DeviceParsedRecordV2 record = Assert.Single(command.Parsed!);
		Assert.Equal(RealisticShowVersion.VERSION, record.Values["version"]);
		Assert.Equal(RealisticShowVersion.HOSTNAME, record.Values["hostname"]);
		Assert.Equal("0x2102", record.Values["config_register"]);
		Assert.Equal(RealisticShowVersion.SERIAL, Assert.Single(record.ListValues["serial"]));
	}

	/// <summary>
	/// Verifies that a batch runs every command in order over one SSH session, not one connection per command.
	/// </summary>
	[Fact(Timeout = TIMEOUT_MILLISECONDS)]
	public async Task RunCommands_ABatch_RunsEveryCommandInOrderOnOneSession()
	{
		// Arrange
		await using ScriptedSshServer device = await DeviceScenarios.For("cisco_ios").StartServerAsync(customize: scripted =>
		{
			scripted.Outputs["show clock"] = ["12:00:00.000 UTC Sat Sep 26 2026"];
			scripted.Outputs["show inventory"] = ["NAME: \"chassis\", DESCR: \"Cisco 2960X\""];
		}, cancellationToken: TestContext.Current.CancellationToken);
		string[] commands = ["show version", "show clock", "show inventory"];
		DeviceRunInputV2 input = new(WorkflowOperations.Target(device, "cisco_ios"), new CommandRunSpecV2(commands)) { Retry = WorkflowOperations.Retry(1) };

		// Act
		WorkflowRun<DeviceRunResultV2> run = await Host.RunDeviceAsync(input, TestContext.Current.CancellationToken);

		// Assert
		DeviceCommandBatchResultV2 batch = run.Succeeded().Commands!;
		Assert.Equal(commands, batch.Results.Select(static result => result.Command));
		Assert.Contains("15.2(4)M", batch.Results[0].Output, StringComparison.Ordinal);
		Assert.Contains("12:00:00.000 UTC", batch.Results[1].Output, StringComparison.Ordinal);
		Assert.Contains("Cisco 2960X", batch.Results[2].Output, StringComparison.Ordinal);
		Assert.True(batch.AllSucceeded());
		Assert.Equal(1, device.AcceptedSessions);
		Assert.Equal(1, run.History.Scheduled(WorkflowOperations.SEND_BATCH));
	}

	/// <summary>
	/// Verifies that an error pattern that matches a command's output fails that command with <c>CommandRejected</c>, that the workflow reports the batch as failed with the
	/// same code, and that <c>StopOnError</c> leaves the commands after it unrun.
	/// </summary>
	[Fact(Timeout = TIMEOUT_MILLISECONDS)]
	public async Task RunCommands_WhenAnOutputMatchesTheErrorPattern_StopsTheBatchAtThatCommand()
	{
		// Arrange
		await using ScriptedSshServer device = await DeviceScenarios.For("cisco_ios").StartServerAsync(customize: scripted =>
		{
			scripted.Outputs["show bogus"] = ["% Invalid input detected at '^' marker."];
			scripted.Outputs["show clock"] = ["12:00:00.000 UTC"];
		}, cancellationToken: TestContext.Current.CancellationToken);
		DeviceRunInputV2 input = new(
			WorkflowOperations.Target(device, "cisco_ios"),
			new CommandRunSpecV2(["show version", "show bogus", "show clock"]) { ErrorPattern = "Invalid input" })
		{
			Retry = WorkflowOperations.Retry(1),
		};

		// Act
		WorkflowRun<DeviceRunResultV2> run = await Host.RunDeviceAsync(input, TestContext.Current.CancellationToken);

		// Assert
		DeviceRunResultV2 result = run.Completed;
		Assert.Equal(DeviceOutcome.Failed, result.Outcome);
		Assert.Equal(DeviceErrorCodes.COMMAND_REJECTED, result.ErrorCode);
		Assert.False(result.Commands!.Completed);
		Assert.Equal(["show version", "show bogus"], result.Commands.Results.Select(static command => command.Command));
		Assert.Null(result.Commands.Results[0].ErrorCode);
		Assert.Equal(DeviceErrorCodes.COMMAND_REJECTED, result.Commands.Results[1].ErrorCode);
	}

	/// <summary>
	/// Verifies the truncation bound on the wire: an output far larger than <see cref="NetTillerStepOptions.MaxOutputLength"/> comes back cut to the limit and flagged,
	/// so no history event grows with the device's output.
	/// </summary>
	[Fact(Timeout = TIMEOUT_MILLISECONDS)]
	public async Task RunCommands_WithAnOutputBeyondTheLimit_ReturnsItTruncatedAndFlagged()
	{
		// Arrange
		int limit = new NetTillerStepOptions().MaxOutputLength;
		await using ScriptedSshServer device = await ScriptedSshServer.StartAsync(SimulatedDevices.Ios(new ConfigStore(), bulkOutputs: new Dictionary<string, int> { ["show tech"] = 4_000 }), cancellationToken: TestContext.Current.CancellationToken);
		DeviceRunInputV2 input = new(WorkflowOperations.Target(device, "cisco_ios"), new CommandRunSpecV2(["show tech"])) { Retry = WorkflowOperations.Retry(1) };

		// Act
		WorkflowRun<DeviceRunResultV2> run = await Host.RunDeviceAsync(input, TestContext.Current.CancellationToken);

		// Assert
		DeviceCommandResultV2 command = Assert.Single(run.Succeeded().Commands!.Results);
		Assert.True(command.OutputTruncated);
		Assert.NotNull(command.Output);
		Assert.True(command.Output.Length <= limit, $"The output has {command.Output.Length} characters; the limit is {limit}.");
		Assert.StartsWith("line 0000 ", command.Output, StringComparison.Ordinal);
		Assert.True(run.History.LargestEventLength < 2 * limit, $"The largest history event has {run.History.LargestEventLength} characters.");
	}

	/// <summary>
	/// Verifies the batch budget: the outputs of one batch together stay within <see cref="NetTillerStepOptions.MaxBatchOutputLength"/>, later outputs are cut off and
	/// flagged, and every command still ran (the budget limits what is returned, not what is executed).
	/// </summary>
	[Fact(Timeout = TIMEOUT_MILLISECONDS)]
	public async Task RunCommands_WithABatchBeyondTheBudget_CutsTheLaterOutputsAndStillRunsEveryCommand()
	{
		// Arrange
		NetTillerStepOptions defaults = new();
		await using ScriptedSshServer device = await ScriptedSshServer.StartAsync(SimulatedDevices.Ios(new ConfigStore(), bulkOutputs: Enumerable.Range(0, 6).ToDictionary(static index => $"show part {index}", static _ => 1_200)), cancellationToken: TestContext.Current.CancellationToken);
		string[] commands = [.. Enumerable.Range(0, 6).Select(static index => $"show part {index}")];
		DeviceRunInputV2 input = new(WorkflowOperations.Target(device, "cisco_ios"), new CommandRunSpecV2(commands)) { Retry = WorkflowOperations.Retry(1) };

		// Act
		WorkflowRun<DeviceRunResultV2> run = await Host.RunDeviceAsync(input, TestContext.Current.CancellationToken);

		// Assert
		DeviceCommandBatchResultV2 batch = run.Succeeded().Commands!;
		Assert.Equal(commands, batch.Results.Select(static result => result.Command));
		Assert.True(batch.Completed);
		int returned = batch.Results.Sum(static result => result.Output?.Length ?? 0);
		Assert.True(returned <= defaults.MaxBatchOutputLength, $"The batch returned {returned} characters; the budget is {defaults.MaxBatchOutputLength}.");
		Assert.All(batch.Results, result => Assert.True((result.Output?.Length ?? 0) <= defaults.MaxOutputLength));
		Assert.True(batch.Results[^1].OutputTruncated);
		Assert.True(run.History.LargestEventLength < 2 * defaults.MaxBatchOutputLength, $"The largest history event has {run.History.LargestEventLength} characters.");
	}

	/// <summary>
	/// Verifies the driver matrix through the workflow: one show command on a scripted device of every primary SSH device type, all workflows running at
	/// once. This proves the wiring (step names, keyed and unkeyed step registration, the enable secret of the domain) for every driver family, not the drivers,
	/// which the standalone project covers.
	/// </summary>
	[Fact(Timeout = TIMEOUT_MILLISECONDS)]
	public async Task RunCommands_OnEveryPrimaryDeviceType_SucceedsWithTheDevicesOutput()
	{
		// Arrange
		CancellationToken testToken = TestContext.Current.CancellationToken;
		List<DeviceScenario> scenarios = [.. DeviceScenarios.All.Where(static scenario => scenario.IsPrimary)];
		List<ScriptedSshServer> servers = [];
		try
		{
			foreach (DeviceScenario scenario in scenarios)
			{
				servers.Add(await scenario.StartServerAsync(cancellationToken: testToken));
			}

			// Act
			WorkflowRun<DeviceRunResultV2>[] runs = await Task.WhenAll(scenarios.Select((scenario, index) => Host.RunDeviceAsync(
				new DeviceRunInputV2(WorkflowOperations.Target(servers[index], scenario.DeviceType, scenario.DeviceType), new CommandRunSpecV2([scenario.ShowCommand])) { Retry = WorkflowOperations.Retry(1) },
				testToken)));

			// Assert
			for (int index = 0; index < scenarios.Count; index++)
			{
				DeviceRunResultV2 result = runs[index].Completed;
				Assert.True(result.Outcome == DeviceOutcome.Succeeded, $"{scenarios[index].DeviceType}: {result.ErrorCode} {result.Error}");
				Assert.Contains(scenarios[index].ShowExpected, Assert.Single(result.Commands!.Results).Output, StringComparison.Ordinal);
			}
		}
		finally
		{
			foreach (ScriptedSshServer server in servers)
			{
				await server.DisposeAsync();
			}
		}
	}
}
