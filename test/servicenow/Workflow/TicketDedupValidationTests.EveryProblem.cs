// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Text.Encodings.Web;
using GoldBull.ServiceNow.Workflow.Planning;

namespace GoldBull.ServiceNow.Workflow;

public sealed partial class TicketDedupValidationTests
{
	#region Every problem at once

	private static TicketDuplicateResolveItemV1 Item(string duplicate, string primary)
		=> new(TicketTestData.Record("g2", duplicate), TicketTestData.Record("g1", primary));

	/// <summary>
	/// Verifies that an input with several unrelated problems reports each of them, in the order of the checks, and that the first-problem form is the first of them.
	/// </summary>
	[Fact]
	public void ValidateInputAll_WithSeveralProblems_ReportsEachInTheOrderOfTheChecks()
	{
		// Arrange
		TicketDedupInputV1 input = DerivedInput(new TicketDerivedFieldV1("bad-name", "description", [new TicketTextStepV1(TicketTextOp.Normalize)])) with
		{
			AssignmentGroups = ["g1", " "],
			ResolveBatchSize = 0,
			Retry = new TicketRetryPolicyV1 { MaxAttempts = 0 },
		};

		// Act
		IReadOnlyList<string> errors = TicketDedupValidation.ValidateInputAll(input);

		// Assert
		Assert.Collection(
			errors,
			static error => Assert.Equal("Assignment group #1 is blank.", error),
			static error => Assert.Contains("Derived field #0 has the name 'bad-name'", error, StringComparison.Ordinal),
			static error => Assert.Contains("the derived field 'body', which is not defined", error, StringComparison.Ordinal),
			static error => Assert.Contains("ResolveBatchSize must be between 1 and 200", error, StringComparison.Ordinal),
			static error => Assert.Contains("between 1 and 20 attempts", error, StringComparison.Ordinal));
		Assert.Equal(errors[0], TicketDedupValidation.ValidateInput(input));
	}

	/// <summary>
	/// Verifies that a valid value gives an empty list in every form, and no first problem.
	/// </summary>
	[Fact]
	public void ValidateAll_WithValidValues_ReturnsNothing()
	{
		// Arrange
		TicketDedupInputV1 input = TicketTestData.Input("g1", "g2");
		TicketDuplicateResolveRequestV1 resolve = new("incident", [Item("INC2", "INC1")], input.Resolution!);

		// Act and assert
		Assert.Empty(TicketDedupValidation.ValidateInputAll(input));
		Assert.Empty(TicketDedupValidation.ValidateFindRequestAll(input.ToFindRequest()));
		Assert.Empty(TicketDedupValidation.ValidateResolveRequestAll(resolve));
		Assert.Null(TicketDedupValidation.ValidateResolveRequest(resolve));
	}

	/// <summary>
	/// Verifies that for every kind of invalid input the first-problem form returns the first entry of the list form, so the two cannot drift.
	/// </summary>
	[Fact]
	public void ValidateInput_ReturnsTheFirstEntryOfValidateInputAll()
	{
		// Arrange
		TicketDedupInputV1 valid = TicketTestData.Input("g1", "g2");
		TicketDedupInputV1[] inputs =
		[
			valid with { TicketType = " " },
			valid with { AssignmentGroups = [] },
			valid with { AssignmentGroups = null! },
			valid with { AssignmentGroups = ["g1", "G1"] },
			valid with { ComparisonRule = null! },
			valid with { ComparisonRule = TicketTestData.Rule("""{"bogus":[1]}""") },
			valid with { Fields = null! },
			valid with { MaxTicketsPerGroup = 0 },
			valid with { Scope = (TicketDedupScope)42 },
			valid with { TicketFilter = "a\nb" },
			valid with { ResolveBatchSize = 0 },
			valid with { Retry = new TicketRetryPolicyV1 { MaxAttempts = 99 } },
			valid with { ServiceKey = " " },
			valid with { MaxTicketsPerGroup = 5000, TicketFilter = "a\nb", ResolveBatchSize = 0 },
		];

		// Act and assert
		foreach (TicketDedupInputV1 input in inputs)
		{
			IReadOnlyList<string> errors = TicketDedupValidation.ValidateInputAll(input);
			Assert.NotEmpty(errors);
			Assert.Equal(errors[0], TicketDedupValidation.ValidateInput(input));
			Assert.Equal(errors[0], TicketDedupValidation.ValidateFindRequest(input.ToFindRequest()) ?? errors[0]);
		}
	}

