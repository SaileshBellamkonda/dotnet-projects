// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Text.Encodings.Web;

using GoldBull.ServiceNow.Workflow.Harness;

namespace GoldBull.ServiceNow.Workflow.Workflows;

/// <summary>
/// Runs the ticket-dedup workflow against fake steps on the replay harness: every turn replays the whole history from scratch on a virtual clock, so a body that took a different
/// decision on a later turn than on an earlier one fails the run with a non-determinism error instead of slipping through.
/// </summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class TicketDedupWorkflowTests
{
	private static readonly string[] _twoGroups = ["g1", "g2"];

	/// <summary>A retry policy of two attempts a few milliseconds apart.</summary>
	private static readonly TicketRetryPolicyV1 _fastRetry = new()
	{
		MaxAttempts = 2,
		FirstInterval = TimeSpan.FromMilliseconds(20),
		BackoffCoefficient = 1.0,
		MaxInterval = TimeSpan.FromMilliseconds(20),
	};

	private static TicketRecordV1 Ticket(string id, string group)
		=> new(id, "sys-" + id, group) { Fields = new Dictionary<string, string?> { ["short_description"] = "same" } };

	private static TicketDuplicateFindResultV1 OneMatch(string[] groups, string duplicateGroup, params string[] duplicateIds)
		=> FakeTicketDedupClient.Found(groups, (groups[0], Ticket("INC1", groups[0]), duplicateGroup, [.. duplicateIds.Select(id => Ticket(id, duplicateGroup))]));

	#region Resolution

	/// <summary>
	/// Verifies the default flow: the duplicates are found with the resolved scope, then resolved in one batch, and the result lists everything.
	/// </summary>
	[Fact]
	public async Task Run_ByDefault_FindsThenResolvesEveryDuplicateInOneBatch()
	{
		// Arrange
		await using TicketDedupWorkflowHarness harness = TicketDedupWorkflowHarness.Start();
		harness.Default.OnFind = (_, _) => OneMatch(_twoGroups, "g2", "INC20", "INC21");
		TicketDedupInputV1 input = TicketTestData.Input(_twoGroups);

		// Act
		HarnessRun<TicketDedupResultV1> run = await harness.RunDefaultAsync(input, TestContext.Current.CancellationToken);

		// Assert
		TicketDedupResultV1 result = run.Result;
		Assert.True(result.Succeeded);
		Assert.False(result.DryRun);
		Assert.Null(result.ErrorCode);
		Assert.Equal(TicketDedupScope.CrossGroup, result.EffectiveScope);
		Assert.Equal(["INC1"], result.Primaries.Keys);
		Assert.Equal(["INC20", "INC21"], result.Duplicates["g1"]["INC1"]["g2"].Select(static ticket => ticket.Id));
		Assert.Equal(["INC20", "INC21"], result.Resolutions.Select(static outcome => outcome.Id));
		Assert.All(result.Resolutions, static outcome =>
		{
			Assert.Equal(TicketResolveStatus.Resolved, outcome.Status);
			Assert.Equal("INC1", outcome.PrimaryId);
		});

		TicketDuplicateFindRequestV1 find = Assert.Single(harness.Default.FindRequests);
		Assert.Equal(TicketDedupScope.CrossGroup, find.Scope);
		Assert.Equal(_twoGroups, find.AssignmentGroups);
		TicketDuplicateResolveRequestV1 resolve = Assert.Single(harness.Default.ResolveRequests);
		Assert.Equal("incident", resolve.TicketType);
		Assert.Equal(["INC20", "INC21"], resolve.Items.Select(static item => item.Duplicate.Id));
		Assert.Equal(input.Resolution!.Fields, resolve.Resolution.Fields);
	}

	/// <summary>
	/// Verifies that a primary without duplicates is reported by the run and is not resolved.
	/// </summary>
	[Fact]
	public async Task Run_WithAPrimaryWithoutDuplicates_ReportsItAndResolvesOnlyTheDuplicates()
	{
		// Arrange
		await using TicketDedupWorkflowHarness harness = TicketDedupWorkflowHarness.Start();
		harness.Default.OnFind = (_, _) =>
		{
			TicketDuplicateFindResultV1 found = OneMatch(_twoGroups, "g2", "INC20");
			found.Primaries["INC9"] = Ticket("INC9", "g2");
			return found;
		};

		// Act
		HarnessRun<TicketDedupResultV1> run = await harness.RunDefaultAsync(TicketTestData.Input(_twoGroups), TestContext.Current.CancellationToken);

		// Assert
		Assert.Equal(["INC1", "INC9"], run.Result.Primaries.Keys.Order(StringComparer.Ordinal));
		TicketDuplicateResolveItemV1 item = Assert.Single(Assert.Single(harness.Default.ResolveRequests).Items);
		Assert.Equal(("INC20", "INC1"), (item.Duplicate.Id, item.Primary.Id));
		Assert.Equal(["INC20"], run.Result.Resolutions.Select(static outcome => outcome.Id));
	}

	/// <summary>
	/// Verifies that the effective scope is decided by the number of groups unless the caller names one, and that the result echoes the scope that was used.
	/// </summary>
	/// <param name="groupCount">The number of assignment groups.</param>
	/// <param name="scope">The explicit scope, or <see langword="null"/> for the default.</param>
	/// <param name="expected">The scope the run is expected to use.</param>
	[Theory]
	[InlineData(1, null, TicketDedupScope.WithinGroup)]
	[InlineData(2, null, TicketDedupScope.CrossGroup)]
	[InlineData(3, null, TicketDedupScope.CrossGroup)]
	[InlineData(1, TicketDedupScope.All, TicketDedupScope.All)]
	[InlineData(3, TicketDedupScope.WithinGroup, TicketDedupScope.WithinGroup)]
	public async Task Run_EchoesTheEffectiveScope(int groupCount, TicketDedupScope? scope, TicketDedupScope expected)
	{
		// Arrange
		await using TicketDedupWorkflowHarness harness = TicketDedupWorkflowHarness.Start();
		TicketDedupInputV1 input = TicketTestData.Input([.. Enumerable.Range(1, groupCount).Select(static index => "g" + index.ToString(CultureInfo.InvariantCulture))]) with { Scope = scope };

		// Act
		HarnessRun<TicketDedupResultV1> run = await harness.RunDefaultAsync(input, TestContext.Current.CancellationToken);

		// Assert
		Assert.Equal(expected, run.Result.EffectiveScope);
		Assert.Equal(expected, Assert.Single(harness.Default.FindRequests).Scope);
	}

	/// <summary>
	/// Verifies that a dry run reports the duplicates, resolves nothing, and needs no resolution.
	/// </summary>
	[Fact]
	public async Task Run_WithDryRun_ReportsDuplicatesAndResolvesNothing()
	{
		// Arrange
		await using TicketDedupWorkflowHarness harness = TicketDedupWorkflowHarness.Start();
		harness.Default.OnFind = (_, _) => OneMatch(_twoGroups, "g2", "INC20");
		TicketDedupInputV1 input = TicketTestData.Input(_twoGroups) with { DryRun = true, Resolution = null };

		// Act
		HarnessRun<TicketDedupResultV1> run = await harness.RunDefaultAsync(input, TestContext.Current.CancellationToken);

		// Assert
		TicketDedupResultV1 result = run.Result;
		Assert.True(result.Succeeded);
		Assert.True(result.DryRun);
		Assert.Equal(["INC20"], result.Duplicates["g1"]["INC1"]["g2"].Select(static ticket => ticket.Id));
		Assert.Empty(result.Resolutions);
		Assert.Empty(harness.Default.ResolveRequests);
	}

	/// <summary>
	/// Verifies that a run that finds no duplicate resolves nothing and succeeds.
	/// </summary>
	[Fact]
	public async Task Run_WithoutDuplicates_ResolvesNothing()
	{
		// Arrange
		await using TicketDedupWorkflowHarness harness = TicketDedupWorkflowHarness.Start();

		// Act
		HarnessRun<TicketDedupResultV1> run = await harness.RunDefaultAsync(TicketTestData.Input("g1"), TestContext.Current.CancellationToken);

		// Assert
		Assert.True(run.Result.Succeeded);
		Assert.Empty(run.Result.Duplicates);
		Assert.Empty(run.Result.Resolutions);
		Assert.Empty(harness.Default.ResolveRequests);
	}

	/// <summary>
	/// Verifies that the batch size is honored: five duplicates with a batch size of two go out in batches of two, two, and one, in a fixed order.
	/// </summary>
	[Fact]
	public async Task Run_WithABatchSize_SendsTheDuplicatesInBatchesInOrder()
	{
		// Arrange
		await using TicketDedupWorkflowHarness harness = TicketDedupWorkflowHarness.Start();
		harness.Default.OnFind = (_, _) => OneMatch(_twoGroups, "g2", "INC20", "INC21", "INC22", "INC23", "INC24");
		TicketDedupInputV1 input = TicketTestData.Input(_twoGroups) with { ResolveBatchSize = 2 };

		// Act
		HarnessRun<TicketDedupResultV1> run = await harness.RunDefaultAsync(input, TestContext.Current.CancellationToken);

		// Assert
		Assert.True(run.Result.Succeeded);
		Assert.Equal([2, 2, 1], harness.Default.ResolveRequests.Select(static request => request.Items.Count));
		Assert.Equal(["INC20", "INC21", "INC22", "INC23", "INC24"], harness.Default.ResolveRequests.SelectMany(static request => request.Items).Select(static item => item.Duplicate.Id));
		Assert.Equal(["INC20", "INC21", "INC22", "INC23", "INC24"], run.Result.Resolutions.Select(static outcome => outcome.Id));
	}

	/// <summary>
	/// Verifies that duplicates are ordered by the order of their primary's group, not by the order the find listed the groups in.
	/// </summary>
	[Fact]
	public async Task Run_OrdersTheDuplicatesByTheGroupOfTheirPrimary()
	{
		// Arrange
		string[] groups = ["g1", "g2", "g3"];
		await using TicketDedupWorkflowHarness harness = TicketDedupWorkflowHarness.Start();
		harness.Default.OnFind = (_, _) => FakeTicketDedupClient.Found(
			groups,
			("g2", Ticket("INC2", "g2"), "g3", [Ticket("INC30", "g3")]),
			("g1", Ticket("INC1", "g1"), "g3", [Ticket("INC31", "g3")]),
			("g1", Ticket("INC1", "g1"), "g2", [Ticket("INC21", "g2")]));

		// Act
		HarnessRun<TicketDedupResultV1> run = await harness.RunDefaultAsync(TicketTestData.Input(groups), TestContext.Current.CancellationToken);

		// Assert
		Assert.True(run.Result.Succeeded);
		Assert.Equal(["INC21", "INC31", "INC30"], harness.Default.ResolveRequests.SelectMany(static request => request.Items).Select(static item => item.Duplicate.Id));
	}

	#endregion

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

	#region Invalid input

	/// <summary>
	/// Verifies that an invalid input faults the workflow before any step is scheduled.
	/// </summary>
	/// <param name="kind">Which input defect to build.</param>
	[Theory]
	[InlineData("no-groups")]
	[InlineData("no-rule")]
	[InlineData("bad-rule")]
	[InlineData("unknown-operator")]
	[InlineData("no-resolution")]
	[InlineData("bad-placeholder")]
	[InlineData("cross-group-single")]
	[InlineData("bad-batch")]
	public async Task Run_WithAnInvalidInput_FaultsBeforeAnyStepRuns(string kind)
	{
		// Arrange
		await using TicketDedupWorkflowHarness harness = TicketDedupWorkflowHarness.Start();
		TicketDedupInputV1 valid = TicketTestData.Input(_twoGroups);
		TicketDedupInputV1 input = kind switch
		{
			"no-groups" => valid with { AssignmentGroups = [] },
			"no-rule" => valid with { ComparisonRule = null! },
			"bad-rule" => valid with { ComparisonRule = TicketTestData.Rule("""{"a":1,"b":2}""") },
			"unknown-operator" => valid with { ComparisonRule = TicketTestData.Rule("""{"nope":[1,2]}""") },
			"no-resolution" => valid with { Resolution = null },
			"bad-placeholder" => valid with { Resolution = new TicketResolutionV1(new Dictionary<string, string> { ["close_notes"] = "see {primary.nope}" }) },
			"cross-group-single" => TicketTestData.Input("g1") with { Scope = TicketDedupScope.CrossGroup },
			"bad-batch" => valid with { ResolveBatchSize = 0 },
			_ => throw new ArgumentOutOfRangeException(nameof(kind)),
		};

		// Act
		HarnessRun<TicketDedupResultV1> run = await harness.RunDefaultAsync(input, TestContext.Current.CancellationToken);

		// Assert
		Assert.Equal(WorkflowStatus.Failed, run.Status);
		Assert.Null(run.Output);
		Assert.Empty(harness.Default.FindRequests);
		Assert.Empty(harness.Default.ResolveRequests);
	}

	/// <summary>
	/// Verifies that a run without a resolution names what is missing, instead of closing tickets with a default.
	/// </summary>
	[Fact]
	public async Task Run_WithoutAResolution_SaysSo()
	{
		// Arrange
		await using TicketDedupWorkflowHarness harness = TicketDedupWorkflowHarness.Start();

		// Act
		HarnessRun<TicketDedupResultV1> run = await harness.RunDefaultAsync(TicketTestData.Input(_twoGroups) with { Resolution = null }, TestContext.Current.CancellationToken);

		// Assert
		Assert.Equal(WorkflowStatus.Failed, run.Status);
		Assert.Contains("resolution", run.FailureDetails!.ErrorMessage, StringComparison.OrdinalIgnoreCase);
	}

	#endregion

	#region Routing

	/// <summary>
	/// Verifies that a service key sends both steps to the ITSM instance it names, and nothing to the others.
	/// </summary>
	[Fact]
	public async Task Run_WithAServiceKey_RoutesBothStepsToThatInstance()
	{
		// Arrange
		HarnessOptions options = new();
		options.ServiceKeys.AddRange(["prod", "test"]);
		await using TicketDedupWorkflowHarness harness = TicketDedupWorkflowHarness.Start(options);
		harness.Clients["prod"].OnFind = (_, _) => OneMatch(_twoGroups, "g2", "INC20");
		TicketDedupInputV1 input = TicketTestData.Input(_twoGroups) with { ServiceKey = "prod" };

		// Act
		HarnessRun<TicketDedupResultV1> run = await harness.RunDefaultAsync(input, TestContext.Current.CancellationToken);

		// Assert
		Assert.True(run.Result.Succeeded);
		Assert.Single(harness.Clients["prod"].FindRequests);
		Assert.Single(harness.Clients["prod"].ResolveRequests);
		Assert.Empty(harness.Clients["test"].FindRequests);
		Assert.Empty(harness.Clients["test"].ResolveRequests);
		Assert.Empty(harness.Default.FindRequests);
		Assert.Empty(harness.Default.ResolveRequests);
	}

	/// <summary>
	/// Verifies that a run without a service key uses the default instance and leaves the keyed ones alone.
	/// </summary>
	[Fact]
	public async Task Run_WithoutAServiceKey_UsesTheDefaultInstance()
	{
		// Arrange
		HarnessOptions options = new();
		options.ServiceKeys.Add("prod");
		await using TicketDedupWorkflowHarness harness = TicketDedupWorkflowHarness.Start(options);
		harness.Default.OnFind = (_, _) => OneMatch(_twoGroups, "g2", "INC20");

		// Act
		HarnessRun<TicketDedupResultV1> run = await harness.RunDefaultAsync(TicketTestData.Input(_twoGroups), TestContext.Current.CancellationToken);

		// Assert
		Assert.True(run.Result.Succeeded);
		Assert.Single(harness.Default.FindRequests);
		Assert.Single(harness.Default.ResolveRequests);
		Assert.Empty(harness.Clients["prod"].FindRequests);
	}

	#endregion

	#region A derived workflow

	private static HarnessOptions ImportOptions(FakeImportSteps import)
	{
		HarnessOptions options = new()
		{
			ConfigureServices = services => services.AddKeyedSingleton<ITestImportSteps>(ImportDedupTestWorkflow.IMPORT_KEY, import),
			ConfigureWorker = builder =>
			{
				_ = builder.AddITSMTicketDedupWorkflow<ImportDedupTestWorkflow>();
				_ = builder.AddAnnotatedStepsFromInterface<ITestImportSteps>(ImportDedupTestWorkflow.IMPORT_KEY);
			},
		};
		return options;
	}

	/// <summary>
	/// Verifies that a workflow derived from the public base, with its own input type, name, version, and resolution check, runs next to the default one: the find goes through the standard
	/// steps, the resolution through its own step, and the default resolve step is never called.
	/// </summary>
	[Fact]
	public async Task Run_OfADerivedWorkflow_ResolvesThroughItsOwnStep()
	{
		// Arrange
		FakeImportSteps import = new();
		await using TicketDedupWorkflowHarness harness = TicketDedupWorkflowHarness.Start(ImportOptions(import));
		harness.Default.OnFind = (_, _) => OneMatch(_twoGroups, "g2", "INC20", "INC21");
		ImportDedupInputV1 input = new("incident", _twoGroups, TicketTestData.Rule(TicketTestData.EQUAL_TITLES_RULE), "u_dedup_staging");

		// Act
		HarnessRun<TicketDedupResultV1> run = await harness.RunAsync<TicketDedupResultV1>(ImportDedupTestWorkflow.NAME, "V1", input, TestContext.Current.CancellationToken);

		// Assert
		TicketDedupResultV1 result = run.Result;
		Assert.True(result.Succeeded);
		Assert.Equal(["INC20", "INC21"], result.Resolutions.Select(static outcome => outcome.Id));
		TestImportRequestV1 request = Assert.Single(import.Requests);
		Assert.Equal("u_dedup_staging", request.StagingTable);
		Assert.Equal(["INC20", "INC21"], request.TicketIds);
		Assert.Single(harness.Default.FindRequests);
		Assert.Empty(harness.Default.ResolveRequests);
	}

	/// <summary>
	/// Verifies that the overridden resolution check replaces the default one: the run needs a staging table and no resolution, and a blank table faults the run before any step.
	/// </summary>
	[Fact]
	public async Task Run_OfADerivedWorkflow_UsesItsOwnResolutionCheck()
	{
		// Arrange
		FakeImportSteps import = new();
		await using TicketDedupWorkflowHarness harness = TicketDedupWorkflowHarness.Start(ImportOptions(import));
		ImportDedupInputV1 input = new("incident", _twoGroups, TicketTestData.Rule(TicketTestData.EQUAL_TITLES_RULE), " ");

		// Act
		HarnessRun<TicketDedupResultV1> run = await harness.RunAsync<TicketDedupResultV1>(ImportDedupTestWorkflow.NAME, "V1", input, TestContext.Current.CancellationToken);

		// Assert
		Assert.Equal(WorkflowStatus.Failed, run.Status);
		Assert.Contains("StagingTable", run.FailureDetails!.ErrorMessage, StringComparison.Ordinal);
		Assert.Empty(harness.Default.FindRequests);
		Assert.Empty(import.Requests);
	}

	/// <summary>
	/// Verifies that a dry run of a derived workflow does not call its resolution or its resolution check.
	/// </summary>
	[Fact]
	public async Task Run_OfADerivedWorkflow_WithDryRun_ResolvesNothing()
	{
		// Arrange
		FakeImportSteps import = new();
		await using TicketDedupWorkflowHarness harness = TicketDedupWorkflowHarness.Start(ImportOptions(import));
		harness.Default.OnFind = (_, _) => OneMatch(_twoGroups, "g2", "INC20");
		ImportDedupInputV1 input = new("incident", _twoGroups, TicketTestData.Rule(TicketTestData.EQUAL_TITLES_RULE), string.Empty) { DryRun = true };

		// Act
		HarnessRun<TicketDedupResultV1> run = await harness.RunAsync<TicketDedupResultV1>(ImportDedupTestWorkflow.NAME, "V1", input, TestContext.Current.CancellationToken);

		// Assert
		Assert.True(run.Result.Succeeded);
		Assert.Empty(import.Requests);
		Assert.Empty(harness.Default.ResolveRequests);
	}

	#endregion

	#region Serialization boundary

	private const string DATE_SHAPED_RULE = """{"and":[{"==":[{"var":"primary.opened_at"},"2026-01-01T10:00:00+05:30"]},{"==":[{"var":"primary.score"},1.10]}]}""";

	/// <summary>Writes JSON without escaping <c>+</c> and other characters the default encoder rewrites, so the text of a rule can be compared as written.</summary>
	private static readonly JsonSerializerOptions _relaxedEscaping = new() { Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping };

	/// <summary>
	/// Verifies that the literals of the rule reach the find step as the caller wrote them: V1's converter rewrote a date-shaped string literal to its UTC form and <c>1.10</c> to <c>1.1</c>
	/// on the way in, whereas the workflow serializer keeps JSON text verbatim, so the rule the step receives is the rule the caller built.
	/// </summary>
	[Fact]
	public async Task Run_WithDateShapedLiteralsInTheRule_DeliversThemVerbatimToTheFindStep()
	{
		// Arrange
		await using TicketDedupWorkflowHarness harness = TicketDedupWorkflowHarness.Start();
		TicketDedupInputV1 input = TicketTestData.Input("g1") with { ComparisonRule = TicketTestData.Rule(DATE_SHAPED_RULE) };

		// Act
		HarnessRun<TicketDedupResultV1> run = await harness.RunDefaultAsync(input, TestContext.Current.CancellationToken);

		// Assert
		Assert.True(run.Result.Succeeded);
		TicketDuplicateFindRequestV1 find = Assert.Single(harness.Default.FindRequests);
		Assert.Equal(DATE_SHAPED_RULE, input.ComparisonRule.ToJsonString(_relaxedEscaping));
		Assert.Equal(DATE_SHAPED_RULE, find.ComparisonRule.ToJsonString(_relaxedEscaping));
	}

	/// <summary>
	/// Verifies, through the real step binding of the engine, that a date-shaped string in the request of a step reaches it byte for byte: the value of a resolution field that
	/// looks like a date (a ServiceNow date column) is not read as a date and written back in another form.
	/// </summary>
	[Fact]
	public async Task Run_WithADateShapedResolutionValue_DeliversItToTheResolveStepByteForByte()
	{
		// Arrange
		const string stamp = "2026-01-01T10:00:00+05:30";
		await using TicketDedupWorkflowHarness harness = TicketDedupWorkflowHarness.Start();
		harness.Default.OnFind = (_, _) => OneMatch(_twoGroups, "g2", "INC20");
		TicketDedupInputV1 input = TicketTestData.Input(_twoGroups) with
		{
			Resolution = new TicketResolutionV1(new Dictionary<string, string> { ["state"] = "7", ["u_closed_at"] = stamp, ["close_notes"] = "Duplicate of {primary.id}" }),
		};

		// Act
		HarnessRun<TicketDedupResultV1> run = await harness.RunDefaultAsync(input, TestContext.Current.CancellationToken);

		// Assert
		Assert.True(run.Result.Succeeded);
		TicketDuplicateResolveRequestV1 resolve = Assert.Single(harness.Default.ResolveRequests);
		Assert.Equal(stamp, resolve.Resolution.Fields["u_closed_at"]);
		Assert.Equal("7", resolve.Resolution.Fields["state"]);
	}

	#endregion

	#region Cancellation

	/// <summary>
	/// Verifies that a run whose token is already cancelled stops before any step is called, instead of running to a result.
	/// </summary>
	[Fact]
	public async Task Run_WithACancelledToken_StopsBeforeAnyStepRuns()
	{
		// Arrange
		await using TicketDedupWorkflowHarness harness = TicketDedupWorkflowHarness.Start();
		using CancellationTokenSource cancellation = new();
		await cancellation.CancelAsync();

		// Act & Assert
		_ = await Assert.ThrowsAnyAsync<OperationCanceledException>(() => harness.RunDefaultAsync(TicketTestData.Input("g1"), cancellation.Token));
		Assert.Empty(harness.Default.FindRequests);
	}

	#endregion

	#region Every problem at once

	/// <summary>
	/// Verifies that an input with several problems faults once, with a message that names all of them, before any step runs.
	/// </summary>
	[Fact]
	public async Task Run_WithSeveralProblems_FaultsWithAllOfThem()
	{
		// Arrange
		await using TicketDedupWorkflowHarness harness = TicketDedupWorkflowHarness.Start();
		TicketDedupInputV1 input = TicketTestData.Input(_twoGroups) with { ResolveBatchSize = 0, TicketFilter = "a\nb", Retry = new TicketRetryPolicyV1 { MaxAttempts = 0 } };

		// Act
		HarnessRun<TicketDedupResultV1> run = await harness.RunDefaultAsync(input, TestContext.Current.CancellationToken);

		// Assert
		Assert.Equal(WorkflowStatus.Failed, run.Status);
		Assert.Contains("control characters", run.FailureDetails!.ErrorMessage, StringComparison.Ordinal);
		Assert.Contains("ResolveBatchSize", run.FailureDetails!.ErrorMessage, StringComparison.Ordinal);
		Assert.Contains("attempts", run.FailureDetails!.ErrorMessage, StringComparison.Ordinal);
		Assert.Empty(harness.Default.FindRequests);
	}

	/// <summary>
	/// Verifies that the resolution check of a derived workflow runs only on an input that is otherwise valid, so that an override is never handed input it cannot make sense of.
	/// </summary>
	[Fact]
	public async Task Run_OfADerivedWorkflow_WithAnInvalidInput_DoesNotAskTheResolutionCheck()
	{
		// Arrange
		FakeImportSteps import = new();
		await using TicketDedupWorkflowHarness harness = TicketDedupWorkflowHarness.Start(ImportOptions(import));
		ImportDedupInputV1 input = new("incident", [" "], TicketTestData.Rule(TicketTestData.EQUAL_TITLES_RULE), string.Empty);

		// Act
		HarnessRun<TicketDedupResultV1> run = await harness.RunAsync<TicketDedupResultV1>(ImportDedupTestWorkflow.NAME, "V1", input, TestContext.Current.CancellationToken);

		// Assert
		Assert.Equal(WorkflowStatus.Failed, run.Status);
		Assert.Contains("Assignment group #0 is blank", run.FailureDetails!.ErrorMessage, StringComparison.Ordinal);
		Assert.DoesNotContain("StagingTable", run.FailureDetails!.ErrorMessage, StringComparison.Ordinal);
	}

	#endregion
}
