// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Text.Encodings.Web;

using GoldBull.ServiceNow.Workflow.Harness;

namespace GoldBull.ServiceNow.Workflow.Workflows;

public sealed partial class TicketDedupWorkflowTests
{
	#region Resolve failures

	/// <summary>
	/// Verifies that a resolve batch whose step fails is reported as failed ticket by ticket, that the other batches still run, and that the step is not retried because it changes tickets.
	/// </summary>
	[Fact]
	public async Task Run_WhenAResolveBatchFails_ReportsItsTicketsAsFailedAndGoesOn()
	{
		// Arrange
		await using TicketDedupWorkflowHarness harness = TicketDedupWorkflowHarness.Start();
		harness.Default.OnFind = (_, _) => OneMatch(_twoGroups, "g2", "INC20", "INC21", "INC22", "INC23", "INC24");
		harness.Default.OnResolve = (request, call) => call == 2 ? throw new TimeoutException("the product timed out") : FakeTicketDedupClient.AllResolved(request);
		TicketDedupInputV1 input = TicketTestData.Input(_twoGroups) with { ResolveBatchSize = 2, Retry = _fastRetry };

		// Act
		HarnessRun<TicketDedupResultV1> run = await harness.RunDefaultAsync(input, TestContext.Current.CancellationToken);

		// Assert
		Assert.Equal(WorkflowStatus.Completed, run.Status);
		TicketDedupResultV1 result = run.Result;
		Assert.False(result.Succeeded);
		Assert.Equal(ServiceNowWorkflowConstants.ERROR_RESOLVE_FAILED, result.ErrorCode);
		Assert.Equal("2 of 5 duplicate tickets could not be resolved; see Resolutions.", result.Error);
		Assert.Equal(
			[TicketResolveStatus.Resolved, TicketResolveStatus.Resolved, TicketResolveStatus.Failed, TicketResolveStatus.Failed, TicketResolveStatus.Resolved],
			result.Resolutions.Select(static outcome => outcome.Status));
		TicketResolveOutcomeV1[] failed = [.. result.Resolutions.Where(static outcome => outcome.Status == TicketResolveStatus.Failed)];
		Assert.Equal(["INC22", "INC23"], failed.Select(static outcome => outcome.Id));
		Assert.All(failed, static outcome =>
		{
			Assert.Equal(ServiceNowWorkflowConstants.ERROR_RESOLVE_FAILED, outcome.ErrorCode);
			Assert.Contains("timed out", outcome.Error, StringComparison.Ordinal);
			Assert.Contains("outcome of this ticket is unknown", outcome.Error, StringComparison.Ordinal);
			Assert.Contains("may already have been resolved", outcome.Error, StringComparison.Ordinal);
		});

		// Three batches, each called exactly once: a failed resolve is never retried.
		Assert.Equal(3, harness.Default.ResolveRequests.Count);
	}

	/// <summary>
	/// Verifies that a resolve step that is cut short by a cancellation its own token did not request (an HTTP timeout that reached the step as a <see cref="TaskCanceledException"/>) fails the batch it was
	/// resolving, and that every ticket of that batch is reported as failed with a message that says its outcome is unknown and that it may already have been resolved, because the step may have resolved
	/// some of them before it was cut short. The run goes on with the next batch and the step is not retried.
	/// </summary>
	[Fact]
	public async Task Run_WhenAResolveStepIsCutShortByATimeout_ReportsEveryTicketOfThatBatchAsPossiblyResolved()
	{
		// Arrange
		await using TicketDedupWorkflowHarness harness = TicketDedupWorkflowHarness.Start();
		harness.Default.OnFind = (_, _) => OneMatch(_twoGroups, "g2", "INC20", "INC21", "INC22");
		harness.Default.OnResolve = (request, call) => call == 1 ? throw new TaskCanceledException("the request timed out", new TimeoutException("inner")) : FakeTicketDedupClient.AllResolved(request);
		TicketDedupInputV1 input = TicketTestData.Input(_twoGroups) with { ResolveBatchSize = 2, Retry = _fastRetry };

		// Act
		HarnessRun<TicketDedupResultV1> run = await harness.RunDefaultAsync(input, TestContext.Current.CancellationToken);

		// Assert
		Assert.Equal(WorkflowStatus.Completed, run.Status);
		TicketDedupResultV1 result = run.Result;
		Assert.False(result.Succeeded);
		Assert.Equal(ServiceNowWorkflowConstants.ERROR_RESOLVE_FAILED, result.ErrorCode);
		Assert.Equal([TicketResolveStatus.Failed, TicketResolveStatus.Failed, TicketResolveStatus.Resolved], result.Resolutions.Select(static outcome => outcome.Status));
		Assert.All(result.Resolutions.Take(2), static outcome =>
		{
			Assert.Equal(ServiceNowWorkflowConstants.ERROR_RESOLVE_FAILED, outcome.ErrorCode);
			Assert.Contains("the request timed out", outcome.Error, StringComparison.Ordinal);
			Assert.Contains("outcome of this ticket is unknown", outcome.Error, StringComparison.Ordinal);
			Assert.Contains("may already have been resolved", outcome.Error, StringComparison.Ordinal);
		});
		Assert.Null(result.Resolutions[2].Error);
		Assert.Equal(2, harness.Default.ResolveRequests.Count);
	}