	/// <summary>
	/// Verifies that the list is cut at the limit and keeps the problems that come first, so a badly broken input cannot produce an unbounded list.
	/// </summary>
	[Fact]
	public void ValidateInputAll_WithMoreProblemsThanTheLimit_KeepsTheFirstOnes()
	{
		// Arrange
		TicketDedupInputV1 input = TicketTestData.Input([.. Enumerable.Repeat(" ", ServiceNowWorkflowConstants.MAX_ASSIGNMENT_GROUPS)]) with { TicketType = " ", ResolveBatchSize = 0 };

		// Act
		IReadOnlyList<string> errors = TicketDedupValidation.ValidateInputAll(input);

		// Assert
		Assert.Equal(ServiceNowWorkflowConstants.MAX_VALIDATION_MESSAGES, errors.Count);
		Assert.Equal("The ticket type is required.", errors[0]);
		Assert.Equal("Assignment group #0 is blank.", errors[1]);
		Assert.Equal($"Assignment group #{ServiceNowWorkflowConstants.MAX_VALIDATION_MESSAGES - 2} is blank.", errors[^1]);
		Assert.DoesNotContain(errors, static error => error.Contains("ResolveBatchSize", StringComparison.Ordinal));
	}

	/// <summary>
	/// Verifies that a list of groups that cannot be used (too many) is reported once, and that the checks that count on its size, and the budget estimate, are left out.
	/// </summary>
	[Fact]
	public void ValidateInputAll_WithTooManyGroups_SkipsTheChecksThatNeedTheirCount()
	{
		// Arrange
		string[] groups = [.. Enumerable.Range(1, ServiceNowWorkflowConstants.MAX_ASSIGNMENT_GROUPS + 5).Select(static index => "g" + index.ToString(CultureInfo.InvariantCulture))];
		TicketDedupInputV1 input = TicketTestData.Input(groups) with { MaxTicketsPerGroup = ServiceNowWorkflowConstants.MAX_TICKETS_PER_GROUP };

		// Act
		IReadOnlyList<string> errors = TicketDedupValidation.ValidateInputAll(input);

		// Assert
		string error = Assert.Single(errors);
		Assert.Contains("at most 20 assignment groups", error, StringComparison.Ordinal);
	}

	/// <summary>
	/// Verifies that the budget estimate still runs next to a problem that does not concern it, and is left out when the limits it rests on are wrong.
	/// </summary>
	[Fact]
	public void ValidateInputAll_ChecksTheBudgetOnlyWhenTheLimitsHold()
	{
		// Arrange
		TicketDedupInputV1 valid = TicketTestData.Input("g1", "g2");

		// Act
		IReadOnlyList<string> overBudget = TicketDedupValidation.ValidateInputAll(valid with { MaxTicketsPerGroup = ServiceNowWorkflowConstants.MAX_TICKETS_PER_GROUP, ResolveBatchSize = 0 });
		IReadOnlyList<string> badLimit = TicketDedupValidation.ValidateInputAll(valid with { MaxTicketsPerGroup = 0 });

		// Assert
		Assert.Equal(2, overBudget.Count);
		Assert.Contains("evaluated up to", overBudget[0], StringComparison.Ordinal);
		Assert.Contains("ResolveBatchSize", overBudget[1], StringComparison.Ordinal);
		string limit = Assert.Single(badLimit);
		Assert.Contains("MaxTicketsPerGroup must be between 1 and 5000", limit, StringComparison.Ordinal);
	}

	/// <summary>
	/// Verifies that a rule that does not parse is reported next to the other problems, and that what depends on the rule (its fields, the derived names it reads, the budget, the conflict
	/// between field names) is left out instead of being judged without it.
	/// </summary>
	[Fact]
	public void ValidateInputAll_WithARuleThatDoesNotParse_SkipsTheChecksThatNeedIt()
	{
		// Arrange
		TicketDedupInputV1 input = TicketTestData.Input("g1", "G1") with
		{
			ComparisonRule = TicketTestData.Rule("""{"bogus":[1]}"""),
			Fields = ["cmdb_ci"],
			ComparisonFields = ["cmdb_ci.name"],
		};

		// Act
		IReadOnlyList<string> errors = TicketDedupValidation.ValidateInputAll(input);

		// Assert
		Assert.Collection(
			errors,
			static error => Assert.Contains("repeats an earlier group", error, StringComparison.Ordinal),
			static error => Assert.Contains("not a valid JsonLogic rule", error, StringComparison.Ordinal));
	}

