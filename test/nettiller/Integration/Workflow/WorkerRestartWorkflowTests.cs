// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Integration.NetTiller.Workflow;

/// <summary>
/// Durability of a workflow across the death of its worker: the first attempt fails, the workflow waits on a durable retry timer, the worker is stopped (the
/// only process that knew the workflow was in flight), the device recovers, a fresh worker starts, and the workflow resumes and completes.
/// </summary>
/// <param name="postgres">The PostgreSQL fixture of the assembly, injected by xUnit.</param>
[Collection(nameof(NetTillerWorkflowPostgreSqlCollection))]
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
[SuppressMessage("Maintainability", "CA1515:Consider making public types internal", Justification = "xUnit test class; must be public for test discovery.")]
public sealed class WorkerRestartWorkflowTests(NetTillerPostgreSqlFixture postgres)
{
	private const int TIMEOUT_MILLISECONDS = 180_000;

	private const string COMMAND = "show version";

	private static readonly TimeSpan _soon = TimeSpan.FromSeconds(60);

	/// <summary>
	/// Verifies that a new worker resumes the workflow and completes it. Stopping a worker leaves the instance it held locked in storage until the lease expires (the release of
	/// the instance is a call that the worker's own shutdown cancels), so a new worker picks the workflow up only then: 55 seconds after the restart with the default lease of a
	/// minute (measured). The test shortens the lease to fifteen seconds, and keeps its step far below that (a one second read timeout and a one second session close), because the storage
	/// lets a step's lease run out at the same setting.
	/// </summary>
	[Fact(Timeout = TIMEOUT_MILLISECONDS)]
	[Trait("Category", "Slow")]
	public async Task Restart_WhileARetryTimerIsPending_ANewWorkerResumesTheWorkflowAndCompletesIt()
	{
		// Arrange
		CancellationToken testToken = TestContext.Current.CancellationToken;
		int stalling = 1;
		await using ScriptedSshServer device = await DeviceScenarios.For("cisco_ios").StartServerAsync(new ScriptedServerOptions { Stall = line => Volatile.Read(ref stalling) == 1 && line.StartsWith(COMMAND, StringComparison.Ordinal) }, cancellationToken: testToken);
		WorkflowHostOptions options = new() { Domains = [WorkflowDomain.Default], LeaseDuration = TimeSpan.FromSeconds(15), ConfigureCore = static (_, core) => core.SessionCloseTimeout = TimeSpan.FromSeconds(1) };
		await using WorkflowIntegrationHost host = await postgres.StartHostAsync(options, testToken);
		DeviceRetryPolicyV2 retry = new() { MaxAttempts = 3, FirstInterval = TimeSpan.FromSeconds(6), BackoffCoefficient = 1.0, MaxInterval = TimeSpan.FromSeconds(6) };
		DeviceRunInputV2 input = new(WorkflowOperations.Target(device, "cisco_ios"), new CommandRunSpecV2([COMMAND]) { ReadTimeout = TimeSpan.FromSeconds(1), Intent = DeviceCommandIntent.ReadOnly }) { Retry = retry };

		// The first attempt runs into the stalled command, fails with Timeout, and the retry policy starts its durable timer. The command only reads and
		// the run declares it: a command that is not declared as reading is not sent again after its read timed out (TimeoutAfterChange).
		WorkflowInstanceId instance = await host.StartWorkflowAsync(NetTillerWorkflowConstants.WORKFLOW_DEVICE_RUN_NAME, NetTillerWorkflowConstants.WORKFLOW_DEVICE_RUN_VERSION, input, cancellationToken: testToken);
		await WorkflowIntegrationHost.UntilAsync(
			async () =>
			{
				WorkflowSnapshot? state = await host.GetStateAsync(instance.InstanceId, testToken);
				if (state is null)
				{
					return false;
				}

				WorkflowHistory history = WorkflowHistory.Parse(await host.Store.GetHistoryEventsAsync(instance.InstanceId, state.Instance.ExecutionId!, testToken));
				return history.FailedCount() >= 1 && history.TimerCreatedCount() >= 1;
			},
			_soon,
			"the first attempt to fail and the retry timer to start",
			testToken);

		// Act: the worker dies, the device recovers, a fresh worker starts.
		await host.StopWorkerAsync(testToken);
		Volatile.Write(ref stalling, 0);
		long restarted = Stopwatch.GetTimestamp();
		await host.StartWorkerAsync(testToken);
		WorkflowRun<DeviceRunResultV2> run = await host.WaitAsync<DeviceRunResultV2>(instance, WorkflowIntegrationHost.WorkflowDeadline, testToken);
		TimeSpan resumedAfter = Stopwatch.GetElapsedTime(restarted);

		// Assert
		DeviceRunResultV2 result = run.Completed;
		Assert.Equal(DeviceOutcome.Succeeded, result.Outcome);
		Assert.Contains("15.2(4)M", Assert.Single(result.Commands!.Results).Output, StringComparison.Ordinal);
		Assert.Equal(2, run.History.Scheduled(WorkflowOperations.SEND_BATCH));
		Assert.Equal(1, run.History.FailedCount());
		Assert.True(resumedAfter < TimeSpan.FromSeconds(45), $"The workflow resumed {resumedAfter.TotalSeconds:F1} s after the new worker started.");
	}
}