	/// <summary>
	/// Verifies that one failed outcome inside a batch makes the run report a partial failure while every outcome stays in the result.
	/// </summary>
	[Fact]
	public async Task Run_WhenOneOutcomeFailed_ReportsAPartialFailureAndKeepsEveryOutcome()
	{
		// Arrange
		await using TicketDedupWorkflowHarness harness = TicketDedupWorkflowHarness.Start();
		harness.Default.OnFind = (_, _) => OneMatch(_twoGroups, "g2", "INC20", "INC21", "INC22");
		harness.Default.OnResolve = (request, _) => new TicketDuplicateResolveResultV1([.. request.Items.Select(static item => new TicketResolveOutcomeV1(item.Duplicate.Id, item.Duplicate.Group, item.Primary.Id, item.Duplicate.Id == "INC21" ? TicketResolveStatus.Failed : TicketResolveStatus.Resolved) { Error = item.Duplicate.Id == "INC21" ? "locked" : null })]);

		// Act
		HarnessRun<TicketDedupResultV1> run = await harness.RunDefaultAsync(TicketTestData.Input(_twoGroups), TestContext.Current.CancellationToken);

		// Assert
		TicketDedupResultV1 result = run.Result;
		Assert.False(result.Succeeded);
		Assert.Equal(ServiceNowWorkflowConstants.ERROR_RESOLVE_FAILED, result.ErrorCode);
		Assert.Equal("1 of 3 duplicate tickets could not be resolved; see Resolutions.", result.Error);
		Assert.Equal(["INC20", "INC21", "INC22"], result.Resolutions.Select(static outcome => outcome.Id));
		Assert.Equal("locked", result.Resolutions.Single(static outcome => outcome.Status == TicketResolveStatus.Failed).Error);
		Assert.Single(result.Duplicates);
	}

	/// <summary>
	/// Verifies that tickets reported as not found or skipped are not failures.
	/// </summary>
	[Fact]
	public async Task Run_WhenTicketsAreNotFoundOrSkipped_StillSucceeds()
	{
		// Arrange
		await using TicketDedupWorkflowHarness harness = TicketDedupWorkflowHarness.Start();
		harness.Default.OnFind = (_, _) => OneMatch(_twoGroups, "g2", "INC20", "INC21");
		harness.Default.OnResolve = (request, _) => new TicketDuplicateResolveResultV1([.. request.Items.Select(static (item, index) => new TicketResolveOutcomeV1(item.Duplicate.Id, item.Duplicate.Group, item.Primary.Id, index == 0 ? TicketResolveStatus.NotFound : TicketResolveStatus.Skipped))]);

		// Act
		HarnessRun<TicketDedupResultV1> run = await harness.RunDefaultAsync(TicketTestData.Input(_twoGroups), TestContext.Current.CancellationToken);

		// Assert
		Assert.True(run.Result.Succeeded);
		Assert.Equal([TicketResolveStatus.NotFound, TicketResolveStatus.Skipped], run.Result.Resolutions.Select(static outcome => outcome.Status));
	}

	/// <summary>
	/// Verifies that a ticket the step reported nothing for is reported as failed, so no duplicate is silently left out of the result.
	/// </summary>
	[Fact]
	public async Task Run_WhenTheStepOmitsAnOutcome_ReportsThatTicketAsFailed()
	{
		// Arrange
		await using TicketDedupWorkflowHarness harness = TicketDedupWorkflowHarness.Start();
		harness.Default.OnFind = (_, _) => OneMatch(_twoGroups, "g2", "INC20", "INC21");
		harness.Default.OnResolve = (request, _) => new TicketDuplicateResolveResultV1([new TicketResolveOutcomeV1("INC20", "g2", "INC1", TicketResolveStatus.Resolved)]);

		// Act
		HarnessRun<TicketDedupResultV1> run = await harness.RunDefaultAsync(TicketTestData.Input(_twoGroups), TestContext.Current.CancellationToken);

		// Assert
		TicketDedupResultV1 result = run.Result;
		Assert.False(result.Succeeded);
		Assert.Equal(["INC20", "INC21"], result.Resolutions.Select(static outcome => outcome.Id));
		TicketResolveOutcomeV1 missing = result.Resolutions[1];
		Assert.Equal(TicketResolveStatus.Failed, missing.Status);
		Assert.Contains("no outcome", missing.Error, StringComparison.Ordinal);
	}

	#endregion
}
