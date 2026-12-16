// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.ServiceNow.Workflow;

public sealed partial class TicketDedupDtoSerializationTests
{
	#region The rule through the serializer

	/// <summary>
	/// Verifies that the comparison rule is carried verbatim: V1's data converter read a string literal that looks like a date back as a date in UTC and <c>1.10</c> as <c>1.1</c>, whereas
	/// the engine's serializer keeps the JSON text of the rule as it was written. The literal, the number, and the text around them survive a trip unchanged, and the literal stays a string.
	/// </summary>
	[Fact]
	public void TicketDedupInputV1_WithDateShapedLiterals_PreservesThemWhenDeserialized()
	{
		// Arrange
		TicketDedupInputV1 input = TicketTestData.Input() with
		{
			ComparisonRule = TicketTestData.Rule("""{"and":[{"==":[{"var":"primary.opened_at"},"2026-01-01T10:00:00+05:30"]},{"==":[{"var":"primary.score"},1.10]},{"==":[{"var":"primary.name"},"plain text"]}]}"""),
		};

		// Act
		string json = _serializer.Serialize(input)!;
		TicketDedupInputV1 result = (TicketDedupInputV1)_serializer.Deserialize(json, typeof(TicketDedupInputV1))!;

		// Assert
		Assert.Contains("\"2026-01-01T10:00:00+05:30\"", json, StringComparison.Ordinal);
		Assert.Contains("[{\"var\":\"primary.score\"},1.10]", json, StringComparison.Ordinal);
		JsonNode date = result.ComparisonRule["and"]![0]!["=="]![1]!;
		Assert.Equal(JsonValueKind.String, date.GetValueKind());
		Assert.Equal("2026-01-01T10:00:00+05:30", date.GetValue<string>());
		JsonNode score = result.ComparisonRule["and"]![1]!["=="]![1]!;
		Assert.Equal(JsonValueKind.Number, score.GetValueKind());
		Assert.Equal("1.10", score.ToJsonString());
		Assert.Equal("plain text", (string?)result.ComparisonRule["and"]![2]!["=="]![1]);
		Assert.True(JsonNode.DeepEquals(input.ComparisonRule, result.ComparisonRule), "The rule must survive the round trip unchanged.");
		Assert.Equal(json, _serializer.Serialize(result));
	}

	/// <summary>
	/// Verifies that the other spellings of a number in a rule are kept as written too, not only <c>1.10</c>: a trailing zero, an exponent, a number beyond the range of a double, and a whole
	/// number written as a decimal.
	/// </summary>
	[Fact]
	public void TicketDedupInputV1_WithNumbersAsWritten_PreservesTheirSpelling()
	{
		// Arrange
		TicketDedupInputV1 input = TicketTestData.Input() with
		{
			ComparisonRule = TicketTestData.Rule("""{"in":[{"var":"primary.score"},[1.10,0.10,1e3,1E-2,12345678901234567890123,1.0]]}"""),
		};

		// Act
		TicketDedupInputV1 result = RoundTrip(input);

		// Assert
		Assert.Equal("[1.10,0.10,1e3,1E-2,12345678901234567890123,1.0]", result.ComparisonRule["in"]![1]!.ToJsonString());
		Assert.True(JsonNode.DeepEquals(input.ComparisonRule, result.ComparisonRule));
	}

	/// <summary>
	/// Verifies that a string literal with characters that JSON escapes (a newline, quotes, a backslash for a regular expression, a non-ASCII letter) keeps its value through a trip.
	/// </summary>
	[Fact]
	public void TicketDedupInputV1_WithEscapedStringLiterals_PreservesTheirValues()
	{
		// Arrange
		const string literal = "line1\nline2 \"quoted\" \\d+ \u00E9 <&>";
		JsonObject rule = new() { ["=="] = new JsonArray(new JsonObject { ["var"] = "primary.description" }, literal) };
		TicketDedupInputV1 input = TicketTestData.Input() with { ComparisonRule = rule };

		// Act
		TicketDedupInputV1 result = RoundTrip(input);

		// Assert
		Assert.Equal(literal, result.ComparisonRule["=="]![1]!.GetValue<string>());
		Assert.True(JsonNode.DeepEquals(rule, result.ComparisonRule));
	}

