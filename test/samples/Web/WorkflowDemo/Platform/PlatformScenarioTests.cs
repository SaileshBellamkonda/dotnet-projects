// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Web.WorkflowDemo.Platform;

/// <summary>The platform's jobs run end to end, repaired over REST as the screens do it.</summary>
[Trait("Category", "Docker")]
[Collection(DemoCollection.NAME)]
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class PlatformScenarioTests(DemoFixture fixture)
{
	[Fact]
	public async Task Reconciliation_ContinuesAsNewUntilTheLastNight()
	{
		using DemoHubDriver platform = new(fixture.Demo, DemoHubs.PLATFORM);
		string id = DemoHubDriver.NewId();
		await platform.StartAsync(NightlyReconciliationWorkflow.NAME, id, new ReconciliationInput { Nights = 3, IntervalSeconds = 1 });
		string first = (await platform.UntilAsync(id, static _ => true)).Instance.ExecutionId!;

		ReconciliationResult result = await platform.ResultAsync<ReconciliationResult>(id);

		Assert.Equal(3, result.Night);
		Assert.Equal("3 orders have no payment.", result.Report);
		Assert.NotEqual(first, (await platform.UntilAsync(id, static _ => true)).Instance.ExecutionId);
	}

	[Fact]
	public async Task Reconciliation_FailsWhenItsDeadlinePasses()
	{
		using DemoHubDriver platform = new(fixture.Demo, DemoHubs.PLATFORM);
		string id = DemoHubDriver.NewId();
		await platform.StartAsync(NightlyReconciliationWorkflow.NAME, id, new ReconciliationInput { DeadlineSeconds = 2 });

		WorkflowSnapshot state = await platform.UntilStatusAsync(id, WorkflowStatus.Failed);

		Assert.Contains("deadline", state.FailureDetails!.ErrorMessage, StringComparison.OrdinalIgnoreCase);
	}

	[Fact]
	public async Task TheImport_FailsAndARewindCompletesIt()
	{
		using DemoHubDriver platform = new(fixture.Demo, DemoHubs.PLATFORM);
		string id = await FailedImportAsync(platform);

		using ApiResponse<string> rewound = await platform.Api.RewindWorkflowAsync(DemoHubs.PLATFORM, id, new ControlRequest { Reason = "file repaired" }, TestContext.Current.CancellationToken);
		Assert.True(rewound.IsSuccessStatusCode, rewound.Error?.Message);

		await platform.UntilStatusAsync(id, WorkflowStatus.Completed);
		Assert.Equal(10, (await platform.ResultAsync<ImportResult>(id)).Records);
	}

	[Fact]
	public async Task TheImport_FailsAndARunAgainFromAnEarlierStepCompletesIt()
	{
		using DemoHubDriver platform = new(fixture.Demo, DemoHubs.PLATFORM);
		string id = await FailedImportAsync(platform);
		string failed = (await platform.UntilAsync(id, static _ => true)).Instance.ExecutionId!;
		using ApiResponse<IReadOnlyList<WorkflowHistoryEventResponse>> history = await platform.Api.GetWorkflowHistoryAsync(DemoHubs.PLATFORM, id, failed, TestContext.Current.CancellationToken);
		long validate = Assert.Single(history.Content!, static record => record.EventType == "StepScheduled" && record.Raw!.Value.GetProperty("name").GetString() == "Import.Validate").SequenceNumber;

		using ApiResponse<string> rerun = await platform.Api.RerunWorkflowAsync(
			DemoHubs.PLATFORM, id, new RerunWorkflowRequest { ExpectedExecutionId = failed, SequenceNumber = validate }, TestContext.Current.CancellationToken);
		Assert.True(rerun.IsSuccessStatusCode, rerun.Error?.Message);

		WorkflowSnapshot state = await platform.UntilAsync(id, state => state.Status == WorkflowStatus.Completed);
		Assert.NotEqual(failed, state.Instance.ExecutionId);
	}

	private static async Task<string> FailedImportAsync(DemoHubDriver platform)
	{
		string id = DemoHubDriver.NewId();
		await platform.StartAsync(PoisonedImportWorkflow.NAME, id, new ImportInput { BatchId = id }).ConfigureAwait(false);

		WorkflowSnapshot state = await platform.UntilStatusAsync(id, WorkflowStatus.Failed).ConfigureAwait(false);
		Assert.Contains("Record 7", state.FailureDetails!.ErrorMessage, StringComparison.Ordinal);
		return id;
	}
}
