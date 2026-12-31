// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Integration.NetTiller.Workflow;

/// <summary>
/// <c>NetTiller/Fleet/RunCommands</c>: a fleet of real (scripted) SSH devices, some healthy and some failing in each of the ways the wire can fail, with the failure
/// budget deciding whether the run goes on. Each device runs as a child workflow with its own history.
/// </summary>
/// <param name="fixture">The host of this class.</param>
[Collection(nameof(NetTillerWorkflowPostgreSqlCollection))]
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
[SuppressMessage("Maintainability", "CA1515:Consider making public types internal", Justification = "xUnit test class; must be public for test discovery.")]
public sealed class FleetRunWorkflowTests(NetTillerPostgreSqlFixture postgres) : IAsyncLifetime
{
	private const int TIMEOUT_MILLISECONDS = 180_000;

	private WorkflowIntegrationHost _host = null!;

	private WorkflowIntegrationHost Host => _host;

	public async ValueTask InitializeAsync() => _host = await postgres.StartHostAsync(cancellationToken: TestContext.Current.CancellationToken);

	public async ValueTask DisposeAsync() => await _host.DisposeAsync();

	private static ScriptedServerOptions OnlyAccount(string user, string password) => new() { Accounts = new Dictionary<string, string>(StringComparer.Ordinal) { [user] = password } };

	[SuppressMessage("Reliability", "CA2000:Dispose objects before losing scope", Justification = "The servers are returned to the caller, which disposes them in a finally block.")]
	private static async Task<List<ScriptedSshServer>> StartIosAsync(int count, CancellationToken cancellationToken = default)
	{
		DeviceScenario ios = DeviceScenarios.For("cisco_ios");
		List<ScriptedSshServer> servers = [];
		try
		{
			for (int index = 0; index < count; index++)
			{
				servers.Add(await ios.StartServerAsync(cancellationToken: cancellationToken));
			}

			return servers;
		}
		catch
		{
			foreach (ScriptedSshServer server in servers)
			{
				await server.DisposeAsync();
			}

			throw;
		}
	}

	private static FleetDeviceEntryV2 Entry(FleetSummaryV2 summary, string name) => Assert.Single(summary.Devices, device => device.Name == name);

	#region RunCommands

	/// <summary>
	/// Verifies a fleet with two healthy devices and one device for each way a connection can fail (a refused login, a closed port, a host key that does not match the pin):
	/// the run finishes, the summary counts two successes and three failures, and each failed device carries the failure class it earned on the wire, the healthy ones their output.
	/// </summary>
	[Fact(Timeout = TIMEOUT_MILLISECONDS)]
	public async Task RunCommands_OnAMixedFleet_ReportsEachDeviceWithItsOwnOutcomeAndFailureClass()
	{
		// Arrange
		DeviceScenario ios = DeviceScenarios.For("cisco_ios");
		await using ScriptedSshServer healthyOne = await ios.StartServerAsync(cancellationToken: TestContext.Current.CancellationToken);
		await using ScriptedSshServer healthyTwo = await ios.StartServerAsync(cancellationToken: TestContext.Current.CancellationToken);
		await using ScriptedSshServer refusesLogin = await ios.StartServerAsync(OnlyAccount("somebody-else", "another-password"), cancellationToken: TestContext.Current.CancellationToken);
		await using ScriptedSshServer wrongKeyPin = await ios.StartServerAsync(cancellationToken: TestContext.Current.CancellationToken);
		DeviceTargetV2[] targets =
		[
			WorkflowOperations.Target(healthyOne, "cisco_ios", "healthy-1"),
			WorkflowOperations.Target(healthyTwo, "cisco_ios", "healthy-2"),
			WorkflowOperations.Target(refusesLogin, "cisco_ios", "refuses-login"),
			WorkflowOperations.Target(ClosedPorts.Reserve(), "cisco_ios", "closed-port"),
			WorkflowOperations.Target(wrongKeyPin, "cisco_ios", "wrong-pin", WorkflowDomain.BAD_PIN),
		];
		FleetRunInputV2 input = new(targets, new CommandRunSpecV2(["show version"])) { IncludeOutputs = true, Retry = WorkflowOperations.Retry(1) };

		// Act
		WorkflowRun<FleetResultV2> run = await Host.RunFleetAsync(input, TestContext.Current.CancellationToken);

		// Assert
		FleetSummaryV2 summary = run.Completed.Summary;
		Assert.Equal(5, summary.Total);
		Assert.Equal(2, summary.Succeeded);
		Assert.Equal(3, summary.Failed);
		Assert.Equal(0, summary.NotAttempted);
		Assert.False(summary.Aborted);
		Assert.All(["healthy-1", "healthy-2"], name =>
		{
			FleetDeviceEntryV2 entry = Entry(summary, name);
			Assert.False(entry.Failed);
			Assert.Contains("15.2(4)M", Assert.Single(entry.Commands!.Results).Output, StringComparison.Ordinal);
		});
		Assert.Equal(DeviceErrorCodes.AUTH_FAILED, Entry(summary, "refuses-login").ErrorCode);
		Assert.Equal(DeviceErrorCodes.CONNECT_FAILED, Entry(summary, "closed-port").ErrorCode);
		Assert.Equal(DeviceErrorCodes.HOST_KEY_REJECTED, Entry(summary, "wrong-pin").ErrorCode);
		Assert.All([Entry(summary, "refuses-login"), Entry(summary, "closed-port"), Entry(summary, "wrong-pin")], entry => Assert.True(entry.Failed));

		// One child workflow per device, each with its own history.
		Assert.Equal(5, run.History.ChildInstanceIds.Count);
	}

