// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using GoldBull.ServiceNow.DTFx.Harness;

namespace GoldBull.ServiceNow.DTFx;

/// <summary>
/// A custom JsonLogic operator for the tests: true when two texts have the same length.
/// </summary>
internal sealed class SameLengthOperator : IJsonLogicOperator
{
	/// <inheritdoc/>
	public string Name => "sameLength";

	/// <inheritdoc/>
	public int MinArguments => 2;

	/// <inheritdoc/>
	public int MaxArguments => 2;

	/// <inheritdoc/>
	public JsonNode? Evaluate(JsonLogicArguments arguments)
		=> (arguments[0]?.ToString() ?? string.Empty).Length == (arguments[1]?.ToString() ?? string.Empty).Length;
}

/// <summary>
/// A custom JsonLogic operator for the tests that always fails.
/// </summary>
internal sealed class BrokenOperator : IJsonLogicOperator
{
	/// <inheritdoc/>
	public string Name => "broken";

	/// <inheritdoc/>
	public JsonNode? Evaluate(JsonLogicArguments arguments)
		=> throw new InvalidOperationException("The operator is broken.");
}

/// <summary>
/// A custom JsonLogic operator for the tests that reads the current data, so the fields it reads cannot be told from the rule.
/// </summary>
internal sealed class DataReadingOperator : IJsonLogicOperator
{
	/// <inheritdoc/>
	public string Name => "readsData";

	/// <inheritdoc/>
	public bool ReadsData => true;

	/// <inheritdoc/>
	public JsonNode? Evaluate(JsonLogicArguments arguments)
		=> arguments.Data is JsonObject;
}

