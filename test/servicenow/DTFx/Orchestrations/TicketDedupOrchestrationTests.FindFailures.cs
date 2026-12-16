// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using GoldBull.ServiceNow.DTFx.Harness;

namespace GoldBull.ServiceNow.DTFx.Orchestrations;

public sealed partial class TicketDedupOrchestrationTests
{
	#region Find failures

	/// <summary>
	/// Verifies that a find that keeps failing ends as a failed result, not a faulted orchestration, after the retries the policy allows, and that nothing is resolved.
	/// </summary>
	[Fact]
	public async Task Run_WhenTheFindFails_ReportsFindFailedAfterTheRetries()
	{
		// Arrange
		await using TicketDedupOrchestrationHarness harness = await TicketDedupOrchestrationHarness.StartAsync();
		harness.Default.OnFind = (_, _) => throw new TimeoutException("the product is unreachable");
		TicketDedupInputV1 input = TicketTestData.Input(_twoGroups) with { Retry = _fastRetry };

		// Act
		HarnessRun<TicketDedupResultV1> run = await harness.RunDefaultAsync(input, TestContext.Current.CancellationToken);

		// Assert
		Assert.Equal(OrchestrationStatus.Completed, run.State.OrchestrationStatus);
		TicketDedupResultV1 result = run.Result;
		Assert.False(result.Succeeded);
		Assert.Equal(ServiceNowDTFxConstants.ERROR_FIND_FAILED, result.ErrorCode);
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
		await using TicketDedupOrchestrationHarness harness = await TicketDedupOrchestrationHarness.StartAsync();
		harness.Default.OnFind = (_, _) => throw new TimeoutException("the product is unreachable");
		TicketDedupInputV1 input = TicketTestData.Input("g1") with { Retry = new TicketRetryPolicyV1 { MaxAttempts = 1 } };

		// Act
		HarnessRun<TicketDedupResultV1> run = await harness.RunDefaultAsync(input, TestContext.Current.CancellationToken);

		// Assert
		Assert.Equal(ServiceNowDTFxConstants.ERROR_FIND_FAILED, run.Result.ErrorCode);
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
		await using TicketDedupOrchestrationHarness harness = await TicketDedupOrchestrationHarness.StartAsync();
		harness.Default.OnFind = (_, _) => kind == "argument" ? throw new ArgumentException("the request is not valid") : throw new InvalidOperationException("the rule cannot be evaluated");
		TicketDedupInputV1 input = TicketTestData.Input("g1") with { Retry = new TicketRetryPolicyV1 { MaxAttempts = 3, FirstInterval = TimeSpan.FromMilliseconds(20), BackoffCoefficient = 1.0, MaxInterval = TimeSpan.FromMilliseconds(20) } };

		// Act
		HarnessRun<TicketDedupResultV1> run = await harness.RunDefaultAsync(input, TestContext.Current.CancellationToken);

		// Assert
		Assert.Equal(ServiceNowDTFxConstants.ERROR_FIND_FAILED, run.Result.ErrorCode);
		Assert.Single(harness.Default.FindRequests);
	}

	/// <summary>
	/// Verifies that a find cut short by the ticket limit of a group returns the partial map and resolves nothing, also when a resolution is set.
	/// </summary>
	[Fact]
	public async Task Run_WhenAGroupIsTruncated_ReturnsThePartialMapWithoutResolving()
	{
		// Arrange
		await using TicketDedupOrchestrationHarness harness = await TicketDedupOrchestrationHarness.StartAsync();
		harness.Default.OnFind = (_, _) => OneMatch(_twoGroups, "g2", "INC20") with
		{
			Groups = [new TicketDedupGroupSummaryV1("g1", 0, 501, false, 1, 0), new TicketDedupGroupSummaryV1("g2", 1, 500, true, 0, 1)],
		};

		// Act
		HarnessRun<TicketDedupResultV1> run = await harness.RunDefaultAsync(TicketTestData.Input(_twoGroups), TestContext.Current.CancellationToken);

		// Assert
		TicketDedupResultV1 result = run.Result;
		Assert.False(result.Succeeded);
		Assert.Equal(ServiceNowDTFxConstants.ERROR_FIND_TRUNCATED, result.ErrorCode);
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
		await using TicketDedupOrchestrationHarness harness = await TicketDedupOrchestrationHarness.StartAsync();
		harness.Default.OnFind = (_, _) => OneMatch(_twoGroups, "g2", "INC20") with { Comparisons = 2_000_000, ComparisonsTruncated = true };

		// Act
		HarnessRun<TicketDedupResultV1> run = await harness.RunDefaultAsync(TicketTestData.Input(_twoGroups) with { DryRun = dryRun }, TestContext.Current.CancellationToken);

		// Assert
		TicketDedupResultV1 result = run.Result;
		Assert.False(result.Succeeded);
		Assert.Equal(ServiceNowDTFxConstants.ERROR_FIND_TRUNCATED, result.ErrorCode);
		Assert.Contains("comparison budget", result.Error, StringComparison.Ordinal);
		Assert.Equal(dryRun, result.DryRun);
		Assert.NotEmpty(result.Duplicates);
		Assert.Empty(harness.Default.ResolveRequests);
	}

	#endregion
}