	/// <summary>
	/// Verifies that a rule is stable on the second trip, so that the step evaluates the rule the workflow validated; with the text preserved the first trip already is the identity, so
	/// the second changes nothing at all, not even the serialized text.
	/// </summary>
	[Fact]
	public void TicketDedupInputV1_RuleThatIsRoundTrippedTwice_IsStable()
	{
		// Arrange
		TicketDedupInputV1 original = TicketTestData.Input() with { ComparisonRule = TicketTestData.Rule("""{"==":[{"var":"primary.opened_at"},"2026-01-01T10:00:00+05:30"]}""") };

		// Act
		TicketDedupInputV1 once = RoundTrip(original);
		TicketDedupInputV1 twice = RoundTrip(once);

		// Assert
		Assert.True(JsonNode.DeepEquals(original.ComparisonRule, once.ComparisonRule));
		Assert.True(JsonNode.DeepEquals(once.ComparisonRule, twice.ComparisonRule));
		Assert.Equal(_serializer.Serialize(once), _serializer.Serialize(twice));
	}

	/// <summary>
	/// Verifies that the find request, which the workflow builds from the input, carries the rule through a trip the same way.
	/// </summary>
	[Fact]
	public void TicketDuplicateFindRequestV1_WithDateShapedLiterals_PreservesThem()
	{
		// Arrange
		TicketDuplicateFindRequestV1 request = TicketTestData.Find("""{"==":[{"var":"primary.opened_at"},"2026-01-01T10:00:00+05:30"]}""");

		// Act
		TicketDuplicateFindRequestV1 result = RoundTrip(request);

		// Assert
		Assert.Equal("2026-01-01T10:00:00+05:30", result.ComparisonRule["=="]![1]!.GetValue<string>());
		Assert.True(JsonNode.DeepEquals(request.ComparisonRule, result.ComparisonRule));
	}

	/// <summary>
	/// Verifies that an input without groups still converts to a find request, with the scope as given, so that validation can report the missing groups with the other problems.
	/// </summary>
	[Fact]
	public void ToFindRequest_WithoutGroups_KeepsTheScopeAsGiven()
	{
		// Act
		TicketDuplicateFindRequestV1 open = (TicketTestData.Input() with { AssignmentGroups = null! }).ToFindRequest();
		TicketDuplicateFindRequestV1 explicitScope = (TicketTestData.Input() with { AssignmentGroups = null!, Scope = TicketDedupScope.All }).ToFindRequest();

		// Assert
		Assert.Null(open.Scope);
		Assert.Equal(TicketDedupScope.All, explicitScope.Scope);
	}

	/// <summary>
	/// Verifies that a rule that is not a JSON object cannot be read as the comparison rule, so that the engine cannot hand a step something other than the rule an author wrote.
	/// </summary>
	/// <param name="rule">The JSON value given as the comparison rule.</param>
	[Theory]
	[InlineData("[1]")]
	[InlineData("\"==\"")]
	[InlineData("1")]
	public void TicketDedupInputV1_WithARuleThatIsNotAnObject_Throws(string rule)
	{
		// Arrange
		string json = $$"""{"ticketType":"incident","assignmentGroups":["g1"],"comparisonRule":{{rule}}}""";

		// Act and assert
		Assert.Throws<JsonException>(() => _serializer.Deserialize(json, typeof(TicketDedupInputV1)));
	}

	/// <summary>
	/// Verifies that an input without a rule is read with no rule, instead of failing in the serializer, so that the validation reports it with the other problems of the request.
	/// </summary>
	[Fact]
	public void TicketDedupInputV1_WithoutARule_IsReadAndReportedByTheValidation()
	{
		// Act
		TicketDedupInputV1 result = (TicketDedupInputV1)_serializer.Deserialize("""{"ticketType":"incident","assignmentGroups":["g1"]}""", typeof(TicketDedupInputV1))!;

		// Assert
		Assert.Null(result.ComparisonRule);
		Assert.Contains("A comparison rule is required.", TicketDedupValidation.ValidateInputAll(result));
	}

	#endregion
}