/// <summary>
/// Tests that the comparison rule of ticket dedup runs on the injected JsonLogic engine: a custom operator the engine knows is applied, one it lacks is rejected, and one that fails
/// fails the activity without a retry.
/// </summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class TicketDedupCustomOperatorTests
{
	private const string SAME_LENGTH_RULE = """{"sameLength":[{"var":"primary.short_description"},{"var":"candidate.short_description"}]}""";

	private static JsonLogicEngine EngineWith(params IJsonLogicOperator[] operators)
		=> new(operators);

	private static FakeTicketDedupActivities Fake(IJsonLogicEngine? engine)
	{
		FakeTicketDedupActivities fake = new(engine);
		fake.Add("g1", TicketTestData.Row("INC1", "abc"), TicketTestData.Row("INC2", "xyz"), TicketTestData.Row("INC3", "longer"));
		return fake;
	}

	/// <summary>
	/// Verifies that the validators take the operators from the engine they are given, and from the default engine when they get none.
	/// </summary>
	[Fact]
	public void Validators_WithACustomOperator_AcceptItOnlyWithAnEngineThatKnowsIt()
	{
		// Arrange
		JsonLogicEngine engine = EngineWith(new SameLengthOperator());
		TicketDedupInputV1 input = TicketTestData.Input("g1") with { ComparisonRule = TicketTestData.Rule(SAME_LENGTH_RULE) };
		TicketDuplicateFindRequestV1 request = TicketTestData.Find(SAME_LENGTH_RULE, "g1");

		// Act & Assert
		Assert.Empty(TicketDedupValidation.ValidateInputAll(input, engine));
		Assert.Null(TicketDedupValidation.ValidateInput(input, engine));
		Assert.Empty(TicketDedupValidation.ValidateFindRequestAll(request, engine));
		Assert.Null(TicketDedupValidation.ValidateFindRequest(request, engine));
		Assert.Contains("not a valid JsonLogic rule", Assert.Single(TicketDedupValidation.ValidateInputAll(input)), StringComparison.Ordinal);
		Assert.Contains("not a valid JsonLogic rule", Assert.Single(TicketDedupValidation.ValidateFindRequestAll(request)), StringComparison.Ordinal);
	}

	/// <summary>
	/// Verifies that a rule with a custom operator has the lower comparison ceiling, because the cost of the operator is not known.
	/// </summary>
	[Fact]
	public void ValidateFindRequestAll_WithACustomOperator_UsesTheCeilingOfTextRules()
	{
		// Arrange: one group of 1000 tickets is 499,500 pairs, above the ceiling of text rules (200,000) and below the ordinary one (2,000,000).
		JsonLogicEngine engine = EngineWith(new SameLengthOperator());
		TicketDuplicateFindRequestV1 custom = TicketTestData.Find(SAME_LENGTH_RULE, "g1") with { MaxTicketsPerGroup = 1000 };
		TicketDuplicateFindRequestV1 builtIn = TicketTestData.Find(TicketTestData.EQUAL_TITLES_RULE, "g1") with { MaxTicketsPerGroup = 1000 };

		// Act
		IReadOnlyList<string> customErrors = TicketDedupValidation.ValidateFindRequestAll(custom, engine);
		IReadOnlyList<string> builtInErrors = TicketDedupValidation.ValidateFindRequestAll(builtIn, engine);

		// Assert
		Assert.Contains("custom operator", Assert.Single(customErrors), StringComparison.Ordinal);
		Assert.Empty(builtInErrors);
	}

	/// <summary>
	/// Verifies that a rule with an operator that reads the data requires the caller to name the fields, like a path that is computed.
	/// </summary>
	[Fact]
	public void ValidateFindRequestAll_WithAnOperatorThatReadsTheData_RequiresComparisonFields()
	{
		// Arrange
		JsonLogicEngine engine = EngineWith(new DataReadingOperator());
		TicketDuplicateFindRequestV1 request = TicketTestData.Find("""{"readsData":[]}""", "g1");

		// Act
		IReadOnlyList<string> without = TicketDedupValidation.ValidateFindRequestAll(request, engine);
		IReadOnlyList<string> with = TicketDedupValidation.ValidateFindRequestAll(request with { ComparisonFields = ["short_description"] }, engine);

		// Assert
		Assert.Contains("ComparisonFields", Assert.Single(without), StringComparison.Ordinal);
		Assert.Empty(with);
	}

	/// <summary>
	/// Verifies that a find with a custom operator reports the duplicates that operator decides.
	/// </summary>
	[Fact]
	public async Task FindDuplicatesV1Async_WithACustomOperator_AppliesIt()
	{
		// Arrange
		FakeTicketDedupActivities fake = Fake(EngineWith(new SameLengthOperator()));

		// Act
		TicketDuplicateFindResultV1 result = await fake.FindDuplicatesV1Async(TicketTestData.Find(SAME_LENGTH_RULE, "g1"));

		// Assert
		Assert.Equal(["g1:INC1>g1:INC2"], TicketTestData.Flatten(result));
	}

	/// <summary>
	/// Verifies that a find with a custom operator the engine lacks is rejected before any ticket is read.
	/// </summary>
	[Fact]
	public async Task FindDuplicatesV1Async_WithAnOperatorTheEngineLacks_IsRejectedBeforeAnyQuery()
	{
		// Arrange
		FakeTicketDedupActivities fake = Fake(engine: null);

		// Act
		ArgumentException exception = await Assert.ThrowsAsync<ArgumentException>(() => fake.FindDuplicatesV1Async(TicketTestData.Find(SAME_LENGTH_RULE, "g1")));

		// Assert
		Assert.Contains("not a valid JsonLogic rule", exception.Message, StringComparison.Ordinal);
		Assert.Empty(fake.Queries);
	}

	/// <summary>
	/// Verifies that an operator that throws fails the find with the tickets it was comparing, not with a raw engine error.
	/// </summary>
	[Fact]
	public async Task FindDuplicatesV1Async_WhenACustomOperatorThrows_NamesTheTickets()
	{
		// Arrange
		FakeTicketDedupActivities fake = Fake(EngineWith(new BrokenOperator()));

		// Act
		InvalidOperationException exception = await Assert.ThrowsAsync<InvalidOperationException>(() => fake.FindDuplicatesV1Async(TicketTestData.Find("""{"broken":[1]}""", "g1")));

		// Assert
		Assert.Contains("INC1", exception.Message, StringComparison.Ordinal);
		Assert.Contains("INC2", exception.Message, StringComparison.Ordinal);
	}


	/// <summary>
	/// Verifies that an orchestration run whose host registered the operator accepts the rule, runs the find activity and reports its result.
	/// </summary>
	[Fact]
	public async Task Run_WithARegisteredOperator_AcceptsTheRule()
	{
		// Arrange
		await using TicketDedupOrchestrationHarness harness = await TicketDedupOrchestrationHarness.StartAsync(new HarnessOptions { ConfigureServices = static services => services.AddJsonLogicOperator(new SameLengthOperator()) });
		TicketDedupInputV1 input = TicketTestData.Input("g1") with { ComparisonRule = TicketTestData.Rule(SAME_LENGTH_RULE) };

		// Act
		HarnessRun<TicketDedupResultV1> run = await harness.RunDefaultAsync(input, TestContext.Current.CancellationToken);

		// Assert
		Assert.Equal(OrchestrationStatus.Completed, run.State.OrchestrationStatus);
		Assert.Single(harness.Default.FindRequests);
	}

	/// <summary>
	/// Verifies that an orchestration run whose host did not register the operator fails before any activity, as for any unknown operator.
	/// </summary>
	[Fact]
	public async Task Run_WithAnOperatorTheHostDidNotRegister_FailsBeforeAnyActivity()
	{
		// Arrange
		await using TicketDedupOrchestrationHarness harness = await TicketDedupOrchestrationHarness.StartAsync();
		TicketDedupInputV1 input = TicketTestData.Input("g1") with { ComparisonRule = TicketTestData.Rule(SAME_LENGTH_RULE) };

		// Act
		HarnessRun<TicketDedupResultV1> run = await harness.RunDefaultAsync(input, TestContext.Current.CancellationToken);

		// Assert
		Assert.Equal(OrchestrationStatus.Failed, run.State.OrchestrationStatus);
		Assert.Empty(harness.Default.FindRequests);
	}
}
