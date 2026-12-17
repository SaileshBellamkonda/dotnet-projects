// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.ServiceNow.Workflow;

public sealed partial class TicketDedupStepsBaseTests
{
	#region Cancellation

	private static CancellationTokenSource LinkedSource() => CancellationTokenSource.CreateLinkedTokenSource(TestContext.Current.CancellationToken);

	/// <summary>
	/// Verifies that the token the find step is called with is the token every query receives, so the product's read observes the step's own cancellation.
	/// </summary>
	[Fact]
	public async Task FindDuplicatesV1Async_PassesItsTokenToEveryQuery()
	{
		// Arrange
		using CancellationTokenSource source = LinkedSource();
		FakeTicketDedupSteps fake = new();
		fake.Add("g1", TicketTestData.Row("A", "x"));
		fake.Add("g2", TicketTestData.Row("B", "x"));

		// Act
		await fake.FindDuplicatesV1Async(Find(TicketTestData.EQUAL_TITLES_RULE, "g1", "g2"), source.Token);

		// Assert
		Assert.Equal(2, fake.QueryTokens.Count);
		Assert.All(fake.QueryTokens, token => Assert.Equal(source.Token, token));
	}

	/// <summary>
	/// Verifies that the token the resolve step is called with is the token every update receives.
	/// </summary>
	[Fact]
	public async Task ResolveDuplicatesV1Async_PassesItsTokenToEveryUpdate()
	{
		// Arrange
		using CancellationTokenSource source = LinkedSource();
		FakeTicketDedupSteps fake = new();

		// Act
		await fake.ResolveDuplicatesV1Async(ResolveRequest(("INC2", "INC1"), ("INC3", "INC1")), source.Token);

		// Assert
		Assert.Equal(2, fake.ResolveTokens.Count);
		Assert.All(fake.ResolveTokens, token => Assert.Equal(source.Token, token));
	}

	/// <summary>
	/// Verifies that a token that is cancelled before the find step is called stops it with an <see cref="OperationCanceledException"/> before the product is queried.
	/// </summary>
	[Fact]
	public async Task FindDuplicatesV1Async_WithATokenCancelledBeforeTheCall_ThrowsWithoutQuerying()
	{
		// Arrange
		using CancellationTokenSource source = LinkedSource();
		await source.CancelAsync();
		FakeTicketDedupSteps fake = Fake("g1", TicketTestData.Row("A", "x"), TicketTestData.Row("B", "x"));

		// Act
		OperationCanceledException exception = await Assert.ThrowsAnyAsync<OperationCanceledException>(() => fake.FindDuplicatesV1Async(Find(), source.Token));

		// Assert
		Assert.Equal(source.Token, exception.CancellationToken);
		Assert.Empty(fake.Queries);
	}

	/// <summary>
	/// Verifies that a token that is cancelled before the resolve step is called stops it with an <see cref="OperationCanceledException"/> before any ticket is updated.
	/// </summary>
	[Fact]
	public async Task ResolveDuplicatesV1Async_WithATokenCancelledBeforeTheCall_ThrowsWithoutResolving()
	{
		// Arrange
		using CancellationTokenSource source = LinkedSource();
		await source.CancelAsync();
		FakeTicketDedupSteps fake = new();

		// Act
		OperationCanceledException exception = await Assert.ThrowsAnyAsync<OperationCanceledException>(() => fake.ResolveDuplicatesV1Async(ResolveRequest(("INC2", "INC1")), source.Token));

		// Assert
		Assert.Equal(source.Token, exception.CancellationToken);
		Assert.Empty(fake.Resolved);
	}

	/// <summary>
	/// Verifies that a cancellation that arrives while one group is being read stops the find before the next group is read.
	/// </summary>
	[Fact]
	public async Task FindDuplicatesV1Async_WhenCancelledWhileReadingAGroup_DoesNotReadTheNext()
	{
		// Arrange
		using CancellationTokenSource source = LinkedSource();
		FakeTicketDedupSteps fake = new();
		fake.Add("g1", TicketTestData.Row("A", "x"));
		fake.Add("g2", TicketTestData.Row("B", "x"));
		fake.OnQuery = query =>
		{
			if (query.AssignmentGroup == "g1")
			{
				source.Cancel();
			}
		};

		// Act and assert
		await Assert.ThrowsAnyAsync<OperationCanceledException>(() => fake.FindDuplicatesV1Async(Find(TicketTestData.EQUAL_TITLES_RULE, "g1", "g2"), source.Token));
		Assert.Equal("g1", Assert.Single(fake.Queries).AssignmentGroup);
	}

