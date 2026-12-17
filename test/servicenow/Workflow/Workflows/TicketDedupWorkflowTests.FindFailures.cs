// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Text.Encodings.Web;

using GoldBull.ServiceNow.Workflow.Harness;

namespace GoldBull.ServiceNow.Workflow.Workflows;

public sealed partial class TicketDedupWorkflowTests
{
	#region Find failures

	/// <summary>
	/// Verifies that a find that keeps failing ends as a failed result, not a faulted workflow, after the retries the policy allows, and that nothing is resolved.
	/// </summary>
	[Fact]
	public async Task Run_WhenTheFindFails_ReportsFindFailedAfterTheRetries()
	{
		// Arrange
		await using TicketDedupWorkflowHarness harness = TicketDedupWorkflowHarness.Start();
		harness.Default.OnFind = (_, _) => throw new TimeoutException("the product is unreachable");
		TicketDedupInputV1 input = TicketTestData.Input(_twoGroups) with { Retry = _fastRetry };

		// Act
		HarnessRun<TicketDedupResultV1> run = await harness.RunDefaultAsync(input, TestContext.Current.CancellationToken);

		// Assert
		Assert.Equal(WorkflowStatus.Completed, run.Status);
		TicketDedupResultV1 result = run.Result;
		Assert.False(result.Succeeded);
		Assert.Equal(ServiceNowWorkflowConstants.ERROR_FIND_FAILED, result.ErrorCode);
		Assert.Contains("unreachable", result.Error, StringComparison.Ordinal);
		Assert.Equal(TicketDedupScope.CrossGroup, result.EffectiveScope);
		Assert.Empty(result.Duplicates);
		Assert.Equal(2, harness.Default.FindRequests.Count);
		Assert.Empty(harness.Default.ResolveRequests);
	}

	/// <summary>
	/// Verifies that a policy of one attempt calls the find once.
	/// </summary>
	[Fact]
	public async Task Run_WithOneAttempt_CallsTheFindOnce()
	{
		// Arrange
		await using TicketDedupWorkflowHarness harness = TicketDedupWorkflowHarness.Start();
		harness.Default.OnFind = (_, _) => throw new TimeoutException("the product is unreachable");
		TicketDedupInputV1 input = TicketTestData.Input("g1") with { Retry = new TicketRetryPolicyV1 { MaxAttempts = 1 } };

		// Act
		HarnessRun<TicketDedupResultV1> run = await harness.RunDefaultAsync(input, TestContext.Current.CancellationToken);

		// Assert
		Assert.Equal(ServiceNowWorkflowConstants.ERROR_FIND_FAILED, run.Result.ErrorCode);
		Assert.Single(harness.Default.FindRequests);
	}

	/// <summary>
	/// Verifies that a find that fails the same way every time, because it refused the request or cannot evaluate the rule, is not retried.
	/// </summary>
	/// <param name="kind">Which failure the find throws.</param>
	[Theory]
	[InlineData("argument")]
	[InlineData("invalid-operation")]
	public async Task Run_WhenTheFindFailsDeterministically_DoesNotRetry(string kind)
	{
		// Arrange
		await using TicketDedupWorkflowHarness harness = TicketDedupWorkflowHarness.Start();
		harness.Default.OnFind = (_, _) => kind == "argument" ? throw new ArgumentException("the request is not valid") : throw new InvalidOperationException("the rule cannot be evaluated");
		TicketDedupInputV1 input = TicketTestData.Input("g1") with { Retry = new TicketRetryPolicyV1 { MaxAttempts = 3, FirstInterval = TimeSpan.FromMilliseconds(20), BackoffCoefficient = 1.0, MaxInterval = TimeSpan.FromMilliseconds(20) } };

		// Act
		HarnessRun<TicketDedupResultV1> run = await harness.RunDefaultAsync(input, TestContext.Current.CancellationToken);

		// Assert
		Assert.Equal(ServiceNowWorkflowConstants.ERROR_FIND_FAILED, run.Result.ErrorCode);
		Assert.Single(harness.Default.FindRequests);
	}