	/// <summary>
	/// Verifies that a rule that is missing is reported with the problems that come before it, without failing on the missing value.
	/// </summary>
	[Fact]
	public void ValidateInputAll_WithoutARule_ReportsItAfterTheGroups()
	{
		// Act
		IReadOnlyList<string> errors = TicketDedupValidation.ValidateInputAll(TicketTestData.Input() with { ComparisonRule = null!, AssignmentGroups = [" "] });

		// Assert
		Assert.Equal(["Assignment group #0 is blank.", "A comparison rule is required."], errors);
	}

	/// <summary>
	/// Verifies that an input without a list of groups, which a deserializer can produce, is reported instead of failing the validation.
	/// </summary>
	[Fact]
	public void ValidateInputAll_WithoutGroups_ReportsThemAlongWithTheOtherProblems()
	{
		// Act
		IReadOnlyList<string> errors = TicketDedupValidation.ValidateInputAll(TicketTestData.Input() with { AssignmentGroups = null!, TicketType = " ", ResolveBatchSize = 0 });

		// Assert
		Assert.Collection(
			errors,
			static error => Assert.Equal("The ticket type is required.", error),
			static error => Assert.Equal("At least one assignment group is required.", error),
			static error => Assert.Contains("ResolveBatchSize", error, StringComparison.Ordinal));
	}

	/// <summary>
	/// Verifies that null lists are reported once, that the checks that need them are left out, and that the checks that do not still run.
	/// </summary>
	[Fact]
	public void ValidateInputAll_WithANullList_StillChecksTheRest()
	{
		// Act
		IReadOnlyList<string> errors = TicketDedupValidation.ValidateInputAll(TicketTestData.Input() with { Fields = null!, TicketType = " ", TicketFilter = "a\nb" });

		// Assert
		Assert.Collection(
			errors,
			static error => Assert.Equal("The ticket type is required.", error),
			static error => Assert.Contains("must be lists", error, StringComparison.Ordinal),
			static error => Assert.Contains("control characters", error, StringComparison.Ordinal));
	}

	/// <summary>
	/// Verifies that a field name that is not valid is reported and that the conflict between field names, which needs every name to be valid, is left out.
	/// </summary>
	[Fact]
	public void ValidateInputAll_WithAnInvalidFieldName_SkipsTheConflictCheck()
	{
		// Act
		IReadOnlyList<string> errors = TicketDedupValidation.ValidateInputAll(TicketTestData.Input() with { Fields = ["cmdb_ci", "bad name"], ComparisonFields = ["cmdb_ci.name"] });

		// Assert
		string error = Assert.Single(errors);
		Assert.Contains("Fields #1 'bad name'", error, StringComparison.Ordinal);
	}

	/// <summary>
	/// Verifies that every problem of the derived fields is reported: each field, each step, and the names the rule reads that nothing defines.
	/// </summary>
	[Fact]
	public void ValidateInputAll_WithSeveralDerivedProblems_ReportsEachOne()
	{
		// Arrange
		TicketTextStepV1 noPattern = new(TicketTextOp.Extract);
		TicketDedupInputV1 input = TicketTestData.Input() with
		{
			ComparisonRule = TicketTestData.Rule("""{"==":[{"var":"primary.derived.one"},{"var":"candidate.derived.two"}]}"""),
			DerivedFields =
			[
				new TicketDerivedFieldV1("one", "description", [noPattern, noPattern]),
				new TicketDerivedFieldV1("one", "description", []),
			],
		};

		// Act
		IReadOnlyList<string> errors = TicketDedupValidation.ValidateInputAll(input);

		// Assert
		Assert.Equal(5, errors.Count);
		Assert.Contains("step #0", errors[0], StringComparison.Ordinal);
		Assert.Contains("step #1", errors[1], StringComparison.Ordinal);
		Assert.Contains("used twice", errors[2], StringComparison.Ordinal);
		Assert.Contains("needs at least one step", errors[3], StringComparison.Ordinal);
		Assert.Contains("derived field 'two', which is not defined", errors[4], StringComparison.Ordinal);
	}