	/// <summary>
	/// Verifies that a cancellation that arrives during the matching stops the find before the rule is evaluated for another pair, instead of finishing a comparison budget of millions.
	/// </summary>
	[Fact]
	public async Task FindDuplicatesV1Async_WhenCancelledWhileMatching_StopsBeforeTheNextComparison()
	{
		// Arrange: A, B, C all differ, so C is compared with A and B (the second comparison is the one that must not run).
		using CancellationTokenSource source = LinkedSource();
		FakeTicketDedupSteps fake = Fake("g1", TicketTestData.Row("A", "a"), TicketTestData.Row("B", "b"), TicketTestData.Row("C", "c"));
		int evaluated = 0;
		fake.DuplicateOverride = _ =>
		{
			evaluated++;
			source.Cancel();
			return false;
		};

		// Act and assert
		await Assert.ThrowsAnyAsync<OperationCanceledException>(() => fake.FindDuplicatesV1Async(Find(), source.Token));
		Assert.Equal(1, evaluated);
	}

	/// <summary>
	/// Verifies that a cancellation that arrives while one ticket is being resolved stops the batch before the next ticket is updated, and that the tickets already resolved stay in the record of the product.
	/// </summary>
	[Fact]
	public async Task ResolveDuplicatesV1Async_WhenCancelledBetweenTickets_DoesNotResolveTheRest()
	{
		// Arrange
		using CancellationTokenSource source = LinkedSource();
		FakeTicketDedupSteps fake = new();
		fake.OnResolve = item =>
		{
			if (item.Duplicate.Id == "INC2")
			{
				source.Cancel();
			}

			return TicketResolveStatus.Resolved;
		};

		// Act and assert
		await Assert.ThrowsAnyAsync<OperationCanceledException>(() => fake.ResolveDuplicatesV1Async(ResolveRequest(("INC2", "INC1"), ("INC3", "INC1"), ("INC4", "INC1")), source.Token));
		Assert.Equal(["INC2"], fake.Resolved.Select(static call => call.Item.Duplicate.Id));
	}

	/// <summary>
	/// Verifies that a cancellation raised by the product while the step's own token is cancelled propagates, and is not recorded as that ticket's failed outcome: the batch stops, and the tickets after it are not attempted.
	/// </summary>
	[Fact]
	public async Task ResolveDuplicatesV1Async_WhenCancelledWhileResolving_PropagatesInsteadOfRecordingAFailure()
	{
		// Arrange
		using CancellationTokenSource source = LinkedSource();
		FakeTicketDedupSteps fake = new();
		fake.OnResolve = item =>
		{
			if (item.Duplicate.Id == "INC3")
			{
				source.Cancel();
				throw new OperationCanceledException(source.Token);
			}

			return TicketResolveStatus.Resolved;
		};

		// Act
		OperationCanceledException exception = await Assert.ThrowsAnyAsync<OperationCanceledException>(() => fake.ResolveDuplicatesV1Async(ResolveRequest(("INC2", "INC1"), ("INC3", "INC1"), ("INC4", "INC1")), source.Token));

		// Assert
		Assert.Equal(source.Token, exception.CancellationToken);
		Assert.Equal(["INC2", "INC3"], fake.Resolved.Select(static call => call.Item.Duplicate.Id));
	}

