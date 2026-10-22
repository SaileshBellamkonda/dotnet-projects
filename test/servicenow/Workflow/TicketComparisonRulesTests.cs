// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using GoldBull.ServiceNow.Workflow.Planning;

namespace GoldBull.ServiceNow.Workflow;

/// <summary>
/// Unit tests for <see cref="TicketComparisonRules"/>: building the <see cref="JsonObject"/> that carries a comparison rule, with every literal kept as it was written.
/// </summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class TicketComparisonRulesTests
{
	private const string DATE_RULE = """{"==":[{"var":"primary.opened_at"},"2026-01-01T10:00:00+05:30"]}""";

	private static JsonNode Literal(JsonObject rule) => rule["=="]![1]!;

	#region Parse

	/// <summary>
	/// Verifies that a string literal that looks like a date, in any of the shapes a reader could take for one, is kept as the text that was written.
	/// </summary>
	/// <param name="literal">The literal.</param>
	[Theory]
	[InlineData("2026-01-01T10:00:00+05:30")]
	[InlineData("2026-01-01T10:00:00Z")]
	[InlineData("/Date(1234)/")]
	public void Parse_WithADateShapedLiteral_KeepsItAsWritten(string literal)
	{
		// Act
		JsonObject rule = TicketComparisonRules.Parse($$"""{"==":[{"var":"primary.opened_at"},"{{literal}}"]}""");

		// Assert
		Assert.Equal(JsonValueKind.String, Literal(rule).GetValueKind());
		Assert.Equal(literal, Literal(rule).GetValue<string>());
	}

	/// <summary>
	/// Verifies that the number <c>1.10</c> keeps the digits it was written with, instead of becoming <c>1.1</c>.
	/// </summary>
	[Fact]
	public void Parse_WithTheNumberOnePointTen_KeepsItAsWritten()
	{
		// Act
		JsonObject rule = TicketComparisonRules.Parse("""{"==":[{"var":"primary.version"},1.10]}""");

		// Assert
		Assert.Equal(JsonValueKind.Number, Literal(rule).GetValueKind());
		Assert.Contains("1.10", rule.ToJsonString(), StringComparison.Ordinal);
		Assert.Equal(1.1m, Literal(rule).GetValue<decimal>());
	}

	/// <summary>
	/// Verifies that the helper reads the same tree as the default parse of System.Text.Json: neither reads the date-shaped literal as a date, so nothing is lost by using either.
	/// </summary>
	[Fact]
	public void Parse_AgreesWithTheDefaultParse_BecauseNeitherRewritesDates()
	{
		// Act
		JsonObject plain = JsonNode.Parse(DATE_RULE)!.AsObject();
		JsonObject helper = TicketComparisonRules.Parse(DATE_RULE);

		// Assert
		Assert.Equal(JsonValueKind.String, Literal(plain).GetValueKind());
		Assert.Equal(JsonValueKind.String, Literal(helper).GetValueKind());
		Assert.True(JsonNode.DeepEquals(plain, helper));
		Assert.Equal(plain.Select(static property => property.Key), helper.Select(static property => property.Key));
	}

	/// <summary>
	/// Verifies that a rule built from text is the object the text describes, so that it validates like the text does.
	/// </summary>
	[Fact]
	public void Parse_WithARule_ProducesARuleThatValidates()
	{
		// Act
		JsonObject rule = TicketComparisonRules.Parse(TicketTestData.EQUAL_TITLES_RULE);

		// Assert
		Assert.True(TicketComparisonRule.TryCreate(rule, JsonLogicEngine.Default, out TicketComparisonRule? created, out string? error), error);
		Assert.Equal(["short_description"], created.Analysis.FieldPaths);
	}

	/// <summary>
	/// Verifies that a rule that holds a date-shaped literal and the number <c>1.10</c> keeps both through the rule analysis, so the rule that is evaluated is the rule that was written.
	/// </summary>
	[Fact]
	public void Parse_WithLiteralsThatAreEasyToRewrite_ProducesARuleWhoseNodeKeepsThemAsWritten()
	{
		// Arrange
		const string json = """{"and":[{"==":[{"var":"primary.opened_at"},"2026-01-01T10:00:00+05:30"]},{"==":[{"var":"primary.version"},1.10]}]}""";

		// Act
		JsonObject rule = TicketComparisonRules.Parse(json);

		// Assert
		Assert.True(TicketComparisonRule.TryCreate(rule, JsonLogicEngine.Default, out TicketComparisonRule? created, out string? error), error);
		Assert.True(JsonNode.DeepEquals(JsonNode.Parse(json), created.Node));
		Assert.Equal("2026-01-01T10:00:00+05:30", created.Node["and"]![0]!["=="]![1]!.GetValue<string>());
		Assert.Contains("1.10", created.Node.ToJsonString(), StringComparison.Ordinal);
	}

	/// <summary>
	/// Verifies that text that is only white space is rejected as an argument error.
	/// </summary>
	/// <param name="json">The text.</param>
	[Theory]
	[InlineData("")]
	[InlineData("   ")]
	public void Parse_WithBlankText_Throws(string json)
	{
		// Act and assert
		Assert.Throws<ArgumentException>(() => TicketComparisonRules.Parse(json));
		Assert.Throws<ArgumentNullException>(() => TicketComparisonRules.Parse(null!));
	}

	/// <summary>
	/// Verifies that text that is not exactly one JSON object is rejected, including text that follows the object.
	/// </summary>
	/// <param name="json">The text.</param>
	[Theory]
	[InlineData("not json")]
	[InlineData("[1]")]
	[InlineData("\"text\"")]
	[InlineData("null")]
	[InlineData("{} {}")]
	[InlineData("""{"a":1} x""")]
	[InlineData("""{"a":""")]
	public void Parse_WithTextThatIsNotOneObject_Throws(string json)
	{
		// Act and assert
		Assert.ThrowsAny<JsonException>(() => TicketComparisonRules.Parse(json));
	}

	/// <summary>
	/// Verifies that a comment after the object is tolerated, as the reader skips comments.
	/// </summary>
	[Fact]
	public void Parse_WithATrailingComment_IsAccepted()
	{
		// Act
		JsonObject rule = TicketComparisonRules.Parse("""{"a":1} /* a note */""");

		// Assert
		Assert.Equal(1, (int?)rule["a"]);
	}

	/// <summary>
	/// Verifies that comments around and inside the object are skipped, and are not part of the rule.
	/// </summary>
	[Fact]
	public void Parse_WithCommentsAroundAndInsideTheObject_SkipsThem()
	{
		// Act
		JsonObject rule = TicketComparisonRules.Parse("// the rule\n{ \"a\": 1, /* inline */ \"b\": 2 }");

		// Assert
		Assert.Equal(2, rule.Count);
		Assert.Equal(1, (int?)rule["a"]);
		Assert.Equal(2, (int?)rule["b"]);
	}

	#endregion

	#region From

	/// <summary>
	/// Verifies that a rule built with System.Text.Json keeps its date-shaped literal as written, and equals the rule built from the same text.
	/// </summary>
	[Fact]
	public void From_WithAJsonNode_KeepsLiteralsAsWritten()
	{
		// Arrange
		JsonNode node = JsonNode.Parse(DATE_RULE)!;

		// Act
		JsonObject rule = TicketComparisonRules.From(node);

		// Assert
		Assert.Equal("2026-01-01T10:00:00+05:30", Literal(rule).GetValue<string>());
		Assert.True(JsonNode.DeepEquals(TicketComparisonRules.Parse(DATE_RULE), rule));
	}

	/// <summary>
	/// Verifies that the rule is a copy with no parent: changing the node it was built from does not change it, and a node that sits in another tree can be used.
	/// </summary>
	[Fact]
	public void From_WithAJsonNode_ReturnsADetachedCopy()
	{
		// Arrange
		JsonObject holder = new() { ["rule"] = JsonNode.Parse(DATE_RULE) };
		JsonObject source = holder["rule"]!.AsObject();

		// Act
		JsonObject rule = TicketComparisonRules.From(source);
		source["extra"] = 1;

		// Assert
		Assert.NotSame(source, rule);
		Assert.Null(rule.Parent);
		Assert.Single(rule);
		Assert.True(JsonNode.DeepEquals(TicketComparisonRules.Parse(DATE_RULE), rule));
	}

	/// <summary>
	/// Verifies that a missing node is an argument error and a node that is not an object is a reader error.
	/// </summary>
	[Fact]
	public void From_WithoutAnObject_Throws()
	{
		// Act and assert
		Assert.Throws<ArgumentNullException>(() => TicketComparisonRules.From(null!));
		Assert.ThrowsAny<JsonException>(() => TicketComparisonRules.From(JsonNode.Parse("[1,2]")!));
		Assert.ThrowsAny<JsonException>(() => TicketComparisonRules.From(JsonValue.Create("text")!));
	}

	#endregion
}
