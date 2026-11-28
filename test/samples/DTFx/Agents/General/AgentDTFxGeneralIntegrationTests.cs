// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Agent.DTFx.General;

/// <summary>
/// End-to-end coverage for the <c>Agent.DTFx.General</c> scenario: the Durable Task worker that hosts <c>DTFx.Core</c>'s built-in cleanup orchestration, run by a real worker
/// against an in-process Durable Task server with EF Core in-memory storage, with no Docker engine.
/// </summary>
/// <remarks>
/// <para>
/// A purge that fails does not fail the cleanup orchestration (it counts the failure and retries the same range one frequency later), so a purge that cannot run only shows as an instance that is never purged. The tests therefore resolve the
/// purge client the activity needs before they start, and check the purge activity's own counter next to the disappearance of the instances.
/// </para>
/// <para>
/// The in-memory store cannot be back-dated, so no instance is aged. The tests start the cleanup with a cursor instead: the cursor is the point in time up to which instances count as
/// expired, and the instances created before it are the old ones.
/// </para>
/// </remarks>
[SuppressMessage("Maintainability", "CA1515:Consider making public types internal", Justification = "xUnit test class; must be public for test discovery.")]
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class AgentDTFxGeneralIntegrationTests
{
	/// <summary>The instrument that counts the runs of the purge activity.</summary>
	private const string PURGE_RUNS_INSTRUMENT = "activity.purge_orchestrations.runs";

	/// <summary>
	/// Verifies the cleanup orchestration (version V2) end to end: it purges every completed instance created before its cursor, in batches of at most the configured limit until a batch
	/// comes up short, and it leaves the instance created after the cursor alone.
	/// </summary>
	/// <param name="oldInstances">How many completed instances exist before the cursor.</param>
	/// <param name="limit">The most instances one purge may remove.</param>
	/// <param name="expectedPurgeRuns">How many times the purge activity runs: one run per full batch, and the short batch that ends the sweep.</param>
	[Theory]
	[InlineData(1, 50, 1)]
	[InlineData(3, 2, 2)]
	[InlineData(4, 1, 5)]
	public async Task CleanupOrchestrationV2_WithCompletedInstancesBeforeTheCursor_PurgesThemInBatchesAndKeepsTheYoungInstance(int oldInstances, int limit, int expectedPurgeRuns)
	{
		// Arrange
		CancellationToken cancellationToken = TestContext.Current.CancellationToken;
		await using DurableTaskTestHost host = await DurableTaskTestHost.StartAsync(
			configureServices: static _ => { },
			worker =>
			{
				_ = worker.AddCleanupOrchestration();
				_ = worker.AddOrchestrationActivities();
				_ = worker.AddAnnotatedOrchestrationsFrom(typeof(SeedOrchestration));
			},
			cancellationToken);

		// The purge activity needs the purge client of the storage client; without it the cleanup would only ever look idle.
		_ = host.Services.GetRequiredService<IOrchestrationServicePurgeClient>();
		using MeasurementCollector measurements = new(host.Services.GetRequiredService<IMeterFactory>(), DTFxMeter.METER_NAME);

		List<OrchestrationInstance> old = [];
		for (int i = 0; i < oldInstances; i++)
		{
			old.Add(await SeedCompletedInstanceAsync(host, cancellationToken));
		}

		DateTime cursor = DateTime.UtcNow;
		OrchestrationInstance young = await SeedCompletedInstanceAsync(host, cancellationToken);

		// Act
		// MaxAge=PT1S: the first purge waits for the cursor plus one second, then removes everything created before the cursor. After a short batch the cursor moves ahead by the
		// frequency (an hour), so the orchestration then sleeps on a timer and does not purge again within the test.
		OrchestrationInstance cleanup = await host.StartOrchestrationAsync(
			ORCHESTRATION_CLEANUP_NAME,
			ORCHESTRATION_CLEANUP_VERSION_2,
			new CleanupOrchestrationV2Input { Cursor = cursor, MaxAge = "PT1S", Frequency = "PT1H", Limit = limit });
		try
		{
			// Every old instance disappears; polling is the only way to wait for it, because the cleanup never reaches a final state by itself (every run ends in ContinueAsNew).
			foreach (OrchestrationInstance instance in old)
			{
				OrchestrationState? remaining = await DurableTaskTestHost.PollAsync(
					() => host.GetStateAsync(instance.InstanceId),
					static state => state is null,
					DurableTaskTestHost.OrchestrationDeadline,
					$"the old instance {instance.InstanceId} to be purged",
					cancellationToken);
				Assert.Null(remaining);
			}

			// The sweep ends with the short batch, which may run after the last old instance is gone.
			int purgeRuns = await DurableTaskTestHost.PollAsync(
				() => Task.FromResult(measurements.CountOfInstrument(PURGE_RUNS_INSTRUMENT)),
				count => count >= expectedPurgeRuns,
				DurableTaskTestHost.OrchestrationDeadline,
				$"the purge activity to run {expectedPurgeRuns} time(s)",
				cancellationToken);

			// Assert
			Assert.Equal(expectedPurgeRuns, purgeRuns);
			OrchestrationState? kept = await host.GetStateAsync(young.InstanceId);
			Assert.NotNull(kept);
			Assert.Equal(OrchestrationStatus.Completed, kept.OrchestrationStatus);
			OrchestrationState? running = await host.GetStateAsync(cleanup.InstanceId);
			Assert.NotNull(running);
			Assert.Equal(OrchestrationStatus.Running, running.OrchestrationStatus);
		}
		finally
		{
			await host.Client.TerminateInstanceAsync(cleanup, "test cleanup");
		}
	}

	private static async Task<OrchestrationInstance> SeedCompletedInstanceAsync(DurableTaskTestHost host, CancellationToken cancellationToken)
	{
		OrchestrationInstance instance = await host.StartOrchestrationAsync(nameof(SeedOrchestration), "V1", new SeedOrchestrationInput());
		OrchestrationState state = await host.WaitForFinishAsync(instance, cancellationToken);
		Assert.Equal(OrchestrationStatus.Completed, state.OrchestrationStatus);
		return instance;
	}
}