	/// <summary>
	/// Verifies that the resolve request reports its ticket type, each bad item and each bad resolution field.
	/// </summary>
	[Fact]
	public void ValidateResolveRequestAll_WithSeveralProblems_ReportsEachOne()
	{
		// Arrange
		TicketResolutionV1 resolution = new(new Dictionary<string, string> { ["bad-name"] = "x", ["close_notes"] = "see {primary.nope}" });
		TicketDuplicateResolveRequestV1 request = new(
			" ",
			[Item("INC2", "INC1") with { Duplicate = new TicketRecordV1(" ", "x", "g2") }, Item("INC3", "INC1"), Item("INC4", "INC1") with { Primary = new TicketRecordV1("INC1", "x", " ") }],
			resolution);

		// Act
		IReadOnlyList<string> errors = TicketDedupValidation.ValidateResolveRequestAll(request);

		// Assert
		Assert.Equal(5, errors.Count);
		Assert.Contains("ticket type", errors[0], StringComparison.Ordinal);
		Assert.Contains("Item #0", errors[1], StringComparison.Ordinal);
		Assert.Contains("Item #2", errors[2], StringComparison.Ordinal);
		Assert.Contains("'bad-name'", errors[3], StringComparison.Ordinal);
		Assert.Contains("close_notes", errors[4], StringComparison.Ordinal);
		Assert.Equal(errors[0], TicketDedupValidation.ValidateResolveRequest(request));
	}

	/// <summary>
	/// Verifies that a resolve request with no items still has its resolution checked.
	/// </summary>
	[Fact]
	public void ValidateResolveRequestAll_WithoutItemsAndWithoutAResolution_ReportsBoth()
	{
		// Act
		IReadOnlyList<string> errors = TicketDedupValidation.ValidateResolveRequestAll(new TicketDuplicateResolveRequestV1("incident", [], new TicketResolutionV1(new Dictionary<string, string>())));

		// Assert
		Assert.Collection(
			errors,
			static error => Assert.Contains("At least one duplicate", error, StringComparison.Ordinal),
			static error => Assert.Contains("DryRun", error, StringComparison.Ordinal));
	}

	/// <summary>
	/// Verifies how the problems are joined into one message: separated by a semicolon, nothing for none, and cut to the length a result keeps.
	/// </summary>
	[Fact]
	public void Join_SeparatesTheProblemsAndBoundsTheLength()
	{
		// Arrange
		string[] long200 = [new string('a', 200), new string('b', 200), new string('c', 200)];

		// Act
		string none = TicketDedupValidation.Join([]);
		string one = TicketDedupValidation.Join(["only"]);
		string two = TicketDedupValidation.Join(["first", "second"]);
		string cut = TicketDedupValidation.Join(long200);

		// Assert
		Assert.Equal(string.Empty, none);
		Assert.Equal("only", one);
		Assert.Equal("first; second", two);
		Assert.Equal(ServiceNowWorkflowConstants.MAX_ERROR_LENGTH, cut.Length);
		Assert.EndsWith("...", cut, StringComparison.Ordinal);
		Assert.StartsWith(new string('a', 200) + "; " + new string('b', 200) + "; ", cut, StringComparison.Ordinal);
		Assert.Throws<ArgumentNullException>(() => TicketDedupValidation.Join(null!));
	}

	/// <summary>
	/// Verifies that the validation hands back the rule it parsed when the request is valid, and nothing when the rule did not parse, so that the step parses it once.
	/// </summary>
	[Fact]
	public void ValidateFindRequestWithRule_ReturnsTheParsedRule()
	{
		// Arrange
		TicketDuplicateFindRequestV1 valid = TicketTestData.Input().ToFindRequest();
		TicketDuplicateFindRequestV1 invalid = valid with { ComparisonRule = TicketTestData.Rule("""{"bogus":[1]}""") };

		// Act
		IReadOnlyList<string> validErrors = TicketDedupValidation.ValidateFindRequestWithRule(valid, JsonLogicEngine.Default, out TicketComparisonRule? rule);
		IReadOnlyList<string> invalidErrors = TicketDedupValidation.ValidateFindRequestWithRule(invalid, JsonLogicEngine.Default, out TicketComparisonRule? missing);

		// Assert
		Assert.Empty(validErrors);
		Assert.NotNull(rule);
		Assert.Equal(["short_description"], rule.Analysis.FieldPaths);
		Assert.NotEmpty(invalidErrors);
		Assert.Null(missing);
	}

	/// <summary>
	/// Verifies that a missing value is an argument error in every form.
	/// </summary>
	[Fact]
	public void ValidateAll_WithNull_Throws()
	{
		// Act and assert
		Assert.Throws<ArgumentNullException>(() => TicketDedupValidation.ValidateInputAll(null!));
		Assert.Throws<ArgumentNullException>(() => TicketDedupValidation.ValidateFindRequestAll(null!));
		Assert.Throws<ArgumentNullException>(() => TicketDedupValidation.ValidateResolveRequestAll(null!));
	}

	#endregion
}
