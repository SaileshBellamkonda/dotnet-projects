// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.ServiceNow.Workflow;

public sealed partial class TicketDedupStepsBaseTests
{
	#region Resolving

	private static TicketDuplicateResolveRequestV1 ResolveRequest(params (string Duplicate, string Primary)[] pairs)
		=> new(
			"incident",
			[.. pairs.Select(static pair => new TicketDuplicateResolveItemV1(TicketTestData.Record("g2", pair.Duplicate), TicketTestData.Record("g1", pair.Primary)))],
			new TicketResolutionV1(new Dictionary<string, string>
			{
				["state"] = "7",
				["close_notes"] = "Duplicate of {primary.id} ({primary.recordId}) in {primary.group}; this is {duplicate.id} in {duplicate.group}",
			}));

	/// <summary>
	/// Verifies that each duplicate is updated in order with the placeholders expanded, and that the outcomes name the duplicate and its primary.
	/// </summary>
	[Fact]
	public async Task ResolveDuplicatesV1Async_UpdatesEachDuplicateWithTheExpandedFields()
	{
		// Arrange
		FakeTicketDedupSteps fake = new();

		// Act
		TicketDuplicateResolveResultV1 result = await fake.ResolveDuplicatesV1Async(ResolveRequest(("INC2", "INC1"), ("INC3", "INC1")), TestContext.Current.CancellationToken);

		// Assert
		Assert.Equal(["INC2", "INC3"], fake.Resolved.Select(static call => call.Item.Duplicate.Id));
		Assert.All(fake.Resolved, static call => Assert.Equal("incident", call.TicketType));
		Assert.Equal("7", fake.Resolved[0].Fields["state"]);
		Assert.Equal("Duplicate of INC1 (sys-INC1) in g1; this is INC2 in g2", fake.Resolved[0].Fields["close_notes"]);
		Assert.Equal(2, result.Outcomes.Count);
		Assert.Equal(("INC2", "g2", "INC1", TicketResolveStatus.Resolved), (result.Outcomes[0].Id, result.Outcomes[0].Group, result.Outcomes[0].PrimaryId, result.Outcomes[0].Status));
		Assert.All(result.Outcomes, static outcome => Assert.Null(outcome.Error));
	}

	/// <summary>
	/// Verifies that a failure for one ticket is recorded for it alone and the others are still resolved.
	/// </summary>
	[Fact]
	public async Task ResolveDuplicatesV1Async_WhenOneTicketFails_TheOthersAreStillResolved()
	{
		// Arrange
		FakeTicketDedupSteps fake = new();
		fake.OnResolve = static item => item.Duplicate.Id == "INC3" ? throw new HttpRequestException("403 Forbidden") : TicketResolveStatus.Resolved;

		// Act
		TicketDuplicateResolveResultV1 result = await fake.ResolveDuplicatesV1Async(ResolveRequest(("INC2", "INC1"), ("INC3", "INC1"), ("INC4", "INC1")), TestContext.Current.CancellationToken);

		// Assert
		Assert.Equal([TicketResolveStatus.Resolved, TicketResolveStatus.Failed, TicketResolveStatus.Resolved], result.Outcomes.Select(static outcome => outcome.Status));
		TicketResolveOutcomeV1 failed = result.Outcomes[1];
		Assert.Equal(ServiceNowWorkflowConstants.ERROR_RESOLVE_FAILED, failed.ErrorCode);
		Assert.Equal("403 Forbidden", failed.Error);
		Assert.Equal(3, fake.Resolved.Count);
	}

	/// <summary>
	/// Verifies that the message of a failure is cut to its first line and to the limit, so a long or multi-line message cannot bloat the history.
	/// </summary>
	[Fact]
	public async Task ResolveDuplicatesV1Async_BoundsTheMessageOfAFailure()
	{
		// Arrange
		FakeTicketDedupSteps fake = new();
		int calls = 0;
		fake.OnResolve = _ =>
		{
			calls++;
			throw calls == 1 ? new InvalidOperationException("first line\nsecond line") : new InvalidOperationException(new string('x', 2000));
		};

		// Act
		TicketDuplicateResolveResultV1 result = await fake.ResolveDuplicatesV1Async(ResolveRequest(("INC2", "INC1"), ("INC3", "INC1")), TestContext.Current.CancellationToken);

		// Assert
		Assert.Equal("first line", result.Outcomes[0].Error);
		Assert.Equal(ServiceNowWorkflowConstants.MAX_ERROR_LENGTH, result.Outcomes[1].Error!.Length);
	}

