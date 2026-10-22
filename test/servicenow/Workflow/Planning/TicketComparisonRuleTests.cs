// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Text.Encodings.Web;

namespace GoldBull.ServiceNow.Workflow.Planning;

/// <summary>
/// Unit tests for <see cref="TicketComparisonRule"/>: parsing a rule, finding the ticket fields it reads, failing closed when it cannot, and evaluating it for a pair.
/// </summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class TicketComparisonRuleTests
{
	// The compact text the length limit is measured on: the characters a pattern is typed with ('+', '<', '>', '&', ''') are written as they are.
	private static readonly JsonSerializerOptions _compactOptions = new() { Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping };

	private static TicketComparisonRule Create(string json)
	{
		Assert.True(TicketComparisonRule.TryCreate(json, JsonLogicEngine.Default, out TicketComparisonRule? rule, out string? error), error);
		return rule;
	}

	private static TicketComparisonRule Create(JsonObject source)
	{
		Assert.True(TicketComparisonRule.TryCreate(source, JsonLogicEngine.Default, out TicketComparisonRule? rule, out string? error), error);
		return rule;
	}

	private static string Fail(string? json)
	{
		Assert.False(TicketComparisonRule.TryCreate(json, JsonLogicEngine.Default, out TicketComparisonRule? rule, out string? error));
		Assert.Null(rule);
		return error;
	}

	private static JsonObject Pair(string primary, string candidate)
		=> JsonNode.Parse($$"""{"primary":{{primary}},"candidate":{{candidate}},"primaryGroup":"g1","candidateGroup":"g2"}""")!.AsObject();

	#region Fields the rule reads

	/// <summary>
	/// Verifies that the fields read through <c>primary.</c> and <c>candidate.</c> are found once each, in the order of first use, and that a dotted path is one field.
	/// </summary>
	[Fact]
	public void TryCreate_WithVariables_FindsEachFieldOnce()
	{
		// Arrange
		const string json = """{"and":[{"==":[{"var":"primary.a"},{"var":"candidate.a"}]},{"==":[{"var":"primary.b.c"},{"var":"candidate.b.c"}]},{"!!":[{"var":"candidate.a"}]}]}""";

		// Act
		TicketComparisonRule rule = Create(json);

		// Assert
		Assert.Equal(["a", "b.c"], rule.Analysis.FieldPaths);
		Assert.Empty(rule.Analysis.DerivedNames);
		Assert.False(rule.Analysis.RequiresComparisonFields);
		Assert.False(rule.Analysis.UsesTextOperators);
	}

	/// <summary>
	/// Verifies that a <c>var</c> with a default value is attributed to its path, and that its default is walked as a rule of its own.
	/// </summary>
	[Fact]
	public void TryCreate_WithAVariableDefault_FindsThePathAndWalksTheDefault()
	{
		// Arrange
		const string json = """{"==":[{"var":["primary.a",{"var":"candidate.b"}]},"x"]}""";

		// Act
		TicketComparisonRule rule = Create(json);

		// Assert
		Assert.Equal(["a", "b"], rule.Analysis.FieldPaths);
		Assert.False(rule.Analysis.RequiresComparisonFields);
	}

	/// <summary>
	/// Verifies that a derived value is recorded by name and is not a ticket field.
	/// </summary>
	[Fact]
	public void TryCreate_WithDerivedVariables_RecordsTheNamesNotFields()
	{
		// Arrange
		const string json = """{"==":[{"var":"primary.derived.body"},{"var":"candidate.derived.body"}]}""";

		// Act
		TicketComparisonRule rule = Create(json);

		// Assert
		Assert.Empty(rule.Analysis.FieldPaths);
		Assert.Equal(["body"], rule.Analysis.DerivedNames);
		Assert.False(rule.Analysis.RequiresComparisonFields);
	}

	/// <summary>
	/// Verifies that the group names are part of the comparison data and need no field.
	/// </summary>
	[Fact]
	public void TryCreate_WithGroupVariables_NeedsNoFields()
	{
		// Act
		TicketComparisonRule rule = Create("""{"==":[{"var":"primaryGroup"},{"var":"candidateGroup"}]}""");

		// Assert
		Assert.Empty(rule.Analysis.FieldPaths);
		Assert.False(rule.Analysis.RequiresComparisonFields);
	}

	/// <summary>
	/// Verifies that a path that starts anywhere but at the comparison data is rejected, because it would read null on both sides.
	/// </summary>
	[Fact]
	public void TryCreate_WithAnUnknownRoot_IsRejected()
	{
		// Act
		string error = Fail("""{"==":[{"var":"other.x"},{"var":"candidate.x"}]}""");

		// Assert
		Assert.Contains("other.x", error, StringComparison.Ordinal);
		Assert.Contains("primaryGroup", error, StringComparison.Ordinal);
	}

	/// <summary>
	/// Verifies that a group name has no members.
	/// </summary>
	[Fact]
	public void TryCreate_WithAMemberOfAGroupName_IsRejected()
	{
		// Act
		string error = Fail("""{"==":[{"var":"primaryGroup.name"},"x"]}""");

		// Assert
		Assert.Contains("no members", error, StringComparison.Ordinal);
	}

	#endregion

	#region Failing closed

	/// <summary>
	/// Verifies that whatever the analysis cannot attribute to a named field sets the flag that makes the caller name the fields.
	/// </summary>
	/// <param name="json">The rule.</param>
	[Theory]
	[InlineData("""{"==":[{"var":{"cat":["primary.","a"]}},"x"]}""")]
	[InlineData("""{"==":[{"var":1},"x"]}""")]
	[InlineData("""{"==":[{"var":""},"x"]}""")]
	[InlineData("""{"==":[{"var":[]},"x"]}""")]
	[InlineData("""{"==":[{"var":"primary"},{"var":"candidate"}]}""")]
	[InlineData("""{"!!":[{"missing":["primary.a"]}]}""")]
	[InlineData("""{"!!":[{"missing_some":[1,["primary.a","primary.b"]]}]}""")]
	[InlineData("""{"some":[{"var":"primary.tags"},{"==":[{"var":""},"x"]}]}""")]
	[InlineData("""{"all":[{"var":"primary.tags"},{"==":[{"var":"name"},"x"]}]}""")]
	[InlineData("""{"!!":[{"map":[{"var":"primary.tags"},{"var":"name"}]}]}""")]
	[InlineData("""{"!!":[{"filter":[{"var":"primary.tags"},{">":[{"var":""},1]}]}]}""")]
	[InlineData("""{"!!":[{"reduce":[{"var":"primary.tags"},{"+":[{"var":"current"},{"var":"accumulator"}]},0]}]}""")]
	public void TryCreate_WithDataThatCannotBeNamed_RequiresComparisonFields(string json)
	{
		// Act
		TicketComparisonRule rule = Create(json);

		// Assert
		Assert.True(rule.Analysis.RequiresComparisonFields);
	}

	/// <summary>
	/// Verifies that the array a collection operator walks is still read in the current context, so its field is found and the rule needs nothing more for it.
	/// </summary>
	[Fact]
	public void TryCreate_WithACollectionOperator_StillFindsTheCollectionField()
	{
		// Act
		TicketComparisonRule rule = Create("""{"some":[{"var":"primary.tags"},{"==":[{"var":""},"x"]}]}""");

		// Assert
		Assert.Equal(["tags"], rule.Analysis.FieldPaths);
	}

	#endregion

	#region Text operators

	/// <summary>
	/// Verifies that every regular expression and text operator is detected, because they scan whole descriptions on every pair.
	/// </summary>
	/// <param name="json">The rule.</param>
	[Theory]
	[InlineData("""{"~=":[{"var":"primary.a"},"x"]}""")]
	[InlineData("""{"regex":[{"var":"primary.a"},"x"]}""")]
	[InlineData("""{"==":[{"excludeLines":[{"var":"primary.a"},"startsWith","x"]},"y"]}""")]
	[InlineData("""{"==":[{"includeLines":[{"var":"primary.a"},"contains","x"]},"y"]}""")]
	[InlineData("""{"!!":[{"extract":[{"var":"primary.a"},"(\\w+)"]}]}""")]
	[InlineData("""{"!!":[{"extractAll":[{"var":"primary.a"},"(\\w+)"]}]}""")]
	[InlineData("""{"==":[{"replace":[{"var":"primary.a"},"a","b"]},"b"]}""")]
	public void TryCreate_WithATextOperator_ReportsIt(string json)
	{
		// Act
		TicketComparisonRule rule = Create(json);

		// Assert
		Assert.True(rule.Analysis.UsesTextOperators);
		Assert.Equal(["a"], rule.Analysis.FieldPaths);
	}

	/// <summary>
	/// Verifies that a rule of built-in operators only is not reported as a text rule.
	/// </summary>
	[Fact]
	public void TryCreate_WithBuiltInOperatorsOnly_IsNotATextRule()
	{
		// Act
		TicketComparisonRule rule = Create("""{"and":[{"==":[{"var":"primary.a"},{"var":"candidate.a"}]},{"in":["x",{"var":"primary.b"}]}]}""");

		// Assert
		Assert.False(rule.Analysis.UsesTextOperators);
	}

	#endregion

	#region Invalid rules

	/// <summary>
	/// Verifies that a rule that is empty, not JSON, not an object, or has no single operator is rejected.
	/// </summary>
	/// <param name="json">The rule.</param>
	[Theory]
	[InlineData(null)]
	[InlineData("")]
	[InlineData("   ")]
	[InlineData("{not json")]
	[InlineData("[1,2]")]
	[InlineData("\"text\"")]
	[InlineData("true")]
	[InlineData("{}")]
	[InlineData("""{"==":[1,1],"!=":[1,2]}""")]
	public void TryCreate_WithAnUnusableRule_IsRejected(string? json)
	{
		// Act and assert
		Assert.NotEmpty(Fail(json));
	}

	/// <summary>
	/// Verifies that an unknown operator, which JsonLogic would otherwise read as data, is rejected at any depth.
	/// </summary>
	[Fact]
	public void TryCreate_WithAnUnknownOperator_IsRejected()
	{
		// Act
		string error = Fail("""{"and":[{"bogus":[1,2]},true]}""");

		// Assert
		Assert.Contains("not a valid JsonLogic rule", error, StringComparison.Ordinal);
	}

	/// <summary>
	/// Verifies that a wrong number of arguments is rejected when the rule is checked, not when the first pair is compared.
	/// </summary>
	[Fact]
	public void TryCreate_WithTheWrongNumberOfArguments_IsRejected()
	{
		// Act
		string error = Fail("""{"~=":[{"var":"candidate.a"}]}""");

		// Assert
		Assert.Contains("does not take 1 arguments", error, StringComparison.Ordinal);
	}

	/// <summary>
	/// Verifies that the engine takes any number of arguments for a built-in operator, as the JsonLogic reference does: the rule is valid and reads its missing argument as undefined.
	/// </summary>
	[Fact]
	public void TryCreate_WithFewerArgumentsThanTheReference_IsAccepted()
	{
		// Act
		TicketComparisonRule rule = Create("""{"==":[{"var":"primary.a"}]}""");

		// Assert
		Assert.False(rule.Evaluate(Pair("""{"a":"x"}""", "{}")));
	}

	/// <summary>
	/// Verifies that an object with several members inside the rule is rejected instead of being read as a literal.
	/// </summary>
	[Fact]
	public void TryCreate_WithAMultiMemberObjectInside_IsRejected()
	{
		// Act
		string error = Fail("""{"in":[{"var":"candidate.a"},{"x":1,"y":2}]}""");

		// Assert
		Assert.Contains("exactly one operator", error, StringComparison.Ordinal);
	}

	/// <summary>
	/// Verifies that a rule longer than the limit is rejected before it is parsed.
	/// </summary>
	[Fact]
	public void TryCreate_WithARuleThatIsTooLong_IsRejected()
	{
		// Arrange
		string json = """{"==":[{"var":"primary.a"},"{{""".Replace("{{", new string('x', ServiceNowWorkflowConstants.MAX_RULE_LENGTH), StringComparison.Ordinal) + "\"]}";

		// Act
		string error = Fail(json);

		// Assert
		Assert.Contains(ServiceNowWorkflowConstants.MAX_RULE_LENGTH.ToString(CultureInfo.InvariantCulture), error, StringComparison.Ordinal);
	}

	/// <summary>
	/// Verifies that a rule nested deeper than the limit is rejected, which keeps the walk of the tree bounded.
	/// </summary>
	[Fact]
	public void TryCreate_WithARuleThatIsNestedTooDeep_IsRejected()
	{
		// Arrange
		string json = string.Concat(Enumerable.Repeat("""{"!":[""", 40)) + "true" + string.Concat(Enumerable.Repeat("]}", 40));

		// Act
		string error = Fail(json);

		// Assert
		Assert.Contains("not valid JSON", error, StringComparison.Ordinal);
	}

	#endregion

	#region The rule as a JsonObject

	private static JsonObject Spaced(string literal)
		=> TicketComparisonRules.Parse($$"""{"==":[{"var":"primary.a"},"{{literal}}"]}""");

	/// <summary>
	/// Verifies that a rule given as a <see cref="JsonObject"/> is read exactly as the same rule given as text: the same fields, the same flags, and the same evaluation.
	/// </summary>
	[Fact]
	public void TryCreate_WithAJsonObject_BehavesLikeTheSameText()
	{
		// Arrange
		const string json = """{"and":[{"==":[{"var":"primary.a"},{"var":"candidate.a"}]},{"~=":[{"var":"candidate.b"},"^x"]}]}""";

		// Act
		Assert.True(TicketComparisonRule.TryCreate(TicketComparisonRules.Parse(json), JsonLogicEngine.Default, out TicketComparisonRule? fromObject, out string? error), error);
		TicketComparisonRule fromText = Create(json);

		// Assert
		Assert.Equal(fromText.Analysis.FieldPaths, fromObject.Analysis.FieldPaths);
		Assert.Equal(fromText.Analysis.UsesTextOperators, fromObject.Analysis.UsesTextOperators);
		Assert.Equal(fromText.Analysis.RequiresComparisonFields, fromObject.Analysis.RequiresComparisonFields);
		Assert.True(JsonNode.DeepEquals(fromText.Node, fromObject.Node));
		Assert.True(fromObject.Evaluate(Pair("""{"a":"1","b":"xy"}""", """{"a":"1","b":"xz"}""")));
	}

	/// <summary>
	/// Verifies that a missing rule, which a deserializer produces when the member is absent, is rejected with a clear message.
	/// </summary>
	[Fact]
	public void TryCreate_WithoutAJsonObject_IsRejected()
	{
		// Act
		bool created = TicketComparisonRule.TryCreate((JsonObject?)null, JsonLogicEngine.Default, out TicketComparisonRule? rule, out string? error);

		// Assert
		Assert.False(created);
		Assert.Null(rule);
		Assert.Equal("A comparison rule is required.", error);
	}

	/// <summary>
	/// Verifies that the objects that are not a rule are rejected like the equivalent text: an empty object and one with several operators.
	/// </summary>
	/// <param name="json">The rule.</param>
	[Theory]
	[InlineData("{}")]
	[InlineData("""{"==":[1,1],"!=":[1,2]}""")]
	[InlineData("""{"bogus":[1]}""")]
	public void TryCreate_WithAJsonObjectThatIsNotARule_IsRejected(string json)
	{
		// Act
		bool created = TicketComparisonRule.TryCreate(TicketComparisonRules.Parse(json), JsonLogicEngine.Default, out TicketComparisonRule? rule, out string? error);

		// Assert
		Assert.False(created);
		Assert.Null(rule);
		Assert.False(string.IsNullOrEmpty(error));
	}

	/// <summary>
	/// Verifies that the length limit is measured on the compact text of the rule: a rule that is exactly at the limit is accepted, one character more is rejected.
	/// </summary>
	[Fact]
	public void TryCreate_WithAJsonObject_MeasuresTheLimitOnTheCompactText()
	{
		// Arrange
		int overhead = Spaced(string.Empty).ToJsonString(_compactOptions).Length;
		JsonObject atLimit = Spaced(new string('x', ServiceNowWorkflowConstants.MAX_RULE_LENGTH - overhead));
		JsonObject overLimit = Spaced(new string('x', ServiceNowWorkflowConstants.MAX_RULE_LENGTH - overhead + 1));

		// Act
		bool atLimitCreated = TicketComparisonRule.TryCreate(atLimit, JsonLogicEngine.Default, out _, out string? atLimitError);
		bool overLimitCreated = TicketComparisonRule.TryCreate(overLimit, JsonLogicEngine.Default, out _, out string? overLimitError);

		// Assert
		Assert.Equal(ServiceNowWorkflowConstants.MAX_RULE_LENGTH, atLimit.ToJsonString(_compactOptions).Length);
		Assert.True(atLimitCreated, atLimitError);
		Assert.False(overLimitCreated);
		Assert.Contains(ServiceNowWorkflowConstants.MAX_RULE_LENGTH.ToString(CultureInfo.InvariantCulture), overLimitError, StringComparison.Ordinal);
	}

	/// <summary>
	/// Verifies that the characters a pattern is typed with, <c>+ &lt; &gt; &amp; '</c>, count as one character each when the limit is measured on a <see cref="JsonObject"/>, although the default JSON encoder writes each of them as a six-character escape.
	/// </summary>
	[Fact]
	public void TryCreate_WithAJsonObjectOfPatternCharacters_CountsEachOfThemAsOneCharacter()
	{
		// Arrange: a literal made only of the characters the default encoder escapes, sized so that the compact text is exactly at the limit.
		const string special = "+<>&'";
		int fill = ServiceNowWorkflowConstants.MAX_RULE_LENGTH - Spaced(string.Empty).ToJsonString(_compactOptions).Length;
		string literal = string.Concat(Enumerable.Repeat(special, (fill / special.Length) + 1))[..fill];
		JsonObject atLimit = Spaced(literal);
		JsonObject overLimit = Spaced(literal + "+");

		// Act
		bool atLimitCreated = TicketComparisonRule.TryCreate(atLimit, JsonLogicEngine.Default, out TicketComparisonRule? created, out string? atLimitError);
		bool overLimitCreated = TicketComparisonRule.TryCreate(overLimit, JsonLogicEngine.Default, out _, out string? overLimitError);

		// Assert
		Assert.Equal(ServiceNowWorkflowConstants.MAX_RULE_LENGTH, atLimit.ToJsonString(_compactOptions).Length);
		Assert.True(atLimit.ToJsonString().Length > ServiceNowWorkflowConstants.MAX_RULE_LENGTH, "The default encoder writes the same rule longer than the limit.");
		Assert.True(atLimitCreated, atLimitError);
		Assert.NotNull(created);
		Assert.Equal(literal, created.Node["=="]![1]!.GetValue<string>());
		Assert.False(overLimitCreated);
		Assert.Contains(ServiceNowWorkflowConstants.MAX_RULE_LENGTH.ToString(CultureInfo.InvariantCulture), overLimitError, StringComparison.Ordinal);
	}

	/// <summary>
	/// Verifies that white space in the text a rule was read from does not count against the limit, because the limit is on the compact form.
	/// </summary>
	[Fact]
	public void TryCreate_WithAJsonObjectReadFromSpacedText_IgnoresTheWhiteSpace()
	{
		// Arrange
		string padding = new(' ', ServiceNowWorkflowConstants.MAX_RULE_LENGTH);
		string spaced = $$"""{ "==" : [ {{padding}} { "var" : "primary.a" } , { "var" : "candidate.a" } ] }""";

		// Act
		TicketComparisonRule rule = Create(TicketComparisonRules.Parse(spaced));

		// Assert
		Assert.True(spaced.Length > ServiceNowWorkflowConstants.MAX_RULE_LENGTH);
		Assert.Equal(["a"], rule.Analysis.FieldPaths);
	}

	/// <summary>
	/// Verifies that a rule nested deeper than the limit is rejected when it is given as a <see cref="JsonObject"/>, which the reader of the object itself would still accept.
	/// </summary>
	[Fact]
	public void TryCreate_WithAJsonObjectNestedTooDeep_IsRejected()
	{
		// Arrange: 20 pairs of an object and an array are 40 levels, past the 32 the rule allows and within the 64 the reader of the object allows.
		string json = string.Concat(Enumerable.Repeat("""{"!":[""", 20)) + "true" + string.Concat(Enumerable.Repeat("]}", 20));

		// Act
		bool created = TicketComparisonRule.TryCreate(TicketComparisonRules.Parse(json), JsonLogicEngine.Default, out _, out string? error);

		// Assert
		Assert.False(created);
		Assert.Contains("not valid JSON", error, StringComparison.Ordinal);
	}

	#endregion

	#region Literals as written

	private const string OPENED_AT_RULE = """{"==":[{"var":"primary.opened_at"},"2026-01-01T10:00:00+05:30"]}""";

	private const string VERSION_RULE = """{"==":[{"var":"primary.version"},1.10]}""";

	/// <summary>
	/// Verifies that a string literal that looks like a date reaches the rule as it was written, whether the rule is given as text or as a <see cref="JsonObject"/>: nothing reads it as a date and rewrites its offset.
	/// </summary>
	[Fact]
	public void TryCreate_WithADateShapedLiteral_KeepsItAsWritten()
	{
		// Act
		TicketComparisonRule fromText = Create(OPENED_AT_RULE);
		TicketComparisonRule fromObject = Create(TicketComparisonRules.Parse(OPENED_AT_RULE));

		// Assert
		Assert.Equal("2026-01-01T10:00:00+05:30", fromText.Node["=="]![1]!.GetValue<string>());
		Assert.Equal("2026-01-01T10:00:00+05:30", fromObject.Node["=="]![1]!.GetValue<string>());
		Assert.True(JsonNode.DeepEquals(JsonNode.Parse(OPENED_AT_RULE), fromObject.Node));
		Assert.Equal(["opened_at"], fromObject.Analysis.FieldPaths);
	}

	/// <summary>
	/// Verifies that a date-shaped literal is compared as the text it is: a value that is equal as text matches, and the same instant written another way does not.
	/// </summary>
	[Fact]
	public void Evaluate_WithADateShapedLiteral_ComparesTheTextAsWritten()
	{
		// Arrange
		TicketComparisonRule rule = Create(TicketComparisonRules.Parse(OPENED_AT_RULE));

		// Act and assert
		Assert.True(rule.Evaluate(Pair("""{"opened_at":"2026-01-01T10:00:00+05:30"}""", "{}")));
		Assert.False(rule.Evaluate(Pair("""{"opened_at":"2026-01-01T04:30:00Z"}""", "{}")));
	}

	/// <summary>
	/// Verifies that the number <c>1.10</c> keeps the digits it was written with in the rule that is evaluated, whether the rule is given as text or as a <see cref="JsonObject"/>.
	/// </summary>
	[Fact]
	public void TryCreate_WithTheNumberOnePointTen_KeepsItAsWritten()
	{
		// Act
		TicketComparisonRule fromText = Create(VERSION_RULE);
		TicketComparisonRule fromObject = Create(TicketComparisonRules.Parse(VERSION_RULE));

		// Assert
		Assert.Contains("1.10", fromText.Node.ToJsonString(), StringComparison.Ordinal);
		Assert.Contains("1.10", fromObject.Node.ToJsonString(), StringComparison.Ordinal);
		Assert.Equal(1.1m, fromObject.Node["=="]![1]!.GetValue<decimal>());
		Assert.True(fromObject.Evaluate(Pair("""{"version":1.1}""", "{}")));
		Assert.False(fromObject.Evaluate(Pair("""{"version":1.2}""", "{}")));
	}

	#endregion

	#region Evaluation

	/// <summary>
	/// Verifies that a rule is evaluated for a pair with the operator handlers, and that two equal values match.
	/// </summary>
	[Fact]
	public void Evaluate_WithEqualAndDifferentValues_ReturnsWhetherTheRuleIsTruthy()
	{
		// Arrange
		TicketComparisonRule rule = Create(TicketTestData.EQUAL_TITLES_RULE);

		// Act and assert
		Assert.True(rule.Evaluate(Pair("""{"short_description":"disk full"}""", """{"short_description":"disk full"}""")));
		Assert.False(rule.Evaluate(Pair("""{"short_description":"disk full"}""", """{"short_description":"cpu high"}""")));
	}

	/// <summary>
	/// Verifies that the custom regular expression operator is registered before a rule that uses it is checked and evaluated.
	/// </summary>
	[Fact]
	public void Evaluate_WithTheCustomRegexOperator_UsesTheRegisteredHandler()
	{
		// Arrange
		TicketComparisonRule rule = Create("""{"~=":[{"var":"candidate.short_description"},"^db\\d+"]}""");

		// Act and assert
		Assert.True(rule.Evaluate(Pair("""{"short_description":"x"}""", """{"short_description":"DB01 down"}""")));
		Assert.False(rule.Evaluate(Pair("""{"short_description":"x"}""", """{"short_description":"web01 down"}""")));
	}

	/// <summary>
	/// Verifies the hazard the field analysis exists for: a field that is missing from the data reads as null on both sides, and two nulls are equal.
	/// </summary>
	[Fact]
	public void Evaluate_WithAFieldMissingOnBothSides_MatchesTheNullPair()
	{
		// Arrange
		TicketComparisonRule rule = Create(TicketTestData.EQUAL_TITLES_RULE);

		// Act
		bool match = rule.Evaluate(Pair("{}", "{}"));

		// Assert
		Assert.True(match);
	}

	/// <summary>
	/// Verifies that a regular expression operator given a null input fails with the JsonLogic exception, which the matcher reports with the ticket numbers.
	/// </summary>
	[Fact]
	public void Evaluate_WithARegexOnANullInput_ThrowsAJsonLogicException()
	{
		// Arrange
		TicketComparisonRule rule = Create("""{"~=":[{"var":"primary.short_description"},"x"]}""");

		// Act and assert
		Assert.Throws<JsonLogicException>(() => rule.Evaluate(Pair("""{"short_description":null}""", """{"short_description":"x"}""")));
	}

	/// <summary>
	/// Verifies that the guarded form skips a pair with an empty value instead of matching it.
	/// </summary>
	[Fact]
	public void Evaluate_WithAnEmptyGuard_DoesNotMatchEmptyValues()
	{
		// Arrange
		TicketComparisonRule rule = Create("""{"and":[{"!!":[{"var":"primary.short_description"}]},{"==":[{"var":"primary.short_description"},{"var":"candidate.short_description"}]}]}""");

		// Act and assert
		Assert.False(rule.Evaluate(Pair("""{"short_description":""}""", """{"short_description":""}""")));
		Assert.True(rule.Evaluate(Pair("""{"short_description":"x"}""", """{"short_description":"x"}""")));
	}

	/// <summary>
	/// Verifies that the group names are readable by the rule.
	/// </summary>
	[Fact]
	public void Evaluate_WithGroupVariables_ReadsTheGroups()
	{
		// Arrange
		TicketComparisonRule rule = Create("""{"and":[{"==":[{"var":"primaryGroup"},"g1"]},{"==":[{"var":"candidateGroup"},"g2"]}]}""");

		// Act and assert
		Assert.True(rule.Evaluate(Pair("{}", "{}")));
	}

	#endregion
}