	/// <summary>
	/// Verifies that an <see cref="OperationCanceledException"/> the product throws from a query although the step's own token is not cancelled (an HTTP timeout surfaces this way) fails the find as a
	/// <see cref="TimeoutException"/>, which the engine classifies as transient, with the original exception kept inside it.
	/// </summary>
	/// <param name="taskCanceled"><see langword="true"/> to throw a <see cref="TaskCanceledException"/> with a <see cref="TimeoutException"/> inside, as an <see cref="HttpClient"/> does; <see langword="false"/> for a plain exception.</param>
	[Theory]
	[InlineData(false)]
	[InlineData(true)]
	public async Task FindDuplicatesV1Async_WhenTheProductThrowsACancellationTheStepDidNotRequest_FailsAsATimeout(bool taskCanceled)
	{
		// Arrange
		OperationCanceledException thrown = taskCanceled ? new TaskCanceledException("the request timed out", new TimeoutException("inner")) : new OperationCanceledException("the product gave up");
		FakeTicketDedupSteps fake = Fake("g1", TicketTestData.Row("A", "x"), TicketTestData.Row("B", "x"));
		fake.QueryFailure = thrown;

		// Act
		TimeoutException exception = await Assert.ThrowsAsync<TimeoutException>(() => fake.FindDuplicatesV1Async(Find(), TestContext.Current.CancellationToken));

		// Assert
		Assert.Same(thrown, exception.InnerException);
		Assert.Single(fake.Queries);
		Assert.Equal(FailureCategory.Transient, FailureDetails.FromException(exception).Category);
	}

	/// <summary>
	/// Verifies that an <see cref="OperationCanceledException"/> the product throws from a query while the step's own token is cancelled stays a cancellation: it is not turned into a timeout.
	/// </summary>
	[Fact]
	public async Task FindDuplicatesV1Async_WhenTheProductThrowsACancellationWhileTheStepIsCancelled_StillThrowsTheCancellation()
	{
		// Arrange
		using CancellationTokenSource source = LinkedSource();
		FakeTicketDedupSteps fake = Fake("g1", TicketTestData.Row("A", "x"), TicketTestData.Row("B", "x"));
		fake.OnQuery = _ => source.Cancel();
		fake.QueryFailure = new OperationCanceledException(source.Token);

		// Act
		OperationCanceledException exception = await Assert.ThrowsAnyAsync<OperationCanceledException>(() => fake.FindDuplicatesV1Async(Find(), source.Token));

		// Assert
		Assert.Equal(source.Token, exception.CancellationToken);
	}

	/// <summary>
	/// Verifies that any exception other than a cancellation of the step's own token is still recorded as the failed outcome of its ticket with the resolve-failed code and the exception's message, whatever its type, and that the batch goes on.
	/// </summary>
	[Fact]
	public async Task ResolveDuplicatesV1Async_WhenAnyOtherExceptionIsThrown_RecordsItAsAFailedOutcome()
	{
		// Arrange
		FakeTicketDedupSteps fake = new();
		Dictionary<string, Exception> failures = new(StringComparer.Ordinal)
		{
			["INC2"] = new InvalidOperationException("conflict"),
			["INC3"] = new HttpRequestException("503 Service Unavailable"),
			["INC4"] = new TimeoutException("timed out"),
			["INC5"] = new InvalidDataException("bad payload"),
		};
		fake.OnResolve = item => failures.TryGetValue(item.Duplicate.Id, out Exception? failure) ? throw failure : TicketResolveStatus.Resolved;

		// Act
		TicketDuplicateResolveResultV1 result = await fake.ResolveDuplicatesV1Async(
			ResolveRequest(("INC2", "INC1"), ("INC3", "INC1"), ("INC4", "INC1"), ("INC5", "INC1"), ("INC6", "INC1")),
			TestContext.Current.CancellationToken);

		// Assert
		Assert.Equal(5, fake.Resolved.Count);
		Assert.Equal([TicketResolveStatus.Failed, TicketResolveStatus.Failed, TicketResolveStatus.Failed, TicketResolveStatus.Failed, TicketResolveStatus.Resolved], result.Outcomes.Select(static outcome => outcome.Status));
		Assert.Equal(["conflict", "503 Service Unavailable", "timed out", "bad payload", null], result.Outcomes.Select(static outcome => outcome.Error));
		Assert.All(result.Outcomes.Take(4), static outcome => Assert.Equal(ServiceNowWorkflowConstants.ERROR_RESOLVE_FAILED, outcome.ErrorCode));
		Assert.Null(result.Outcomes[4].ErrorCode);
	}

	#endregion
}