	/// <summary>
	/// Verifies that a status other than resolved, returned by the product, is passed on, and that a failed status carries the error code.
	/// </summary>
	[Fact]
	public async Task ResolveDuplicatesV1Async_PassesOnTheStatusOfTheProduct()
	{
		// Arrange
		FakeTicketDedupSteps fake = new();
		fake.OnResolve = static item => item.Duplicate.Id switch
		{
			"INC2" => TicketResolveStatus.NotFound,
			"INC3" => TicketResolveStatus.Skipped,
			_ => TicketResolveStatus.Failed,
		};

		// Act
		TicketDuplicateResolveResultV1 result = await fake.ResolveDuplicatesV1Async(ResolveRequest(("INC2", "INC1"), ("INC3", "INC1"), ("INC4", "INC1")), TestContext.Current.CancellationToken);

		// Assert
		Assert.Equal([TicketResolveStatus.NotFound, TicketResolveStatus.Skipped, TicketResolveStatus.Failed], result.Outcomes.Select(static outcome => outcome.Status));
		Assert.Null(result.Outcomes[0].ErrorCode);
		Assert.Equal(ServiceNowWorkflowConstants.ERROR_RESOLVE_FAILED, result.Outcomes[2].ErrorCode);
	}

	/// <summary>
	/// Verifies that an <see cref="OperationCanceledException"/> the product throws although the step's own token is not cancelled (an HTTP timeout surfaces this way) is a failure of that
	/// ticket and not a cancellation: the ticket is recorded as failed with the exception's message, and the next ticket is still resolved.
	/// </summary>
	[Fact]
	public async Task ResolveDuplicatesV1Async_WhenTheProductThrowsACancellationTheStepDidNotRequest_RecordsThatTicketFailedAndGoesOn()
	{
		// Arrange
		FakeTicketDedupSteps fake = new();
		fake.OnResolve = static item => item.Duplicate.Id == "INC3" ? throw new OperationCanceledException("the product gave up") : TicketResolveStatus.Resolved;

		// Act
		TicketDuplicateResolveResultV1 result = await fake.ResolveDuplicatesV1Async(ResolveRequest(("INC2", "INC1"), ("INC3", "INC1"), ("INC4", "INC1")), TestContext.Current.CancellationToken);

		// Assert
		Assert.Equal([TicketResolveStatus.Resolved, TicketResolveStatus.Failed, TicketResolveStatus.Resolved], result.Outcomes.Select(static outcome => outcome.Status));
		TicketResolveOutcomeV1 failed = result.Outcomes[1];
		Assert.Equal(ServiceNowWorkflowConstants.ERROR_RESOLVE_FAILED, failed.ErrorCode);
		Assert.Equal("the product gave up", failed.Error);
		Assert.Equal(["INC2", "INC3", "INC4"], fake.Resolved.Select(static call => call.Item.Duplicate.Id));
	}

	/// <summary>
	/// Verifies the same for the exception an <see cref="HttpClient"/> throws when its timeout elapses, a <see cref="TaskCanceledException"/> with a <see cref="TimeoutException"/> inside:
	/// that ticket is recorded as failed and the next ticket is still resolved.
	/// </summary>
	[Fact]
	public async Task ResolveDuplicatesV1Async_WhenTheProductTimesOutWithATaskCanceledException_RecordsThatTicketFailedAndGoesOn()
	{
		// Arrange
		FakeTicketDedupSteps fake = new();
		fake.OnResolve = static item => item.Duplicate.Id == "INC2" ? throw new TaskCanceledException("the request timed out", new TimeoutException("inner")) : TicketResolveStatus.Resolved;

		// Act
		TicketDuplicateResolveResultV1 result = await fake.ResolveDuplicatesV1Async(ResolveRequest(("INC2", "INC1"), ("INC3", "INC1")), TestContext.Current.CancellationToken);

		// Assert
		Assert.Equal([TicketResolveStatus.Failed, TicketResolveStatus.Resolved], result.Outcomes.Select(static outcome => outcome.Status));
		Assert.Equal(ServiceNowWorkflowConstants.ERROR_RESOLVE_FAILED, result.Outcomes[0].ErrorCode);
		Assert.Equal("the request timed out", result.Outcomes[0].Error);
		Assert.Equal(2, fake.Resolved.Count);
	}

	/// <summary>
	/// Verifies that an invalid request throws before any ticket is updated.
	/// </summary>
	[Fact]
	public async Task ResolveDuplicatesV1Async_WithAnInvalidRequest_ThrowsBeforeAnyUpdate()
	{
		// Arrange
		FakeTicketDedupSteps fake = new();
		TicketDuplicateResolveRequestV1 request = ResolveRequest(("INC2", "INC1")) with { Resolution = new TicketResolutionV1(new Dictionary<string, string> { ["close_notes"] = "see {nope}" }) };

		// Act and assert
		await Assert.ThrowsAsync<ArgumentException>(() => fake.ResolveDuplicatesV1Async(request, TestContext.Current.CancellationToken));
		await Assert.ThrowsAsync<ArgumentNullException>(() => fake.ResolveDuplicatesV1Async(null!, TestContext.Current.CancellationToken));
		Assert.Empty(fake.Resolved);
	}

	#endregion
}
