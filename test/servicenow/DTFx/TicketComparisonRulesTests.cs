// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using GoldBull.ServiceNow.DTFx.Planning;

namespace GoldBull.ServiceNow.DTFx;

/// <summary>
/// Unit tests for <see cref="TicketComparisonRules"/>: building the <see cref="JObject"/> that carries a comparison rule, without letting the reader rewrite what looks like a date.
/// </summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class TicketComparisonRulesTests
{
	private const string DATE_RULE = """{"==":[{"var":"primary.opened_at"},"2026-01-01T10:00:00+05:30"]}""";

	private static JToken Literal(JObject rule) => rule["=="]![1]!;

	#region Parse

	/// <summary>
	/// Verifies that a string literal that looks like a date, in either of the shapes Json.NET recognizes, is kept as the text that was written.
	/// </summary>
	/// <param name="literal">The literal.</param>
	[Theory]
	[InlineData("2026-01-01T10:00:00+05:30")]
	[InlineData("2026-01-01T10:00:00Z")]
	[InlineData("/Date(1234)/")]
	public void Parse_WithADateShapedLiteral_KeepsItAsWritten(string literal)
	{
		// Act
		JObject rule = TicketComparisonRules.Parse($$"""{"==":[{"var":"primary.opened_at"},"{{literal}}"]}""");

		// Assert
		Assert.Equal(JTokenType.String, Literal(rule).Type);
		Assert.Equal(literal, (string?)Literal(rule));
	}

	/// <summary>
	/// Verifies why the helper exists: the default parse of Json.NET reads the same literal as a date and loses the offset that was written.
	/// </summary>
	[Fact]
	public void Parse_DiffersFromTheDefaultParse_OnlyInThatItKeepsDates()
	{
		// Act
		JObject plain = JObject.Parse(DATE_RULE);
		JObject helper = TicketComparisonRules.Parse(DATE_RULE);

		// Assert
		Assert.Equal(JTokenType.Date, Literal(plain).Type);
		Assert.Equal(JTokenType.String, Literal(helper).Type);
		Assert.Equal(plain.Properties().Select(static property => property.Name), helper.Properties().Select(static property => property.Name));
	}

	/// <summary>
	/// Verifies that a rule built from text is the object the text describes, so that it validates like the text does.
	/// </summary>
	[Fact]
	public void Parse_WithARule_ProducesARuleThatValidates()
	{
		// Act
		JObject rule = TicketComparisonRules.Parse(TicketTestData.EQUAL_TITLES_RULE);

		// Assert
		Assert.True(TicketComparisonRule.TryCreate(rule, JsonLogicEngine.Default, out TicketComparisonRule? created, out string? error), error);
		Assert.Equal(["short_description"], created.Analysis.FieldPaths);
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
	[InlineData("{} {}")]
	[InlineData("""{"a":1} x""")]
	[InlineData("""{"a":""")]
	public void Parse_WithTextThatIsNotOneObject_Throws(string json)
	{
		// Act and assert
		Assert.ThrowsAny<Newtonsoft.Json.JsonException>(() => TicketComparisonRules.Parse(json));
	}

	/// <summary>
	/// Verifies that a comment after the object is tolerated, as the Json.NET parser does.
	/// </summary>
	[Fact]
	public void Parse_WithATrailingComment_IsAccepted()
	{
		// Act
		JObject rule = TicketComparisonRules.Parse("""{"a":1} /* a note */""");

		// Assert
		Assert.Equal(1, (int?)rule["a"]);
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
		JObject rule = TicketComparisonRules.From(node);

		// Assert
		Assert.Equal("2026-01-01T10:00:00+05:30", (string?)Literal(rule));
		Assert.True(JToken.DeepEquals(TicketComparisonRules.Parse(DATE_RULE), rule));
	}

	/// <summary>
	/// Verifies that a missing node is an argument error and a node that is not an object is a reader error.
	/// </summary>
	[Fact]
	public void From_WithoutAnObject_Throws()
	{
		// Act and assert
		Assert.Throws<ArgumentNullException>(() => TicketComparisonRules.From(null!));
		Assert.ThrowsAny<Newtonsoft.Json.JsonException>(() => TicketComparisonRules.From(JsonNode.Parse("[1,2]")!));
	}

	#endregion
}
