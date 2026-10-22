// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using GoldBull.ServiceNow.DTFx.Harness;

namespace GoldBull.ServiceNow.DTFx.Orchestrations;

/// <summary>
/// Unit tests for the helpers the ticket-dedup orchestration bases share, and for the flattening of a find result into the items to resolve.
/// </summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class TicketDedupOrchestrationSupportTests
{
	/// <summary>
	/// Exposes the protected flattening of a find result to the tests. It is never run as an orchestration.
	/// </summary>
	[SuppressMessage("Performance", "CA1812:Avoid uninstantiated internal classes", Justification = "The probe only exposes a protected static method; it is never instantiated.")]
	private sealed class FlattenProbe(IJsonLogicEngine ruleEngine) : TicketDedupOrchestrationBase(ruleEngine)
	{
		public static IReadOnlyList<TicketDuplicateResolveItemV1> Flatten(TicketDuplicateFindResultV1 found) => CreateResolveItems(found);
	}

	private static TicketRecordV1 Ticket(string id, string group) => new(id, "sys-" + id, group);

	#region Batch size

	/// <summary>
	/// Verifies that the requested batch size is kept while the run needs no more than the maximum number of calls, raised when it would need more, and capped at what one request accepts.
	/// </summary>
	/// <param name="requested">The batch size the caller asked for.</param>
	/// <param name="itemCount">The number of duplicates.</param>
	/// <param name="expected">The batch size the run uses.</param>
	[Theory]
	[InlineData(50, 0, 50)]
	[InlineData(50, 1, 50)]
	[InlineData(1, 100, 1)]
	[InlineData(1, 101, 2)]
	[InlineData(1, 250, 3)]
	[InlineData(10, 250, 10)]
	[InlineData(50, 10_000, 100)]
	[InlineData(200, 10_000, 200)]
	[InlineData(1, 1_000_000, 200)]
	[InlineData(0, 5, 1)]
	public void EffectiveBatchSize_KeepsTheRequestedSizeUnlessTheHistoryWouldGrowTooLarge(int requested, int itemCount, int expected)
	{
		// Act
		int actual = TicketDedupOrchestrationSupport.EffectiveBatchSize(requested, itemCount);

		// Assert
		Assert.Equal(expected, actual);
	}

	/// <summary>
	/// Verifies that for every duplicate count the validation allows, the effective batch size keeps a run within the maximum number of resolve calls.
	/// </summary>
	[Fact]
	public void EffectiveBatchSize_KeepsEveryAllowedRunWithinTheCallBudget()
	{
		for (int count = 1; count <= ServiceNowDTFxConstants.MAX_TOTAL_TICKETS; count += 97)
		{
			// Act
			int size = TicketDedupOrchestrationSupport.EffectiveBatchSize(1, count);

			// Assert
			Assert.InRange((count + size - 1) / size, 1, TicketDedupOrchestrationSupport.MAX_RESOLVE_CALLS);
		}
	}

	#endregion

	#region Retry

	/// <summary>
	/// Verifies that no policy means the default of three attempts, with the policy's intervals and the retry predicate.
	/// </summary>
	[Fact]
	public void CreateRetryOptions_WithoutAPolicy_UsesTheDefaultPolicy()
	{
		// Act
		RetryOptions? options = TicketDedupOrchestrationSupport.CreateRetryOptions(null);

		// Assert
		Assert.NotNull(options);
		Assert.Equal(3, options.MaxNumberOfAttempts);
		Assert.Equal(TimeSpan.FromSeconds(5), options.FirstRetryInterval);
		Assert.Equal(2.0, options.BackoffCoefficient);
		Assert.Equal(TimeSpan.FromMinutes(1), options.MaxRetryInterval);
		Assert.True(options.Handle(new TimeoutException()));
		Assert.False(options.Handle(new ArgumentException("bad")));
	}

	/// <summary>
	/// Verifies that a policy of one attempt needs no retry options.
	/// </summary>
	[Fact]
	public void CreateRetryOptions_WithOneAttempt_ReturnsNull()
	{
		// Act and Assert
		Assert.Null(TicketDedupOrchestrationSupport.CreateRetryOptions(new TicketRetryPolicyV1 { MaxAttempts = 1 }));
	}

	/// <summary>
	/// Verifies that argument and invalid-operation errors are not retried, also when wrapped, and that other failures are.
	/// </summary>
	[Fact]
	public void IsNonRetriable_RecognizesDeterministicFailuresAlsoWhenWrapped()
	{
		// Act and Assert
		Assert.True(TicketDedupOrchestrationSupport.IsNonRetriable(new ArgumentException("x")));
		Assert.True(TicketDedupOrchestrationSupport.IsNonRetriable(new ArgumentNullException("x")));
		Assert.True(TicketDedupOrchestrationSupport.IsNonRetriable(new InvalidOperationException("x")));
		Assert.True(TicketDedupOrchestrationSupport.IsNonRetriable(new TaskFailedException("failed", new ArgumentException("x"))));
		Assert.False(TicketDedupOrchestrationSupport.IsNonRetriable(new TimeoutException("x")));
		Assert.False(TicketDedupOrchestrationSupport.IsNonRetriable(new HttpRequestException("x")));
		Assert.False(TicketDedupOrchestrationSupport.IsNonRetriable(new TaskFailedException("failed", new TimeoutException("x"))));
		Assert.Throws<ArgumentNullException>(() => TicketDedupOrchestrationSupport.IsNonRetriable((Exception)null!));
	}

	/// <summary>
	/// Verifies that the failure details of a failed activity, which is how its exception type reaches the orchestration, decide the same way, also when the argument error is wrapped.
	/// </summary>
	[Fact]
	public void IsNonRetriable_ReadsTheTypeFromTheFailureDetails()
	{
		// Act and Assert
		Assert.True(TicketDedupOrchestrationSupport.IsNonRetriable(new FailureDetails(new ArgumentException("x"))));
		Assert.True(TicketDedupOrchestrationSupport.IsNonRetriable(new FailureDetails(new InvalidOperationException("x"))));
		Assert.True(TicketDedupOrchestrationSupport.IsNonRetriable(new FailureDetails(new TimeoutException("wrapper"), new FailureDetails(new ArgumentException("x")))));
		Assert.False(TicketDedupOrchestrationSupport.IsNonRetriable(new FailureDetails(new TimeoutException("x"))));
		Assert.False(TicketDedupOrchestrationSupport.IsNonRetriable(new FailureDetails("Unknown.Vendor.Type", "x", null, null, isNonRetriable: false)));
		Assert.False(TicketDedupOrchestrationSupport.IsNonRetriable((FailureDetails?)null));
	}

	/// <summary>
	/// Verifies that the retry predicate stops following a very deep chain of wrapped exceptions, so it cannot loop.
	/// </summary>
	[Fact]
	public void IsNonRetriable_StopsAtTheDepthLimit()
	{
		// Arrange
		Exception chain = new ArgumentException("deep");
		for (int index = 0; index < 40; index++)
		{
			chain = new TimeoutException("wrapper", chain);
		}

		// Act & Assert
		Assert.False(TicketDedupOrchestrationSupport.IsNonRetriable(chain));
	}

	#endregion

	#region Messages and input checks

	/// <summary>
	/// Verifies that messages are cut to the maximum length and that nothing becomes an empty string.
	/// </summary>
	[Fact]
	public void Bound_CutsLongMessages()
	{
		// Act and Assert
		Assert.Equal(string.Empty, TicketDedupOrchestrationSupport.Bound(null));
		Assert.Equal("short", TicketDedupOrchestrationSupport.Bound("short"));
		Assert.Equal(ServiceNowDTFxConstants.MAX_ERROR_LENGTH, TicketDedupOrchestrationSupport.Bound(new string('x', 5000)).Length);
		Assert.Equal("boom", TicketDedupOrchestrationSupport.Describe(new InvalidOperationException("boom")));
	}

	/// <summary>
	/// Verifies that a problem reported by a validator becomes an argument exception naming the parameter, and that no problem passes.
	/// </summary>
	[Fact]
	public void Require_ThrowsOnlyWhenAnErrorIsReported()
	{
		// Act
		TicketDedupOrchestrationSupport.Require((string?)null, "input");
		ArgumentException exception = Assert.Throws<ArgumentException>(() => TicketDedupOrchestrationSupport.Require("A resolution is required.", "input"));

		// Assert
		Assert.Equal("input", exception.ParamName);
		Assert.Contains("A resolution is required.", exception.Message, StringComparison.Ordinal);
	}

	/// <summary>
	/// Verifies that a list of problems becomes one argument exception that names the parameter and joins the problems, and that an empty list passes.
	/// </summary>
	[Fact]
	public void Require_WithAListOfProblems_ThrowsOneExceptionThatJoinsThem()
	{
		// Act
		TicketDedupOrchestrationSupport.Require([], "input");
		ArgumentException exception = Assert.Throws<ArgumentException>(() => TicketDedupOrchestrationSupport.Require(["first problem", "second problem"], "input"));

		// Assert
		Assert.Equal("input", exception.ParamName);
		Assert.Contains("first problem; second problem", exception.Message, StringComparison.Ordinal);
		Assert.Throws<ArgumentNullException>(() => TicketDedupOrchestrationSupport.Require((IReadOnlyList<string>)null!, "input"));
	}

	#endregion

	#region Flattening a find result

	/// <summary>
	/// Verifies that duplicates come out ordered by the group of their primary (as the find listed the groups, not as the dictionary happens to be filled), then by primary, then by the group of the
	/// duplicate, then as the find listed them.
	/// </summary>
	[Fact]
	public void CreateResolveItems_OrdersByGroupThenPrimaryThenDuplicateGroup()
	{
		// Arrange
		string[] groups = ["g1", "g2", "g3"];
		TicketDuplicateFindResultV1 found = FakeTicketDedupClient.Found(
			groups,
			("g2", Ticket("INC2", "g2"), "g3", [Ticket("INC30", "g3")]),
			("g1", Ticket("INC1", "g1"), "g3", [Ticket("INC32", "g3"), Ticket("INC31", "g3")]),
			("g1", Ticket("INC1", "g1"), "g2", [Ticket("INC21", "g2")]),
			("g1", Ticket("INC5", "g1"), "g2", [Ticket("INC22", "g2")]));

		// Act
		IReadOnlyList<TicketDuplicateResolveItemV1> items = FlattenProbe.Flatten(found);

		// Assert
		Assert.Equal(["INC21", "INC32", "INC31", "INC22", "INC30"], items.Select(static item => item.Duplicate.Id));
		Assert.Equal(["INC1", "INC1", "INC1", "INC5", "INC2"], items.Select(static item => item.Primary.Id));
	}

	/// <summary>
	/// Verifies that a duplicate whose primary is missing from the primaries keeps a primary naming its identifier and group, so it is not dropped.
	/// </summary>
	[Fact]
	public void CreateResolveItems_KeepsADuplicateWhosePrimaryIsMissing()
	{
		// Arrange
		TicketDuplicateFindResultV1 found = new()
		{
			Duplicates = new Dictionary<string, Dictionary<string, Dictionary<string, IReadOnlyList<TicketRecordV1>>>>
			{
				["g1"] = new Dictionary<string, Dictionary<string, IReadOnlyList<TicketRecordV1>>> { ["INC1"] = new Dictionary<string, IReadOnlyList<TicketRecordV1>> { ["g1"] = [Ticket("INC2", "g1")] } },
			},
		};

		// Act
		TicketDuplicateResolveItemV1 item = Assert.Single(FlattenProbe.Flatten(found));

		// Assert
		Assert.Equal("INC2", item.Duplicate.Id);
		Assert.Equal("INC1", item.Primary.Id);
		Assert.Equal(string.Empty, item.Primary.RecordId);
		Assert.Equal("g1", item.Primary.Group);
		Assert.Empty(item.Primary.Fields);
	}

	/// <summary>
	/// Verifies that a find without duplicates flattens to nothing and that a null result is rejected.
	/// </summary>
	[Fact]
	public void CreateResolveItems_HandlesAnEmptyResultAndRejectsNull()
	{
		// Act and Assert
		Assert.Empty(FlattenProbe.Flatten(new TicketDuplicateFindResultV1()));
		Assert.Throws<ArgumentNullException>(() => FlattenProbe.Flatten(null!));
	}

	#endregion
}
