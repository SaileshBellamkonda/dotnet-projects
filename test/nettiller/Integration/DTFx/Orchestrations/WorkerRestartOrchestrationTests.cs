// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using GoldBull.NetTiller.DTFx;

namespace GoldBull.Integration.NetTiller.DTFx;

/// <summary>
/// Durability of an orchestration across the death of its worker: the first attempt fails, the orchestration waits on a durable retry timer, the worker is stopped (the
/// only process that knew the orchestration was in flight), the device recovers, a fresh worker starts, and the orchestration resumes and completes.
/// </summary>
[Trait("Category", "Slow")]
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class WorkerRestartOrchestrationTests
{
	private const int TIMEOUT_MILLISECONDS = 180_000;

	private const string COMMAND = "show version";

	private static readonly TimeSpan _soon = TimeSpan.FromSeconds(60);

	/// <summary>
	/// Verifies that a new worker resumes the orchestration and completes it. Stopping a worker leaves the instance it held locked in storage until the lock expires (the release of
	/// the instance is a call that the worker's own shutdown cancels), so a new worker picks the orchestration up only then: 55 seconds after the restart with the default lock of a
	/// minute (measured). The test shortens the lock to fifteen seconds, and keeps its activity far below that (a one second read timeout and a one second session close), because the storage
	/// lets an activity's lock run out at the same setting.
	/// </summary>
	[Fact(Timeout = TIMEOUT_MILLISECONDS)]
	public async Task Restart_WhileARetryTimerIsPending_ANewWorkerResumesTheOrchestrationAndCompletesIt()
	{
		// Arrange
		CancellationToken testToken = TestContext.Current.CancellationToken;
		int stalling = 1;
		await using ScriptedSshServer device = await DeviceScenarios.For("cisco_ios").StartServerAsync(new ScriptedServerOptions { Stall = line => Volatile.Read(ref stalling) == 1 && line.StartsWith(COMMAND, StringComparison.Ordinal) }, cancellationToken: testToken);
		await using DtfxHost host = await DtfxHost.StartAsync(new DtfxHostOptions { Domains = [DtfxDomain.Default], WorkItemLockTimeout = TimeSpan.FromSeconds(15), ConfigureCore = static (_, core) => core.SessionCloseTimeout = TimeSpan.FromSeconds(1) }, testToken);
		DeviceRetryPolicyV2 retry = new() { MaxAttempts = 3, FirstInterval = TimeSpan.FromSeconds(6), BackoffCoefficient = 1.0, MaxInterval = TimeSpan.FromSeconds(6) };
		DeviceRunInputV2 input = new(DtfxOperations.Target(device, "cisco_ios"), new CommandRunSpecV2([COMMAND]) { ReadTimeout = TimeSpan.FromSeconds(1), Intent = DeviceCommandIntent.ReadOnly }) { Retry = retry };

		// The first attempt runs into the stalled command, fails with Timeout, and the retry policy starts its durable timer. The command only reads and
		// the run declares it: a command that is not declared as reading is not sent again after its read timed out (TimeoutAfterChange).
		OrchestrationInstance instance = await host.StartOrchestrationAsync(NetTillerDTFxConstants.ORCH_DEVICE_RUN_NAME, NetTillerDTFxConstants.ORCH_DEVICE_RUN_VERSION, input);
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

		// Act: the worker dies, the device recovers, a fresh worker starts.
		await host.StopWorkerAsync(testToken);
		Volatile.Write(ref stalling, 0);
		long restarted = Stopwatch.GetTimestamp();
		await host.StartWorkerAsync(testToken);
		DtfxRun<DeviceRunResultV2> run = await host.WaitAsync<DeviceRunResultV2>(instance, DtfxHost.OrchestrationDeadline, testToken);
		TimeSpan resumedAfter = Stopwatch.GetElapsedTime(restarted);

		// Assert
		DeviceRunResultV2 result = run.Completed;
		Assert.Equal(DeviceOutcome.Succeeded, result.Outcome);
		Assert.Contains("15.2(4)M", Assert.Single(result.Commands!.Results).Output, StringComparison.Ordinal);
		Assert.Equal(2, run.History.Scheduled(DtfxOperations.SEND_BATCH));
		Assert.Equal(1, run.History.Count(DtfxHistory.TASK_FAILED));
		Assert.True(resumedAfter < TimeSpan.FromSeconds(45), $"The orchestration resumed {resumedAfter.TotalSeconds:F1} s after the new worker started.");
	}
}