	/// <summary>
	/// Verifies the failure budget: with waves of two devices and a budget of 25 percent, two failures in the first wave exceed it, the run aborts before it touches the
	/// healthy devices behind them (no connection reaches them), and the summary says how many were not attempted.
	/// </summary>
	[Fact(Timeout = TIMEOUT_MILLISECONDS)]
	public async Task RunCommands_WhenTheFirstWaveExceedsTheFailureBudget_AbortsBeforeTheRestOfTheFleet()
	{
		// Arrange
		List<ScriptedSshServer> healthy = await StartIosAsync(4, TestContext.Current.CancellationToken);
		try
		{
			List<DeviceTargetV2> targets =
			[
				WorkflowOperations.Target(ClosedPorts.Reserve(), "cisco_ios", "closed-1"),
				WorkflowOperations.Target(ClosedPorts.Reserve(), "cisco_ios", "closed-2"),
				.. healthy.Select((server, index) => WorkflowOperations.Target(server, "cisco_ios", $"healthy-{index + 1}")),
			];
			FleetRunInputV2 input = new(targets, new CommandRunSpecV2(["show version"])) { MaxParallel = 2, MaxFailurePercent = 25, Retry = WorkflowOperations.Retry(1) };

			// Act
			WorkflowRun<FleetResultV2> run = await Host.RunFleetAsync(input, TestContext.Current.CancellationToken);

			// Assert
			FleetSummaryV2 summary = run.Completed.Summary;
			Assert.True(summary.Aborted);
			Assert.False(string.IsNullOrWhiteSpace(summary.AbortReason));
			Assert.Equal(2, summary.Failed);
			Assert.Equal(0, summary.Succeeded);
			Assert.Equal(4, summary.NotAttempted);
			Assert.Equal(1, summary.WavesCompleted);
			Assert.All(healthy, server => Assert.Equal(0, server.AcceptedSessions));
		}
		finally
		{
			foreach (ScriptedSshServer server in healthy)
			{
				await server.DisposeAsync();
			}
		}
	}

	/// <summary>
	/// Verifies that <c>ContinueOnDeviceFailure = false</c> stops the fleet at the first failed wave even though the failure percentage alone would allow going on.
	/// </summary>
	[Fact(Timeout = TIMEOUT_MILLISECONDS)]
	public async Task RunCommands_WhenContinueOnDeviceFailureIsOff_StopsAfterTheWaveThatFailed()
	{
		// Arrange
		DeviceScenario ios = DeviceScenarios.For("cisco_ios");
		await using ScriptedSshServer laterOne = await ios.StartServerAsync(cancellationToken: TestContext.Current.CancellationToken);
		await using ScriptedSshServer laterTwo = await ios.StartServerAsync(cancellationToken: TestContext.Current.CancellationToken);
		List<DeviceTargetV2> targets =
		[
			WorkflowOperations.Target(ClosedPorts.Reserve(), "cisco_ios", "closed"),
			WorkflowOperations.Target(laterOne, "cisco_ios", "later-1"),
			WorkflowOperations.Target(laterTwo, "cisco_ios", "later-2"),
		];
		FleetRunInputV2 input = new(targets, new CommandRunSpecV2(["show version"])) { MaxParallel = 1, ContinueOnDeviceFailure = false, Retry = WorkflowOperations.Retry(1) };

		// Act
		WorkflowRun<FleetResultV2> run = await Host.RunFleetAsync(input, TestContext.Current.CancellationToken);

		// Assert
		FleetSummaryV2 summary = run.Completed.Summary;
		Assert.True(summary.Aborted);
		Assert.Equal(1, summary.Failed);
		Assert.Equal(2, summary.NotAttempted);
		Assert.Equal(0, laterOne.AcceptedSessions);
		Assert.Equal(0, laterTwo.AcceptedSessions);
	}

	#endregion
}
