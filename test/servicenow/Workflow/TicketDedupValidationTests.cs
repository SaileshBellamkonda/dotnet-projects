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
public sealed partial class TicketDedupValidationTests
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
}