	/// <summary>
	/// Verifies that the retry decision follows the failure category the engine records for the exception a find step threw: transient, dependency and unknown failures, and a cancellation the
	/// step did not request (an HTTP timeout reaches the step as a <see cref="TaskCanceledException"/>), are retried up to the
	/// attempts the policy allows, whereas a caller or configuration error (an argument, invalid-operation, format, or missing-key failure, also a subclass of one) is not.
	/// </summary>
	/// <param name="exceptionType">The type of exception the find throws.</param>
	/// <param name="expectedCalls">How many times the find is expected to be called.</param>
	[Theory]
	[InlineData(typeof(TimeoutException), 3)]
	[InlineData(typeof(TaskCanceledException), 3)]
	[InlineData(typeof(HttpRequestException), 3)]
	[InlineData(typeof(IOException), 3)]
	[InlineData(typeof(NotSupportedException), 3)]
	[InlineData(typeof(FormatException), 1)]
	[InlineData(typeof(KeyNotFoundException), 1)]
	[InlineData(typeof(ArgumentOutOfRangeException), 1)]
	[InlineData(typeof(ObjectDisposedException), 1)]
	public async Task Run_WhenTheFindFails_RetriesAccordingToTheFailureCategory(Type exceptionType, int expectedCalls)
	{
		// Arrange
		await using TicketDedupWorkflowHarness harness = TicketDedupWorkflowHarness.Start();
		harness.Default.OnFind = (_, _) => throw (Exception)Activator.CreateInstance(exceptionType, "the product refused")!;
		TicketDedupInputV1 input = TicketTestData.Input("g1") with { Retry = new TicketRetryPolicyV1 { MaxAttempts = 3, FirstInterval = TimeSpan.FromMilliseconds(20), BackoffCoefficient = 1.0, MaxInterval = TimeSpan.FromMilliseconds(20) } };

		// Act
		HarnessRun<TicketDedupResultV1> run = await harness.RunDefaultAsync(input, TestContext.Current.CancellationToken);

		// Assert
		Assert.Equal(WorkflowStatus.Completed, run.Status);
		Assert.Equal(ServiceNowWorkflowConstants.ERROR_FIND_FAILED, run.Result.ErrorCode);
		Assert.Contains("the product refused", run.Result.Error, StringComparison.Ordinal);
		Assert.Equal(expectedCalls, harness.Default.FindRequests.Count);
	}

	/// <summary>
	/// Verifies that a find step that declares its own failure non-retriable, or whose failure wraps a caller or configuration error, is not retried although its outer failure is of a kind
	/// that would be.
	/// </summary>
	/// <param name="kind">Which failure the find throws.</param>
	[Theory]
	[InlineData("explicit-flag")]
	[InlineData("wrapped-caller-error")]
	public async Task Run_WhenTheFindReportsANonRetriableFailure_DoesNotRetry(string kind)
	{
		// Arrange
		await using TicketDedupWorkflowHarness harness = TicketDedupWorkflowHarness.Start();
		harness.Default.OnFind = (_, _) => throw (kind == "explicit-flag"
			? new StepFailureException("the quota is exhausted", new FailureDetails(typeof(HttpRequestException).FullName!, "the quota is exhausted", isNonRetriable: true, category: FailureCategory.Transient))
			: new StepFailureException("the product refused", new FailureDetails(typeof(HttpRequestException).FullName!, "the product refused", innerFailure: new FailureDetails(new ArgumentException("the request is not valid")), category: FailureCategory.Transient)));
		TicketDedupInputV1 input = TicketTestData.Input("g1") with { Retry = new TicketRetryPolicyV1 { MaxAttempts = 3, FirstInterval = TimeSpan.FromMilliseconds(20), BackoffCoefficient = 1.0, MaxInterval = TimeSpan.FromMilliseconds(20) } };

		// Act
		HarnessRun<TicketDedupResultV1> run = await harness.RunDefaultAsync(input, TestContext.Current.CancellationToken);

		// Assert
		Assert.Equal(ServiceNowWorkflowConstants.ERROR_FIND_FAILED, run.Result.ErrorCode);
		Assert.Single(harness.Default.FindRequests);
	}

