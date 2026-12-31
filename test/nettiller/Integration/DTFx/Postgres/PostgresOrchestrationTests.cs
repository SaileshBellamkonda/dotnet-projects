// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using GoldBull.NetTiller.DTFx;

using Npgsql;

namespace GoldBull.Integration.NetTiller.DTFx;

/// <summary>
/// The Postgres tier: the same composed stack as everywhere else, but the Durable Task server keeps its state in a real PostgreSQL database (a throwaway container), so the
/// tests can show what the in-memory database cannot: the schema is created by the provider, the orchestrations run on it, and their state survives the death of the worker and the
/// restart of the server. Every test builds a host over a database of its own. Skipped, with the reason, when Docker is unreachable.
/// </summary>
/// <param name="postgres">The PostgreSQL server of the test run.</param>
[Trait("Category", "Docker")]
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class PostgresOrchestrationTests(PostgresFixture postgres)
{
	private const int TIMEOUT_MILLISECONDS = 240_000;

	private const string COMMAND = "show version";

	private static readonly TimeSpan _soon = TimeSpan.FromSeconds(60);

	private async Task<DtfxHost> StartHostAsync(CancellationToken testToken, TimeSpan? lockTimeout = null)
	{
		string connectionString = await postgres.RequireDatabaseAsync();
		return await DtfxHost.StartAsync(new DtfxHostOptions { Domains = [DtfxDomain.Default], PostgresConnectionString = connectionString, WorkItemLockTimeout = lockTimeout, ConfigureCore = static (_, core) => core.SessionCloseTimeout = TimeSpan.FromSeconds(1) }, testToken);
	}

	private static async Task WaitForFailedAttemptAndPendingTimerAsync(DtfxHost host, OrchestrationInstance instance, CancellationToken testToken) =>
		await DtfxHost.UntilAsync(
			async () =>
			{
				OrchestrationState? state = await host.GetStateAsync(instance.InstanceId);
				if (state is null)
				{
					return false;
				}

				DtfxHistory history = DtfxHistory.Parse(await host.GetHistoryAsync(state.OrchestrationInstance));
				return history.Count(DtfxHistory.TASK_FAILED) >= 1 && history.Count(DtfxHistory.TIMER_CREATED) >= 1;
			},
			_soon,
			"the first attempt to fail and the retry timer to start",
			testToken);

	// The command only reads and the run declares it, so that the stalled first attempt fails with a retriable Timeout and the retry timer starts.
	private static DeviceRunInputV2 StallingInput(ScriptedSshServer device) => new(
		DtfxOperations.Target(device, "cisco_ios"),
		new CommandRunSpecV2([COMMAND]) { ReadTimeout = TimeSpan.FromSeconds(1), Intent = DeviceCommandIntent.ReadOnly })
	{
		Retry = new DeviceRetryPolicyV2 { MaxAttempts = 3, FirstInterval = TimeSpan.FromSeconds(8), BackoffCoefficient = 1.0, MaxInterval = TimeSpan.FromSeconds(8) },
	};

	#region Storage

	/// <summary>
	/// Verifies O2 on PostgreSQL storage: the provider created its schema in the empty database (the database has tables afterwards), and the orchestration ran end to end over
	/// it with the same result and history as on the in-memory database.
	/// </summary>
	[Fact(Timeout = TIMEOUT_MILLISECONDS)]
	public async Task RunCommands_OverPostgresStorage_CompletesAndTheProviderCreatedItsSchema()
	{
		// Arrange
		CancellationToken testToken = TestContext.Current.CancellationToken;
		await using DtfxHost host = await StartHostAsync(testToken);
		await using ScriptedSshServer device = await DeviceScenarios.For("cisco_ios").StartServerAsync(cancellationToken: testToken);

		// Act
		DtfxRun<DeviceRunResultV2> run = await host.RunDeviceAsync(new DeviceRunInputV2(DtfxOperations.Target(device, "cisco_ios"), new CommandRunSpecV2([COMMAND])) { Retry = DtfxOperations.Retry(1) }, testToken);

		// Assert
		DeviceRunResultV2 result = run.Completed;
		Assert.Equal(DeviceOutcome.Succeeded, result.Outcome);
		Assert.Contains("15.2(4)M", Assert.Single(result.Commands!.Results).Output, StringComparison.Ordinal);
		Assert.Equal(1, run.History.Scheduled(DtfxOperations.SEND_BATCH));
		Assert.Equal(0, run.History.Count(DtfxHistory.TASK_FAILED));
	}

	/// <summary>
	/// Verifies a fleet on PostgreSQL storage: child orchestrations, parallel activities and a failing device, all persisted and completed through the real database.
	/// </summary>
	[Fact(Timeout = TIMEOUT_MILLISECONDS)]
	public async Task FleetRun_OverPostgresStorage_ReportsHealthyAndFailingDevices()
	{
		// Arrange
		CancellationToken testToken = TestContext.Current.CancellationToken;
		await using DtfxHost host = await StartHostAsync(testToken);
		DeviceScenario ios = DeviceScenarios.For("cisco_ios");
		await using ScriptedSshServer one = await ios.StartServerAsync(cancellationToken: testToken);
		await using ScriptedSshServer two = await ios.StartServerAsync(cancellationToken: testToken);
		FleetRunInputV2 input = new(
			[DtfxOperations.Target(one, "cisco_ios", "one"), DtfxOperations.Target(two, "cisco_ios", "two"), DtfxOperations.Target(ClosedPorts.Reserve(), "cisco_ios", "down")],
			new CommandRunSpecV2([COMMAND]))
		{
			Retry = DtfxOperations.Retry(1),
		};

		// Act
		DtfxRun<FleetResultV2> run = await host.RunFleetAsync(input, testToken);

		// Assert
		FleetSummaryV2 summary = run.Completed.Summary;
		Assert.Equal(2, summary.Succeeded);
		Assert.Equal(1, summary.Failed);
		Assert.Equal(DeviceErrorCodes.CONNECT_FAILED, Assert.Single(summary.Devices, static device => device.Failed).ErrorCode);
		Assert.Equal(3, run.History.ChildInstanceIds.Count);
	}

	#endregion

	#region Durability

	/// <summary>
	/// Verifies that an orchestration waiting on a durable retry timer survives the death of its worker on PostgreSQL storage: a new worker resumes it and it completes.
	/// </summary>
	[Fact(Timeout = TIMEOUT_MILLISECONDS)]
	public async Task Restart_OfTheWorkerWhileARetryTimerIsPending_ResumesTheOrchestrationFromPostgres()
	{
		// Arrange
		CancellationToken testToken = TestContext.Current.CancellationToken;
		int stalling = 1;
		await using DtfxHost host = await StartHostAsync(testToken, TimeSpan.FromSeconds(15));
		await using ScriptedSshServer device = await DeviceScenarios.For("cisco_ios").StartServerAsync(new ScriptedServerOptions { Stall = line => Volatile.Read(ref stalling) == 1 && line.StartsWith(COMMAND, StringComparison.Ordinal) }, cancellationToken: testToken);
		OrchestrationInstance instance = await host.StartOrchestrationAsync(NetTillerDTFxConstants.ORCH_DEVICE_RUN_NAME, NetTillerDTFxConstants.ORCH_DEVICE_RUN_VERSION, StallingInput(device));
		await WaitForFailedAttemptAndPendingTimerAsync(host, instance, testToken);

		// Act
		await host.StopWorkerAsync(testToken);
		Volatile.Write(ref stalling, 0);
		await host.StartWorkerAsync(testToken);
		DtfxRun<DeviceRunResultV2> run = await host.WaitAsync<DeviceRunResultV2>(instance, DtfxHost.OrchestrationDeadline, testToken);

		// Assert
		Assert.Equal(DeviceOutcome.Succeeded, run.Completed.Outcome);
		Assert.Equal(2, run.History.Scheduled(DtfxOperations.SEND_BATCH));
		Assert.Equal(1, run.History.Count(DtfxHistory.TASK_FAILED));
	}

	/// <summary>
	/// Verifies what only durable storage can show: the whole Durable Task server (and with it the gRPC endpoint and every connection to it) is stopped and started again on
	/// a new port over the same database while an orchestration waits on its retry timer, and the orchestration is still there and completes under a new worker.
	/// </summary>
	[Fact(Timeout = TIMEOUT_MILLISECONDS)]
	public async Task Restart_OfTheServerWhileARetryTimerIsPending_TheOrchestrationSurvivesInPostgres()
	{
		// Arrange
		CancellationToken testToken = TestContext.Current.CancellationToken;
		int stalling = 1;
		await using DtfxHost host = await StartHostAsync(testToken, TimeSpan.FromSeconds(15));
		await using ScriptedSshServer device = await DeviceScenarios.For("cisco_ios").StartServerAsync(new ScriptedServerOptions { Stall = line => Volatile.Read(ref stalling) == 1 && line.StartsWith(COMMAND, StringComparison.Ordinal) }, cancellationToken: testToken);
		OrchestrationInstance instance = await host.StartOrchestrationAsync(NetTillerDTFxConstants.ORCH_DEVICE_RUN_NAME, NetTillerDTFxConstants.ORCH_DEVICE_RUN_VERSION, StallingInput(device));
		await WaitForFailedAttemptAndPendingTimerAsync(host, instance, testToken);
		Uri before = host.ServerAddress;

		// Act
		await host.RestartServerAsync(testToken);
		Volatile.Write(ref stalling, 0);
		await host.StartWorkerAsync(testToken);
		DtfxRun<DeviceRunResultV2> run = await host.WaitAsync<DeviceRunResultV2>(instance, DtfxHost.OrchestrationDeadline, testToken);

		// Assert
		Assert.NotEqual(before, host.ServerAddress);
		Assert.Equal(DeviceOutcome.Succeeded, run.Completed.Outcome);
		Assert.Equal(2, run.History.Scheduled(DtfxOperations.SEND_BATCH));
	}

	#endregion
}
