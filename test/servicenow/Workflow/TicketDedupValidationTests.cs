// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Text.Encodings.Web;
using GoldBull.ServiceNow.Workflow.Planning;

namespace GoldBull.ServiceNow.Workflow;

/// <summary>
/// Unit tests for <see cref="TicketDedupValidation"/>: what an input, a resolution and the step requests must satisfy before anything is scheduled or queried.
/// </summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class TicketDedupValidationTests
{
	private const string DERIVED_RULE = """{"==":[{"var":"primary.derived.body"},{"var":"candidate.derived.body"}]}""";
	private const string TEXT_RULE = """{"~=":[{"var":"candidate.short_description"},"^db"]}""";
	private const string COLLECTION_RULE = """{"some":[{"var":"primary.tags"},{"==":[{"var":""},"x"]}]}""";

	// The compact text the length limit is measured on: the characters a pattern is typed with ('+', '<', '>', '&', ''') are written as they are.
	private static readonly JsonSerializerOptions _compactOptions = new() { Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping };

	private static JsonObject RuleWithLiteral(string literal)
		=> TicketTestData.Rule($$"""{"==":[{"var":"primary.short_description"},"{{literal}}"]}""");

	private static TicketDerivedFieldV1 BodyField(params TicketTextStepV1[] steps)
		=> new("body", "description", steps.Length == 0 ? [new TicketTextStepV1(TicketTextOp.ExcludeLines) { Mode = TicketLineMatchMode.StartsWith, Pattern = "Sent from" }] : steps);

	private static TicketDedupInputV1 DerivedInput(params TicketDerivedFieldV1[] fields)
		=> TicketTestData.Input() with { ComparisonRule = TicketTestData.Rule(DERIVED_RULE), DerivedFields = fields.Length == 0 ? [BodyField()] : fields };

	private static string Invalid(TicketDedupInputV1 input)
	{
		string? error = TicketDedupValidation.ValidateInput(input);
		Assert.NotNull(error);
		return error;
	}

	#region Valid inputs

	/// <summary>
	/// Verifies that a minimal input, and the same input with two groups, are valid.
	/// </summary>
	[Fact]
	public void ValidateInput_WithAMinimalInput_IsValid()
	{
		// Act and assert
		Assert.Null(TicketDedupValidation.ValidateInput(TicketTestData.Input()));
		Assert.Null(TicketDedupValidation.ValidateInput(TicketTestData.Input("g1", "g2")));
	}

	/// <summary>
	/// Verifies that an input that uses every option is valid.
	/// </summary>
	[Fact]
	public void ValidateInput_WithEveryOption_IsValid()
	{
		// Arrange
		TicketDedupInputV1 input = DerivedInput() with
		{
			TicketFilter = "active=true^priority<3",
			Fields = ["number", "short_description", "cmdb_ci.name"],
			ComparisonFields = ["short_description"],
			ExactMatchFields = ["cmdb_ci.sys_id"],
			Scope = TicketDedupScope.All,
			OrderBy = "opened_at",
			OrderDescending = true,
			MaxTicketsPerGroup = 1000,
			UseDisplayValues = true,
			ResolveBatchSize = 20,
			ServiceKey = "prod",
			Retry = new TicketRetryPolicyV1 { MaxAttempts = 5, FirstInterval = TimeSpan.FromSeconds(1), BackoffCoefficient = 1.5, MaxInterval = TimeSpan.FromSeconds(30) },
		};

		// Act and assert
		Assert.Null(TicketDedupValidation.ValidateInput(input));
	}

	/// <summary>
	/// Verifies that a null argument is a programming error and not a validation result.
	/// </summary>
	[Fact]
	public void Validate_WithANullArgument_Throws()
	{
		// Act and assert
		Assert.Throws<ArgumentNullException>(() => TicketDedupValidation.ValidateInput(null!));
		Assert.Throws<ArgumentNullException>(() => TicketDedupValidation.ValidateFindRequest(null!));
		Assert.Throws<ArgumentNullException>(() => TicketDedupValidation.ValidateResolveRequest(null!));
	}

	#endregion

	#region Ticket type, groups and scope

	/// <summary>
	/// Verifies that a blank or too long ticket type is rejected.
	/// </summary>
	/// <param name="ticketType">The ticket type.</param>
	[Theory]
	[InlineData("")]
	[InlineData("  ")]
	public void ValidateInput_WithABlankTicketType_IsRejected(string ticketType)
	{
		// Act and assert
		Assert.Contains("ticket type", Invalid(TicketTestData.Input() with { TicketType = ticketType }), StringComparison.Ordinal);
		Assert.Contains("ticket type", Invalid(TicketTestData.Input() with { TicketType = new string('x', 129) }), StringComparison.Ordinal);
	}

	/// <summary>
	/// Verifies the checks on the list of assignment groups: some, within the cap, none blank, none repeated, none too long.
	/// </summary>
	[Fact]
	public void ValidateInput_WithBadGroups_IsRejected()
	{
		// Act and assert
		Assert.Contains("At least one", Invalid(TicketTestData.Input() with { AssignmentGroups = [] }), StringComparison.Ordinal);
		Assert.Contains("at most 20", Invalid(TicketTestData.Input([.. Enumerable.Range(1, 21).Select(index => "g" + index)])), StringComparison.Ordinal);
		Assert.Contains("#1 is blank", Invalid(TicketTestData.Input("g1", " ")), StringComparison.Ordinal);
		Assert.Contains("#1 repeats", Invalid(TicketTestData.Input("Network", "network")), StringComparison.Ordinal);
		Assert.Contains("#0 is longer", Invalid(TicketTestData.Input(new string('x', 257))), StringComparison.Ordinal);
	}

	/// <summary>
	/// Verifies that the scope is validated as the effective scope: an explicit cross-group scope needs two groups, the others do not.
	/// </summary>
	[Fact]
	public void ValidateInput_ChecksTheEffectiveScope()
	{
		// Act and assert
		Assert.Contains("at least two", Invalid(TicketTestData.Input("g1") with { Scope = TicketDedupScope.CrossGroup }), StringComparison.Ordinal);
		Assert.Null(TicketDedupValidation.ValidateInput(TicketTestData.Input("g1") with { Scope = TicketDedupScope.WithinGroup }));
		Assert.Null(TicketDedupValidation.ValidateInput(TicketTestData.Input("g1") with { Scope = TicketDedupScope.All }));
		Assert.Null(TicketDedupValidation.ValidateInput(TicketTestData.Input("g1", "g2") with { Scope = TicketDedupScope.CrossGroup }));
		Assert.Contains("scope", Invalid(TicketTestData.Input() with { Scope = (TicketDedupScope)99 }), StringComparison.Ordinal);
	}

	/// <summary>
	/// Verifies the limits on the number of tickets per group and in total.
	/// </summary>
	[Fact]
	public void ValidateInput_WithBadTicketLimits_IsRejected()
	{
		// Act and assert
		Assert.Contains("MaxTicketsPerGroup", Invalid(TicketTestData.Input() with { MaxTicketsPerGroup = 0 }), StringComparison.Ordinal);
		Assert.Contains("MaxTicketsPerGroup", Invalid(TicketTestData.Input() with { MaxTicketsPerGroup = 5001 }), StringComparison.Ordinal);
		Assert.Contains("10000", Invalid(TicketTestData.Input("g1", "g2", "g3") with { MaxTicketsPerGroup = 4000, ExactMatchFields = ["cmdb_ci"] }), StringComparison.Ordinal);
		Assert.Null(TicketDedupValidation.ValidateInput(TicketTestData.Input("g1", "g2") with { MaxTicketsPerGroup = 5000, ExactMatchFields = ["cmdb_ci"] }));
	}

	/// <summary>
	/// Verifies the checks on the product-native filter.
	/// </summary>
	[Fact]
	public void ValidateInput_WithABadFilter_IsRejected()
	{
		// Act and assert
		Assert.Contains("longer than", Invalid(TicketTestData.Input() with { TicketFilter = new string('x', 4097) }), StringComparison.Ordinal);
		Assert.Contains("control characters", Invalid(TicketTestData.Input() with { TicketFilter = "active=true\nOR x" }), StringComparison.Ordinal);
		Assert.Null(TicketDedupValidation.ValidateInput(TicketTestData.Input() with { TicketFilter = "active=true^NQstate=1" }));
	}

	#endregion

	#region Field names

	/// <summary>
	/// Verifies that a name that is not a plain or dotted field name is rejected in each list.
	/// </summary>
	/// <param name="name">The field name.</param>
	[Theory]
	[InlineData("bad name")]
	[InlineData("1abc")]
	[InlineData("a..b")]
	[InlineData("a-b")]
	[InlineData(".a")]
	[InlineData("a.")]
	[InlineData("")]
	[InlineData("   ")]
	public void ValidateInput_WithAnInvalidFieldName_IsRejected(string name)
	{
		// Act and assert
		Assert.Contains("Fields #0", Invalid(TicketTestData.Input() with { Fields = [name] }), StringComparison.Ordinal);
		Assert.Contains("ComparisonFields #0", Invalid(TicketTestData.Input() with { ComparisonFields = [name] }), StringComparison.Ordinal);
		Assert.Contains("ExactMatchFields #0", Invalid(TicketTestData.Input() with { ExactMatchFields = [name] }), StringComparison.Ordinal);
		Assert.Contains("OrderBy", Invalid(TicketTestData.Input() with { OrderBy = name }), StringComparison.Ordinal);
	}

	/// <summary>
	/// Verifies that the name reserved for the derived fields cannot be a ticket field, whatever its case.
	/// </summary>
	/// <param name="name">The field name.</param>
	[Theory]
	[InlineData("derived")]
	[InlineData("Derived.x")]
	public void ValidateInput_WithTheReservedName_IsRejected(string name)
	{
		// Act and assert
		Assert.Contains("reserved", Invalid(TicketTestData.Input() with { Fields = [name] }), StringComparison.Ordinal);
	}

	/// <summary>
	/// Verifies that a list of fields over the cap is rejected.
	/// </summary>
	[Fact]
	public void ValidateInput_WithTooManyFields_IsRejected()
	{
		// Arrange
		string[] fields = [.. Enumerable.Range(0, 65).Select(index => "f" + index)];

		// Act and assert
		Assert.Contains("at most 64", Invalid(TicketTestData.Input() with { Fields = fields }), StringComparison.Ordinal);
	}

	/// <summary>
	/// Verifies that a field cannot be both a value and the start of another field's dotted name, across the lists and the rule.
	/// </summary>
	[Fact]
	public void ValidateInput_WithALeafAndAPrefix_IsRejected()
	{
		// Act and assert
		Assert.Contains("cmdb_ci", Invalid(TicketTestData.Input() with { Fields = ["cmdb_ci", "number"], ComparisonFields = ["cmdb_ci.name"] }), StringComparison.Ordinal);
		TicketDedupInputV1 byRule = TicketTestData.Input() with
		{
			Fields = ["cmdb_ci"],
			ComparisonRule = TicketTestData.Rule("""{"==":[{"var":"primary.cmdb_ci.name"},{"var":"candidate.cmdb_ci.name"}]}"""),
		};
		Assert.Contains("cmdb_ci", Invalid(byRule), StringComparison.Ordinal);
	}

	/// <summary>
	/// Verifies that null lists, which a deserializer can produce, are rejected rather than failing later.
	/// </summary>
	[Fact]
	public void ValidateFindRequest_WithANullList_IsRejected()
	{
		// Arrange
		TicketDuplicateFindRequestV1 request = TicketTestData.Find(TicketTestData.EQUAL_TITLES_RULE) with { Fields = null! };

		// Act and assert
		Assert.Contains("not null", TicketDedupValidation.ValidateFindRequest(request), StringComparison.Ordinal);
	}

	#endregion

	#region The comparison rule

	/// <summary>
	/// Verifies that a rule that is an empty object, has more than one operator, uses an unknown operator, or reads outside the comparison data is rejected.
	/// </summary>
	/// <param name="rule">The rule.</param>
	[Theory]
	[InlineData("{}")]
	[InlineData("""{"==":[1,1],"!=":[1,2]}""")]
	[InlineData("""{"bogus":[1]}""")]
	[InlineData("""{"==":[{"var":"other.x"},1]}""")]
	[InlineData("""{"==":[{"var":"primaryGroup.x"},1]}""")]
	public void ValidateInput_WithAnInvalidRule_IsRejected(string rule)
	{
		// Act and assert
		Assert.NotNull(Invalid(TicketTestData.Input() with { ComparisonRule = TicketTestData.Rule(rule) }));
	}

	/// <summary>
	/// Verifies that an input without a rule, which a deserializer produces when the member is missing, is rejected with a clear message instead of failing later.
	/// </summary>
	[Fact]
	public void ValidateInput_WithoutARule_IsRejected()
	{
		// Act and assert
		Assert.Equal("A comparison rule is required.", Invalid(TicketTestData.Input() with { ComparisonRule = null! }));
	}

	/// <summary>
	/// Verifies that a field the rule reads is checked like any other field name.
	/// </summary>
	[Fact]
	public void ValidateInput_WithARuleFieldThatIsNotAFieldName_IsRejected()
	{
		// Arrange
		TicketDedupInputV1 input = TicketTestData.Input() with { ComparisonRule = TicketTestData.Rule("""{"==":[{"var":"primary.bad-name"},{"var":"candidate.bad-name"}]}""") };

		// Act and assert
		Assert.Contains("bad-name", Invalid(input), StringComparison.Ordinal);
	}

	/// <summary>
	/// Verifies that a rule whose fields cannot be told from the rule alone is rejected without comparison fields and accepted with them.
	/// </summary>
	/// <param name="rule">The rule.</param>
	[Theory]
	[InlineData("""{"==":[{"var":{"cat":["primary.","short_description"]}},"x"]}""")]
	[InlineData("""{"!!":[{"missing":["primary.short_description"]}]}""")]
	[InlineData("""{"==":[{"var":"primary"},{"var":"candidate"}]}""")]
	[InlineData(COLLECTION_RULE)]
	public void ValidateInput_WithAFailClosedRule_NeedsComparisonFields(string rule)
	{
		// Arrange
		TicketDedupInputV1 input = TicketTestData.Input() with { ComparisonRule = TicketTestData.Rule(rule) };

		// Act and assert
		Assert.Contains("ComparisonFields", Invalid(input), StringComparison.Ordinal);
		Assert.Null(TicketDedupValidation.ValidateInput(input with { ComparisonFields = ["short_description", "tags"] }));
	}

	/// <summary>
	/// Verifies that the length limit is measured on the compact text of the rule: a rule that is exactly at the limit is valid, one character more is rejected with the limit named.
	/// </summary>
	[Fact]
	public void ValidateInput_MeasuresTheRuleLengthOnTheCompactText()
	{
		// Arrange
		int overhead = RuleWithLiteral(string.Empty).ToJsonString(_compactOptions).Length;
		JsonObject atLimit = RuleWithLiteral(new string('x', ServiceNowWorkflowConstants.MAX_RULE_LENGTH - overhead));
		JsonObject overLimit = RuleWithLiteral(new string('x', ServiceNowWorkflowConstants.MAX_RULE_LENGTH - overhead + 1));

		// Act and assert
		Assert.Equal(ServiceNowWorkflowConstants.MAX_RULE_LENGTH, atLimit.ToJsonString(_compactOptions).Length);
		Assert.Null(TicketDedupValidation.ValidateInput(TicketTestData.Input() with { ComparisonRule = atLimit }));
		string error = Invalid(TicketTestData.Input() with { ComparisonRule = overLimit });
		Assert.Contains($"longer than {ServiceNowWorkflowConstants.MAX_RULE_LENGTH} characters", error, StringComparison.Ordinal);
	}

	/// <summary>
	/// Verifies that the characters a pattern is typed with, <c>+ &lt; &gt; &amp; '</c>, count as one character each when the length limit is measured, although the default JSON encoder would write each of them as a six-character escape.
	/// </summary>
	[Fact]
	public void ValidateInput_CountsPatternCharactersAsSingleCharacters()
	{
		// Arrange: a literal made only of the characters the default encoder escapes, sized so that the compact text is exactly at the limit.
		const string special = "+<>&'";
		int overhead = RuleWithLiteral(string.Empty).ToJsonString(_compactOptions).Length;
		int fill = ServiceNowWorkflowConstants.MAX_RULE_LENGTH - overhead;
		string literal = string.Concat(Enumerable.Repeat(special, (fill / special.Length) + 1))[..fill];
		JsonObject atLimit = RuleWithLiteral(literal);
		JsonObject overLimit = RuleWithLiteral(literal + "+");

		// Act and assert
		Assert.Equal(ServiceNowWorkflowConstants.MAX_RULE_LENGTH, atLimit.ToJsonString(_compactOptions).Length);
		Assert.True(atLimit.ToJsonString().Length > ServiceNowWorkflowConstants.MAX_RULE_LENGTH, "The default encoder writes the same rule longer than the limit.");
		Assert.Null(TicketDedupValidation.ValidateInput(TicketTestData.Input() with { ComparisonRule = atLimit }));
		Assert.Contains($"longer than {ServiceNowWorkflowConstants.MAX_RULE_LENGTH} characters", Invalid(TicketTestData.Input() with { ComparisonRule = overLimit }), StringComparison.Ordinal);
	}

	#endregion

	#region Derived fields

	/// <summary>
	/// Verifies that a derived field that the rule reads is valid.
	/// </summary>
	[Fact]
	public void ValidateInput_WithADerivedField_IsValid()
	{
		// Act and assert
		Assert.Null(TicketDedupValidation.ValidateInput(DerivedInput()));
	}

	/// <summary>
	/// Verifies that the rule may read only the derived fields that are defined.
	/// </summary>
	[Fact]
	public void ValidateInput_WithAnUndefinedDerivedReference_IsRejected()
	{
		// Arrange
		TicketDedupInputV1 input = TicketTestData.Input() with { ComparisonRule = TicketTestData.Rule(DERIVED_RULE) };

		// Act and assert
		Assert.Contains("'body', which is not defined", Invalid(input), StringComparison.Ordinal);
	}

	/// <summary>
	/// Verifies that a derived field that the rule does not read is still validated.
	/// </summary>
	[Fact]
	public void ValidateInput_WithAnUnusedButInvalidDerivedField_IsRejected()
	{
		// Arrange
		TicketDedupInputV1 input = TicketTestData.Input() with { DerivedFields = [new TicketDerivedFieldV1("bad name", "description", [new TicketTextStepV1(TicketTextOp.Normalize)])] };

		// Act and assert
		Assert.Contains("not valid", Invalid(input), StringComparison.Ordinal);
	}

	/// <summary>
	/// Verifies the checks on the derived fields themselves: the cap, the names, the source and the steps.
	/// </summary>
	[Fact]
	public void ValidateInput_WithBadDerivedFields_IsRejected()
	{
		// Arrange
		TicketTextStepV1 normalize = new(TicketTextOp.Normalize);

		// Act and assert
		Assert.Contains("at most 8", Invalid(DerivedInput([.. Enumerable.Range(0, 9).Select(index => new TicketDerivedFieldV1("f" + index, "description", [normalize]))])), StringComparison.Ordinal);
		Assert.Contains("used twice", Invalid(DerivedInput(BodyField(), BodyField())), StringComparison.Ordinal);
		Assert.Contains("name", Invalid(DerivedInput(new TicketDerivedFieldV1("1x", "description", [normalize]))), StringComparison.Ordinal);
		Assert.Contains("name", Invalid(DerivedInput(new TicketDerivedFieldV1(new string('x', 65), "description", [normalize]))), StringComparison.Ordinal);
		Assert.Contains("source", Invalid(DerivedInput(new TicketDerivedFieldV1("body", " ", [normalize]))), StringComparison.Ordinal);
		Assert.Contains("source", Invalid(DerivedInput(new TicketDerivedFieldV1("body", "bad-source", [normalize]))), StringComparison.Ordinal);
		Assert.Contains("at least one step", Invalid(DerivedInput(new TicketDerivedFieldV1("body", "description", []))), StringComparison.Ordinal);
		Assert.Contains("at most 8", Invalid(DerivedInput(new TicketDerivedFieldV1("body", "description", [.. Enumerable.Repeat(normalize, 9)]))), StringComparison.Ordinal);
	}

	/// <summary>
	/// Verifies that a step with a missing mode, an empty value or an unsupported regular expression is rejected with the field and the step named.
	/// </summary>
	[Fact]
	public void ValidateInput_WithBadSteps_IsRejectedNamingTheStep()
	{
		// Act and assert
		string noMode = Invalid(DerivedInput(BodyField(new TicketTextStepV1(TicketTextOp.ExcludeLines) { Pattern = "x" })));
		Assert.Contains("'body', step #0", noMode, StringComparison.Ordinal);
		Assert.Contains("Mode", noMode, StringComparison.Ordinal);

		string emptyValue = Invalid(DerivedInput(BodyField(new TicketTextStepV1(TicketTextOp.Normalize), new TicketTextStepV1(TicketTextOp.IncludeLines) { Mode = TicketLineMatchMode.Contains, Pattern = string.Empty })));
		Assert.Contains("step #1", emptyValue, StringComparison.Ordinal);

		string lookaround = Invalid(DerivedInput(BodyField(new TicketTextStepV1(TicketTextOp.Extract) { Pattern = "(?<=a)b" })));
		Assert.Contains("step #0", lookaround, StringComparison.Ordinal);
	}

	#endregion

	#region The comparison budget

	/// <summary>
	/// Verifies that a group sized to just under the normal ceiling is accepted and one over it is rejected, until exact-match fields narrow the comparison.
	/// </summary>
	[Fact]
	public void ValidateInput_AtTheNormalCeiling_RejectsWhatCouldRunAway()
	{
		// Arrange: 2000 tickets are 1,999,000 pairs; 2100 are 2,203,950.
		TicketDedupInputV1 within = TicketTestData.Input();

		// Act and assert
		Assert.Null(TicketDedupValidation.ValidateInput(within with { MaxTicketsPerGroup = 2000 }));
		string error = Invalid(within with { MaxTicketsPerGroup = 2100 });
		Assert.Contains("2203950", error, StringComparison.Ordinal);
		Assert.Contains("ExactMatchFields", error, StringComparison.Ordinal);
		Assert.Null(TicketDedupValidation.ValidateInput(within with { MaxTicketsPerGroup = 2100, ExactMatchFields = ["cmdb_ci.sys_id"] }));
	}

	/// <summary>
	/// Verifies that a rule that applies a regular expression or a text operator has the lower ceiling.
	/// </summary>
	[Fact]
	public void ValidateInput_WithATextRule_UsesTheLowerCeiling()
	{
		// Arrange: 632 tickets are 199,396 pairs; 700 are 244,650.
		TicketDedupInputV1 text = TicketTestData.Input() with { ComparisonRule = TicketTestData.Rule(TEXT_RULE) };

		// Act and assert
		Assert.Null(TicketDedupValidation.ValidateInput(text with { MaxTicketsPerGroup = 632 }));
		string error = Invalid(text with { MaxTicketsPerGroup = 700 });
		Assert.Contains("244650", error, StringComparison.Ordinal);
		Assert.Contains("regular expression or a text operator", error, StringComparison.Ordinal);
		Assert.Null(TicketDedupValidation.ValidateInput(text with { MaxTicketsPerGroup = 700, ExactMatchFields = ["cmdb_ci.sys_id"] }));
	}

	/// <summary>
	/// Verifies that a rule that only compares derived values keeps the normal ceiling, because the text work is done once per ticket.
	/// </summary>
	[Fact]
	public void ValidateInput_WithADerivedOnlyRule_KeepsTheNormalCeiling()
	{
		// Act and assert
		Assert.Null(TicketDedupValidation.ValidateInput(DerivedInput() with { MaxTicketsPerGroup = 2000 }));
	}

	/// <summary>
	/// Verifies that the estimate follows the scope: cross-group is the product of two groups, all is every pair, within-group is each group on its own.
	/// </summary>
	[Fact]
	public void ValidateInput_EstimatesByScope()
	{
		// Arrange: two groups of 500 tickets.
		TicketDedupInputV1 two = TicketTestData.Input("g1", "g2") with { MaxTicketsPerGroup = 500 };

		// Act and assert: 250,000 cross pairs; 499,500 pairs in all; 2 * 124,750 = 249,500 pairs within (2 * 79,800 = 159,600 for 400 tickets).
		Assert.Null(TicketDedupValidation.ValidateInput(two));
		Assert.Contains("250000", Invalid(two with { ComparisonRule = TicketTestData.Rule(TEXT_RULE) }), StringComparison.Ordinal);
		Assert.Contains("499500", Invalid(two with { ComparisonRule = TicketTestData.Rule(TEXT_RULE), Scope = TicketDedupScope.All }), StringComparison.Ordinal);
		Assert.Contains("249500", Invalid(two with { ComparisonRule = TicketTestData.Rule(TEXT_RULE), Scope = TicketDedupScope.WithinGroup }), StringComparison.Ordinal);
		Assert.Null(TicketDedupValidation.ValidateInput(two with { ComparisonRule = TicketTestData.Rule(TEXT_RULE), Scope = TicketDedupScope.WithinGroup, MaxTicketsPerGroup = 400 }));
	}

	#endregion

	#region Batch size, retry and service key

	/// <summary>
	/// Verifies the limits on the size of a resolve batch.
	/// </summary>
	/// <param name="size">The batch size.</param>
	[Theory]
	[InlineData(0)]
	[InlineData(201)]
	public void ValidateInput_WithABadBatchSize_IsRejected(int size)
	{
		// Act and assert
		Assert.Contains("ResolveBatchSize", Invalid(TicketTestData.Input() with { ResolveBatchSize = size }), StringComparison.Ordinal);
	}

	/// <summary>
	/// Verifies the checks on the retry policy.
	/// </summary>
	[Fact]
	public void ValidateInput_WithABadRetryPolicy_IsRejected()
	{
		// Act and assert
		Assert.Contains("attempts", Invalid(TicketTestData.Input() with { Retry = new TicketRetryPolicyV1 { MaxAttempts = 0 } }), StringComparison.Ordinal);
		Assert.Contains("attempts", Invalid(TicketTestData.Input() with { Retry = new TicketRetryPolicyV1 { MaxAttempts = 21 } }), StringComparison.Ordinal);
		Assert.Contains("positive", Invalid(TicketTestData.Input() with { Retry = new TicketRetryPolicyV1 { FirstInterval = TimeSpan.Zero } }), StringComparison.Ordinal);
		Assert.Contains("366 days", Invalid(TicketTestData.Input() with { Retry = new TicketRetryPolicyV1 { MaxInterval = TimeSpan.FromDays(400) } }), StringComparison.Ordinal);
		Assert.Contains("coefficient", Invalid(TicketTestData.Input() with { Retry = new TicketRetryPolicyV1 { BackoffCoefficient = 0.5 } }), StringComparison.Ordinal);
		Assert.Contains("coefficient", Invalid(TicketTestData.Input() with { Retry = new TicketRetryPolicyV1 { BackoffCoefficient = double.NaN } }), StringComparison.Ordinal);
	}

	/// <summary>
	/// Verifies that a service key, when given, must name something.
	/// </summary>
	[Fact]
	public void ValidateInput_WithABlankServiceKey_IsRejected()
	{
		// Act and assert
		Assert.Contains("ServiceKey", Invalid(TicketTestData.Input() with { ServiceKey = " " }), StringComparison.Ordinal);
		Assert.Contains("ServiceKey", Invalid(TicketTestData.Input() with { ServiceKey = new string('x', 129) }), StringComparison.Ordinal);
	}

	#endregion

	#region Resolution

	/// <summary>
	/// Verifies that a resolution with fields and known placeholders is valid, and that a missing or empty one is not.
	/// </summary>
	[Fact]
	public void ValidateResolution_RequiresFields()
	{
		// Act and assert
		Assert.Null(TicketDedupValidation.ValidateResolution(TicketTestData.Input().Resolution));
		Assert.Contains("DryRun", TicketDedupValidation.ValidateResolution(null), StringComparison.Ordinal);
		Assert.Contains("DryRun", TicketDedupValidation.ValidateResolution(new TicketResolutionV1(new Dictionary<string, string>())), StringComparison.Ordinal);
	}

	/// <summary>
	/// Verifies the checks on the fields of a resolution: names, values, placeholders and the cap.
	/// </summary>
	[Fact]
	public void ValidateResolution_WithBadFields_IsRejected()
	{
		// Act and assert
		Assert.Contains("not a valid field name", TicketDedupValidation.ValidateResolution(new TicketResolutionV1(new Dictionary<string, string> { ["bad name"] = "x" })), StringComparison.Ordinal);
		Assert.Contains("not a valid field name", TicketDedupValidation.ValidateResolution(new TicketResolutionV1(new Dictionary<string, string> { ["a.b"] = "x" })), StringComparison.Ordinal);
		Assert.Contains("no value", TicketDedupValidation.ValidateResolution(new TicketResolutionV1(new Dictionary<string, string> { ["state"] = null! })), StringComparison.Ordinal);
		Assert.Contains("longer than", TicketDedupValidation.ValidateResolution(new TicketResolutionV1(new Dictionary<string, string> { ["state"] = new string('x', 4097) })), StringComparison.Ordinal);
		Assert.Contains("unknown placeholder", TicketDedupValidation.ValidateResolution(new TicketResolutionV1(new Dictionary<string, string> { ["close_notes"] = "see {primary.number}" })), StringComparison.Ordinal);
		Assert.Contains("not closed", TicketDedupValidation.ValidateResolution(new TicketResolutionV1(new Dictionary<string, string> { ["close_notes"] = "see {primary.id" })), StringComparison.Ordinal);
		Assert.Contains("at most 32", TicketDedupValidation.ValidateResolution(new TicketResolutionV1(Enumerable.Range(0, 33).ToDictionary(index => "f" + index, _ => "x"))), StringComparison.Ordinal);
	}

	/// <summary>
	/// Verifies that the input check does not look at the resolution, which a dry run does not need.
	/// </summary>
	[Fact]
	public void ValidateInput_DoesNotRequireAResolution()
	{
		// Act and assert
		Assert.Null(TicketDedupValidation.ValidateInput(TicketTestData.Input() with { Resolution = null }));
	}

	#endregion

	#region Step requests

	/// <summary>
	/// Verifies that the find request is held to the same rules as the input.
	/// </summary>
	[Fact]
	public void ValidateFindRequest_AppliesTheRulesOfTheInput()
	{
		// Act and assert
		Assert.Null(TicketDedupValidation.ValidateFindRequest(TicketTestData.Input().ToFindRequest()));
		Assert.NotNull(TicketDedupValidation.ValidateFindRequest(TicketTestData.Find("""{"bogus":[1]}""")));
		Assert.NotNull(TicketDedupValidation.ValidateFindRequest(TicketTestData.Find(TicketTestData.EQUAL_TITLES_RULE) with { MaxTicketsPerGroup = 0 }));
	}

	/// <summary>
	/// Verifies the checks on a resolve request: items within the cap, each fully identified, and a valid resolution.
	/// </summary>
	[Fact]
	public void ValidateResolveRequest_ChecksTheItemsAndTheResolution()
	{
		// Arrange
		TicketResolutionV1 resolution = TicketTestData.Input().Resolution!;
		TicketDuplicateResolveItemV1 item = new(TicketTestData.Record("g2", "INC2"), TicketTestData.Record("g1", "INC1"));

		// Act and assert
		Assert.Null(TicketDedupValidation.ValidateResolveRequest(new TicketDuplicateResolveRequestV1("incident", [item], resolution)));
		Assert.Contains("ticket type", TicketDedupValidation.ValidateResolveRequest(new TicketDuplicateResolveRequestV1(" ", [item], resolution)), StringComparison.Ordinal);
		Assert.Contains("At least one", TicketDedupValidation.ValidateResolveRequest(new TicketDuplicateResolveRequestV1("incident", [], resolution)), StringComparison.Ordinal);
		Assert.Contains("at most 200", TicketDedupValidation.ValidateResolveRequest(new TicketDuplicateResolveRequestV1("incident", [.. Enumerable.Repeat(item, 201)], resolution)), StringComparison.Ordinal);
		Assert.Contains("Item #0", TicketDedupValidation.ValidateResolveRequest(new TicketDuplicateResolveRequestV1("incident", [item with { Duplicate = new TicketRecordV1(" ", "x", "g2") }], resolution)), StringComparison.Ordinal);
		Assert.Contains("Item #1", TicketDedupValidation.ValidateResolveRequest(new TicketDuplicateResolveRequestV1("incident", [item, item with { Primary = new TicketRecordV1("INC1", "x", " ") }], resolution)), StringComparison.Ordinal);
		Assert.Contains("DryRun", TicketDedupValidation.ValidateResolveRequest(new TicketDuplicateResolveRequestV1("incident", [item], new TicketResolutionV1(new Dictionary<string, string>()))), StringComparison.Ordinal);
	}

	#endregion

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
