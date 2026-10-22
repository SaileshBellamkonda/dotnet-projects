// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Net.Mail;

using GoldBull.ServiceNow.Workflow.Harness;

namespace GoldBull.ServiceNow.Workflow.Workflows;

/// <summary>
/// Unit tests for the helpers the ticket-dedup workflow bases share, and for the flattening of a find result into the items to resolve.
/// </summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class TicketDedupWorkflowSupportTests
{
	/// <summary>
	/// The longest chain the retry predicate follows: the failure itself plus fifteen it wraps.
	/// </summary>
	private const int MAX_DEPTH = 16;

	/// <summary>
	/// Exposes the protected flattening of a find result to the tests. It is never run as a workflow.
	/// </summary>
	[SuppressMessage("Performance", "CA1812:Avoid uninstantiated internal classes", Justification = "The probe only exposes a protected static method; it is never instantiated.")]
	private sealed class FlattenProbe(IJsonLogicEngine ruleEngine) : TicketDedupWorkflowBase(ruleEngine)
	{
		public static IReadOnlyList<TicketDuplicateResolveItemV1> Flatten(TicketDuplicateFindResultV1 found) => CreateResolveItems(found);
	}

	private static TicketRecordV1 Ticket(string id, string group) => new(id, "sys-" + id, group);

	private static StepFailedException StepFailure(FailureDetails? details) => new(0, "ITSM/Ticket/FindDuplicates", "V1", details?.ErrorMessage ?? "the step failed", details);

	/// <summary>
	/// Wraps a failure in <paramref name="wrappers"/> timeout exceptions, so the failure sits <paramref name="wrappers"/> levels below the exception that is returned.
	/// </summary>
	private static Exception Wrapped(Exception failure, int wrappers)
	{
		Exception chain = failure;
		for (int index = 0; index < wrappers; index++)
		{
			chain = new TimeoutException("wrapper", chain);
		}

		return chain;
	}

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
		int actual = TicketDedupWorkflowSupport.EffectiveBatchSize(requested, itemCount);

		// Assert
		Assert.Equal(expected, actual);
	}

	/// <summary>
	/// Verifies that for every duplicate count the validation allows, the effective batch size keeps a run within the maximum number of resolve calls.
	/// </summary>
	[Fact]
	public void EffectiveBatchSize_KeepsEveryAllowedRunWithinTheCallBudget()
	{
		for (int count = 1; count <= ServiceNowWorkflowConstants.MAX_TOTAL_TICKETS; count += 97)
		{
			// Act
			int size = TicketDedupWorkflowSupport.EffectiveBatchSize(1, count);

			// Assert
			Assert.InRange((count + size - 1) / size, 1, TicketDedupWorkflowSupport.MAX_RESOLVE_CALLS);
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
		StepRetryPolicy? options = TicketDedupWorkflowSupport.CreateRetryOptions(null);

		// Assert
		Assert.NotNull(options);
		Assert.Equal(3, options.MaxAttempts);
		Assert.Equal(TimeSpan.FromSeconds(5), options.FirstRetryInterval);
		Assert.Equal(2.0, options.BackoffCoefficient);
		Assert.Equal(TimeSpan.FromMinutes(1), options.MaxRetryInterval);
		Assert.True(options.ShouldRetry(new TimeoutException()));
		Assert.False(options.ShouldRetry(new ArgumentException("bad")));
	}

	/// <summary>
	/// Verifies that the values of a policy reach the retry options, and that the predicate looks inside the failure details of a failed step.
	/// </summary>
	[Fact]
	public void CreateRetryOptions_WithAPolicy_MapsItsValuesAndDecidesFromTheFailureDetails()
	{
		// Arrange
		TicketRetryPolicyV1 policy = new() { MaxAttempts = 5, FirstInterval = TimeSpan.FromSeconds(1), BackoffCoefficient = 3.0, MaxInterval = TimeSpan.FromSeconds(30) };

		// Act
		StepRetryPolicy? options = TicketDedupWorkflowSupport.CreateRetryOptions(policy);

		// Assert
		Assert.NotNull(options);
		Assert.Equal(5, options.MaxAttempts);
		Assert.Equal(TimeSpan.FromSeconds(1), options.FirstRetryInterval);
		Assert.Equal(3.0, options.BackoffCoefficient);
		Assert.Equal(TimeSpan.FromSeconds(30), options.MaxRetryInterval);
		Assert.True(options.ShouldRetry(StepFailure(new FailureDetails(new TimeoutException("slow")))));
		Assert.False(options.ShouldRetry(StepFailure(new FailureDetails(new InvalidOperationException("the rule cannot be evaluated")))));
	}

	/// <summary>
	/// Verifies that a policy of one attempt needs no retry options.
	/// </summary>
	[Fact]
	public void CreateRetryOptions_WithOneAttempt_ReturnsNull()
		=> Assert.Null(TicketDedupWorkflowSupport.CreateRetryOptions(new TicketRetryPolicyV1 { MaxAttempts = 1 }));

	/// <summary>
	/// Verifies that a policy of no attempt, which the input validation rejects, needs no retry options either.
	/// </summary>
	/// <param name="attempts">The number of attempts.</param>
	[Theory]
	[InlineData(0)]
	[InlineData(-1)]
	public void CreateRetryOptions_WithNoAttempt_ReturnsNull(int attempts)
		=> Assert.Null(TicketDedupWorkflowSupport.CreateRetryOptions(new TicketRetryPolicyV1 { MaxAttempts = attempts }));

	/// <summary>
	/// Verifies that argument and invalid-operation errors are not retried, also when wrapped, and that other failures are.
	/// </summary>
	[Fact]
	public void IsNonRetriable_RecognizesDeterministicFailuresAlsoWhenWrapped()
	{
		// Assert
		Assert.True(TicketDedupWorkflowSupport.IsNonRetriable(new ArgumentException("x")));
		Assert.True(TicketDedupWorkflowSupport.IsNonRetriable(new ArgumentNullException("x")));
		Assert.True(TicketDedupWorkflowSupport.IsNonRetriable(new InvalidOperationException("x")));
		Assert.True(TicketDedupWorkflowSupport.IsNonRetriable(new TimeoutException("failed", new ArgumentException("x"))));
		Assert.False(TicketDedupWorkflowSupport.IsNonRetriable(new TimeoutException("x")));
		Assert.False(TicketDedupWorkflowSupport.IsNonRetriable(new HttpRequestException("x")));
		Assert.False(TicketDedupWorkflowSupport.IsNonRetriable(new TimeoutException("failed", new HttpRequestException("x"))));
		Assert.Throws<ArgumentNullException>(() => TicketDedupWorkflowSupport.IsNonRetriable((Exception)null!));
	}

	/// <summary>
	/// Verifies that a failed step, which reaches the workflow as a step-failed exception with no inner exception, is judged by its failure details: the exception types of the step travel
	/// there, classified, and a failure that declares itself non-retriable is believed.
	/// </summary>
	[Fact]
	public void IsNonRetriable_ForAStepFailedException_ReadsTheFailureDetails()
	{
		// Assert
		Assert.Null(StepFailure(new FailureDetails(new ArgumentException("x"))).InnerException);
		Assert.True(TicketDedupWorkflowSupport.IsNonRetriable(StepFailure(new FailureDetails(new ArgumentException("x")))));
		Assert.True(TicketDedupWorkflowSupport.IsNonRetriable(StepFailure(new FailureDetails(new InvalidOperationException("x")))));
		Assert.True(TicketDedupWorkflowSupport.IsNonRetriable(StepFailure(new FailureDetails("Vendor.RateLimit", "no more calls", isNonRetriable: true))));
		Assert.True(TicketDedupWorkflowSupport.IsNonRetriable(StepFailure(new FailureDetails(new TimeoutException("wrapper", new ArgumentException("x"))))));
		Assert.False(TicketDedupWorkflowSupport.IsNonRetriable(StepFailure(new FailureDetails(new TimeoutException("x")))));
		Assert.False(TicketDedupWorkflowSupport.IsNonRetriable(StepFailure(new FailureDetails("Vendor.Unknown", "x"))));
		Assert.False(TicketDedupWorkflowSupport.IsNonRetriable(StepFailure(null)));
	}

	/// <summary>
	/// Verifies that a step-failed exception wrapped in another exception is still judged by its failure details.
	/// </summary>
	[Fact]
	public void IsNonRetriable_ForAWrappedStepFailedException_ReadsTheFailureDetails()
	{
		// Assert
		Assert.True(TicketDedupWorkflowSupport.IsNonRetriable(new AggregateException("failed", StepFailure(new FailureDetails(new ArgumentException("x"))))));
		Assert.False(TicketDedupWorkflowSupport.IsNonRetriable(new AggregateException("failed", StepFailure(new FailureDetails(new TimeoutException("x"))))));
	}

	/// <summary>
	/// Verifies that the failure details of a failed step, which is how its exception type reaches the workflow, decide the same way, also when the argument error is wrapped.
	/// </summary>
	[Fact]
	public void IsNonRetriable_ReadsTheTypeFromTheFailureDetails()
	{
		// Assert
		Assert.True(TicketDedupWorkflowSupport.IsNonRetriable(new FailureDetails(new ArgumentException("x"))));
		Assert.True(TicketDedupWorkflowSupport.IsNonRetriable(new FailureDetails(new InvalidOperationException("x"))));
		Assert.True(TicketDedupWorkflowSupport.IsNonRetriable(new FailureDetails(new TimeoutException("wrapper", new ArgumentException("x")))));
		Assert.True(TicketDedupWorkflowSupport.IsNonRetriable(new FailureDetails(typeof(TimeoutException).FullName!, "wrapper", innerFailure: new FailureDetails(new ArgumentException("x")), category: FailureCategory.Transient)));
		Assert.False(TicketDedupWorkflowSupport.IsNonRetriable(new FailureDetails(new TimeoutException("x"))));
		Assert.False(TicketDedupWorkflowSupport.IsNonRetriable(new FailureDetails("Unknown.Vendor.Type", "x", null, null, isNonRetriable: false)));
		Assert.False(TicketDedupWorkflowSupport.IsNonRetriable((FailureDetails?)null));
	}

	/// <summary>
	/// Verifies that a failure the step declared non-retriable is not retried, whatever its category says, and also when it is the failure a caller or configuration error wraps.
	/// </summary>
	[Fact]
	public void IsNonRetriable_BelievesAFailureThatDeclaresItselfNonRetriable()
	{
		// Arrange
		FailureDetails declared = new("Vendor.RateLimit", "no more calls", isNonRetriable: true, category: FailureCategory.Transient);
		FailureDetails wrapper = new("Vendor.Wrapper", "wrapper", innerFailure: declared, category: FailureCategory.Unknown);

		// Assert
		Assert.True(TicketDedupWorkflowSupport.IsNonRetriable(declared));
		Assert.True(TicketDedupWorkflowSupport.IsNonRetriable(wrapper));
	}

	/// <summary>
	/// Verifies, for each failure category, whether a failure of that category is retried: only a caller or configuration error is not, and every other category, including the ones nobody
	/// can recover from, is left to the attempts of the policy.
	/// </summary>
	/// <param name="category">The category of the failure.</param>
	/// <param name="expectedNonRetriable">Whether the failure is expected not to be retried.</param>
	[Theory]
	[InlineData(FailureCategory.Unknown, false)]
	[InlineData(FailureCategory.Canceled, false)]
	[InlineData(FailureCategory.Transient, false)]
	[InlineData(FailureCategory.Dependency, false)]
	[InlineData(FailureCategory.NonDeterminism, false)]
	[InlineData(FailureCategory.Fatal, false)]
	[InlineData(FailureCategory.CallerOrConfig, true)]
	public void IsNonRetriable_ForAFailureCategory_RetriesEverythingButACallerOrConfigurationError(FailureCategory category, bool expectedNonRetriable)
	{
		// Arrange
		FailureDetails details = new("Vendor.Type", "the step failed", category: category);

		// Act & Assert
		Assert.Equal(expectedNonRetriable, TicketDedupWorkflowSupport.IsNonRetriable(details));
		Assert.Equal(expectedNonRetriable, TicketDedupWorkflowSupport.IsNonRetriable(StepFailure(details)));
	}

	/// <summary>
	/// Verifies that the category the engine records for the exception a step threw decides the retry: transient, dependency, unknown and cancelled failures stay retriable, and an argument,
	/// invalid-operation, format or missing-key failure, subclasses included, is not.
	/// </summary>
	/// <param name="exceptionType">The type of exception the step threw.</param>
	/// <param name="expectedNonRetriable">Whether the failure is expected not to be retried.</param>
	[Theory]
	[InlineData(typeof(TimeoutException), false)]
	[InlineData(typeof(HttpRequestException), false)]
	[InlineData(typeof(IOException), false)]
	[InlineData(typeof(SmtpException), false)]
	[InlineData(typeof(NotSupportedException), false)]
	[InlineData(typeof(OperationCanceledException), false)]
	[InlineData(typeof(TaskCanceledException), false)]
	[InlineData(typeof(ArgumentException), true)]
	[InlineData(typeof(ArgumentNullException), true)]
	[InlineData(typeof(ArgumentOutOfRangeException), true)]
	[InlineData(typeof(InvalidOperationException), true)]
	[InlineData(typeof(ObjectDisposedException), true)]
	[InlineData(typeof(FormatException), true)]
	[InlineData(typeof(KeyNotFoundException), true)]
	public void IsNonRetriable_ForAThrownException_FollowsItsRecordedCategory(Type exceptionType, bool expectedNonRetriable)
	{
		// Arrange
		Exception thrown = (Exception)Activator.CreateInstance(exceptionType, "the step refused")!;
		FailureDetails details = FailureDetails.FromException(thrown);

		// Act & Assert
		Assert.Equal(expectedNonRetriable, TicketDedupWorkflowSupport.IsNonRetriable(details));
		Assert.Equal(expectedNonRetriable, TicketDedupWorkflowSupport.IsNonRetriable(StepFailure(details)));
	}

	/// <summary>
	/// Verifies that a caller or configuration error is recognized at any depth of the chain of failures it is wrapped in, down to the depth the predicate follows.
	/// </summary>
	[Fact]
	public void IsNonRetriable_FindsACallerErrorAtAnyDepthWithinTheLimit()
	{
		for (int wrappers = 0; wrappers < MAX_DEPTH; wrappers++)
		{
			// Act
			Exception exception = Wrapped(new ArgumentException("deep"), wrappers);

			// Assert
			Assert.True(TicketDedupWorkflowSupport.IsNonRetriable(exception), $"An exception wrapped {wrappers} times was not recognized.");
			Assert.True(TicketDedupWorkflowSupport.IsNonRetriable(new FailureDetails(exception)), $"Failure details wrapped {wrappers} times were not recognized.");
		}
	}

	/// <summary>
	/// Verifies that the retry predicate stops following a very deep chain of wrapped failures, so it cannot loop, and that the first failure beyond the limit is where it stops.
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
		Assert.False(TicketDedupWorkflowSupport.IsNonRetriable(chain));
		Assert.False(TicketDedupWorkflowSupport.IsNonRetriable(new FailureDetails(chain)));
		Assert.False(TicketDedupWorkflowSupport.IsNonRetriable(StepFailure(new FailureDetails(chain))));
		Assert.False(TicketDedupWorkflowSupport.IsNonRetriable(Wrapped(new ArgumentException("deep"), MAX_DEPTH)));
		Assert.False(TicketDedupWorkflowSupport.IsNonRetriable(new FailureDetails(Wrapped(new ArgumentException("deep"), MAX_DEPTH))));
	}

	#endregion

	#region Messages and input checks

	/// <summary>
	/// Verifies that messages are cut to the maximum length and that nothing becomes an empty string.
	/// </summary>
	[Fact]
	public void Bound_CutsLongMessages()
	{
		// Assert
		Assert.Equal(string.Empty, TicketDedupWorkflowSupport.Bound(null));
		Assert.Equal("short", TicketDedupWorkflowSupport.Bound("short"));
		Assert.Equal(ServiceNowWorkflowConstants.MAX_ERROR_LENGTH, TicketDedupWorkflowSupport.Bound(new string('x', 5000)).Length);
		Assert.Equal("boom", TicketDedupWorkflowSupport.Describe(new InvalidOperationException("boom")));
		Assert.Equal("the step failed", TicketDedupWorkflowSupport.Describe(StepFailure(new FailureDetails("Vendor.Type", "the step failed"))));
		Assert.Equal(ServiceNowWorkflowConstants.MAX_ERROR_LENGTH, TicketDedupWorkflowSupport.Describe(StepFailure(new FailureDetails("Vendor.Type", new string('y', 5000)))).Length);
		Assert.Throws<ArgumentNullException>(() => TicketDedupWorkflowSupport.Describe(null!));
	}

	/// <summary>
	/// Verifies that a problem reported by a validator becomes an argument exception naming the parameter, and that no problem passes.
	/// </summary>
	[Fact]
	public void Require_ThrowsOnlyWhenAnErrorIsReported()
	{
		// Act
		TicketDedupWorkflowSupport.Require((string?)null, "input");
		ArgumentException exception = Assert.Throws<ArgumentException>(() => TicketDedupWorkflowSupport.Require("A resolution is required.", "input"));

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
		TicketDedupWorkflowSupport.Require([], "input");
		ArgumentException exception = Assert.Throws<ArgumentException>(() => TicketDedupWorkflowSupport.Require(["first problem", "second problem"], "input"));

		// Assert
		Assert.Equal("input", exception.ParamName);
		Assert.Contains("first problem; second problem", exception.Message, StringComparison.Ordinal);
		Assert.Throws<ArgumentNullException>(() => TicketDedupWorkflowSupport.Require((IReadOnlyList<string>)null!, "input"));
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
		// Assert
		Assert.Empty(FlattenProbe.Flatten(new TicketDuplicateFindResultV1()));
		Assert.Throws<ArgumentNullException>(() => FlattenProbe.Flatten(null!));
	}

	#endregion
}