	/// <summary>
	/// Verifies that the default retry policy waits five seconds, then ten, between the three attempts of a find, and that the harness's virtual clock spends none of that time.
	/// </summary>
	[Fact]
	public async Task Run_WithTheDefaultRetryPolicy_BacksOffOnTheVirtualClock()
	{
		// Arrange
		await using TicketDedupWorkflowHarness harness = TicketDedupWorkflowHarness.Start();
		harness.Default.OnFind = (_, _) => throw new TimeoutException("the product is unreachable");
		Stopwatch stopwatch = Stopwatch.StartNew();

		// Act
		HarnessRun<TicketDedupResultV1> run = await harness.RunDefaultAsync(TicketTestData.Input("g1"), TestContext.Current.CancellationToken);
		stopwatch.Stop();

		// Assert
		Assert.Equal(ServiceNowWorkflowConstants.ERROR_FIND_FAILED, run.Result.ErrorCode);
		Assert.Equal(3, harness.Default.FindRequests.Count);
		Assert.Equal(
			[TimeSpan.FromSeconds(5), TimeSpan.FromSeconds(10)],
			harness.GetHistory(run.Instance).OfType<TimerCreatedRecord>().Select(static timer => timer.FireAt - timer.Timestamp));
		Assert.True(stopwatch.Elapsed < TimeSpan.FromSeconds(5), $"The run took {stopwatch.Elapsed}, so the harness waited in real time.");
	}

	/// <summary>
	/// Verifies that a find cut short by the ticket limit of a group returns the partial map and resolves nothing, also when a resolution is set.
	/// </summary>
	[Fact]
	public async Task Run_WhenAGroupIsTruncated_ReturnsThePartialMapWithoutResolving()
	{
		// Arrange
		await using TicketDedupWorkflowHarness harness = TicketDedupWorkflowHarness.Start();
		harness.Default.OnFind = (_, _) => OneMatch(_twoGroups, "g2", "INC20") with
		{
			Groups = [new TicketDedupGroupSummaryV1("g1", 0, 501, false, 1, 0), new TicketDedupGroupSummaryV1("g2", 1, 500, true, 0, 1)],
		};

		// Act
		HarnessRun<TicketDedupResultV1> run = await harness.RunDefaultAsync(TicketTestData.Input(_twoGroups), TestContext.Current.CancellationToken);

		// Assert
		TicketDedupResultV1 result = run.Result;
		Assert.False(result.Succeeded);
		Assert.Equal(ServiceNowWorkflowConstants.ERROR_FIND_TRUNCATED, result.ErrorCode);
		Assert.Contains("g2", result.Error, StringComparison.Ordinal);
		Assert.Contains("MaxTicketsPerGroup", result.Error, StringComparison.Ordinal);
		Assert.Equal(["INC20"], result.Duplicates["g1"]["INC1"]["g2"].Select(static ticket => ticket.Id));
		Assert.Equal(2, result.Groups.Count);
		Assert.Empty(result.Resolutions);
		Assert.Empty(harness.Default.ResolveRequests);
	}

	/// <summary>
	/// Verifies that a find that used up the comparison budget returns the partial map and resolves nothing, and that a dry run reports the same.
	/// </summary>
	/// <param name="dryRun">Whether the run is a dry run.</param>
	[Theory]
	[InlineData(false)]
	[InlineData(true)]
	public async Task Run_WhenTheComparisonBudgetIsUsedUp_ReturnsThePartialMapWithoutResolving(bool dryRun)
	{
		// Arrange
		await using TicketDedupWorkflowHarness harness = TicketDedupWorkflowHarness.Start();
		harness.Default.OnFind = (_, _) => OneMatch(_twoGroups, "g2", "INC20") with { Comparisons = 2_000_000, ComparisonsTruncated = true };

		// Act
		HarnessRun<TicketDedupResultV1> run = await harness.RunDefaultAsync(TicketTestData.Input(_twoGroups) with { DryRun = dryRun }, TestContext.Current.CancellationToken);

		// Assert
		TicketDedupResultV1 result = run.Result;
		Assert.False(result.Succeeded);
		Assert.Equal(ServiceNowWorkflowConstants.ERROR_FIND_TRUNCATED, result.ErrorCode);
		Assert.Contains("comparison budget", result.Error, StringComparison.Ordinal);
		Assert.Equal(dryRun, result.DryRun);
		Assert.NotEmpty(result.Duplicates);
		Assert.Empty(harness.Default.ResolveRequests);
	}

	#endregion
}
