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
public sealed partial class TicketComparisonRuleTests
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

	#region Extension operators

	// Only an engine with the extensions knows these operators; the registrations of the ticket dedup steps do not enable them.
	private static readonly JsonLogicEngine _extensionEngine = new(options: new() { EnableExtensions = true });

	private static TicketComparisonRule CreateExtended(string json)
	{
		Assert.True(TicketComparisonRule.TryCreate(json, _extensionEngine, out TicketComparisonRule? rule, out string? error), error);
		return rule;
	}

	/// <summary>
	/// Verifies that <c>val</c> and <c>exists</c> with written segments read the same fields as the <c>var</c> rule with the dotted path, and that the other extension
	/// operators leave the reads of the ticket as they are.
	/// </summary>
	/// <param name="json">The rule with extension operators.</param>
	/// <param name="equivalent">The rule that reads the same data with <c>var</c>.</param>
	[Theory]
	[InlineData("""{"==":[{"val":["primary","short_description"]},{"val":["candidate","short_description"]}]}""", """{"==":[{"var":"primary.short_description"},{"var":"candidate.short_description"}]}""")]
	[InlineData("""{"==":[{"val":["primary","tags",0]},"x"]}""", """{"==":[{"var":"primary.tags.0"},"x"]}""")]
	[InlineData("""{"==":[{"val":["primary","derived","body"]},"x"]}""", """{"==":[{"var":"primary.derived.body"},"x"]}""")]
	[InlineData("""{"==":[{"val":"primaryGroup"},{"val":["candidateGroup"]}]}""", """{"==":[{"var":"primaryGroup"},{"var":"candidateGroup"}]}""")]
	[InlineData("""{"and":[{"exists":["primary","a"]},{"exists":["candidate","b"]}]}""", """{"and":[{"var":"primary.a"},{"var":"candidate.b"}]}""")]
	[InlineData("""{"!!":[{"sort":[{"val":["primary","tags"]},false]}]}""", """{"!!":[{"var":"primary.tags"}]}""")]
	[InlineData("""{"!!":[{"try":[{"val":["primary","a"]}]}]}""", """{"!!":[{"var":"primary.a"}]}""")]
	[InlineData("""{"!!":[{"try":[{"val":["primary","a"]},false]}]}""", """{"!!":[{"var":"primary.a"}]}""")]
	public void TryCreate_WithExtensionReads_FindsWhatVarFinds(string json, string equivalent)
	{
		// Act
		TicketRuleAnalysis expected = Create(equivalent).Analysis;
		TicketRuleAnalysis actual = CreateExtended(json).Analysis;

		// Assert
		Assert.Equal(expected.FieldPaths, actual.FieldPaths);
		Assert.Equal(expected.DerivedNames, actual.DerivedNames);
		Assert.Equal(expected.RequiresComparisonFields, actual.RequiresComparisonFields);
	}

	/// <summary>
	/// Verifies that a path that a dotted path cannot say, and a read of other data than the ticket, set the flag that makes the caller name the fields.
	/// </summary>
	/// <param name="json">The rule.</param>
	[Theory]
	[InlineData("""{"!!":[{"val":[]}]}""")]
	[InlineData("""{"!!":[{"val":"primary"}]}""")]
	[InlineData("""{"!!":[{"val":"primary.a"}]}""")]
	[InlineData("""{"!!":[{"val":["primary","a.b"]}]}""")]
	[InlineData("""{"!!":[{"val":["primary",""]}]}""")]
	[InlineData("""{"!!":[{"val":[null]}]}""")]
	[InlineData("""{"!!":[{"val":["primary",true]}]}""")]
	[InlineData("""{"!!":[{"val":["primary",1e3]}]}""")]
	[InlineData("""{"!!":[{"val":["primary","tags",-0]}]}""")]
	[InlineData("""{"!!":[{"exists":["primary",1E2]}]}""")]
	[InlineData("""{"!!":[{"val":["primary",1e-7]}]}""")]
	[InlineData("""{"!!":[{"val":["primary",1000000000000000000000]}]}""")]
	[InlineData("""{"!!":[{"val":{"cat":["primary"]}}]}""")]
	[InlineData("""{"!!":[{"val":[[1],"primary"]}]}""")]
	[InlineData("""{"!!":[{"exists":[]}]}""")]
	[InlineData("""{"!!":[{"exists":"primary.a"}]}""")]
	[InlineData("""{"!!":[{"map":[{"var":"primary.tags"},{"val":"name"}]}]}""")]
	[InlineData("""{"!!":[{"sort":[{"var":"primary.tags"},true,{"val":"name"}]}]}""")]
	[InlineData("""{"!!":[{"sort":[{"var":"primary.tags"},true,{"var":"primary.x"}]}]}""")]
	[InlineData("""{"!!":[{"try":[{"var":"primary.a"},{"val":"type"}]}]}""")]
	public void TryCreate_WithExtensionDataThatCannotBeNamed_RequiresComparisonFields(string json)
	{
		// Act
		TicketComparisonRule rule = CreateExtended(json);

		// Assert
		Assert.True(rule.Analysis.RequiresComparisonFields);
	}

	/// <summary>
	/// Verifies that the key of <c>sort</c> and the last arm of <c>try</c> name no field, and that the arms before it and a computed segment do.
	/// </summary>
	/// <param name="json">The rule.</param>
	/// <param name="fields">The fields, separated by commas.</param>
	[Theory]
	[InlineData("""{"!!":[{"sort":[{"var":"primary.tags"},true,{"var":"primary.x"}]}]}""", "tags")]
	[InlineData("""{"!!":[{"try":[{"var":"primary.a"},{"var":"candidate.b"},{"var":"primary.c"}]}]}""", "a,b")]
	[InlineData("""{"!!":[{"val":["primary",{"var":"candidate.name"}]}]}""", "name")]
	public void TryCreate_WithExtensionReads_NamesOnlyTheFieldsOfTheTicket(string json, string fields)
	{
		// Act
		TicketComparisonRule rule = CreateExtended(json);

		// Assert
		Assert.Equal(fields, string.Join(',', rule.Analysis.FieldPaths));
		Assert.True(rule.Analysis.RequiresComparisonFields);
	}

	/// <summary>
	/// Verifies that a <c>val</c> path that starts anywhere but at the comparison data is rejected, as for <c>var</c>.
	/// </summary>
	[Fact]
	public void TryCreate_WithAValOfAnUnknownRoot_IsRejected()
	{
		// Act
		bool created = TicketComparisonRule.TryCreate("""{"!!":[{"val":["other","x"]}]}""", _extensionEngine, out _, out string? error);

		// Assert
		Assert.False(created);
		Assert.Contains("other.x", error, StringComparison.Ordinal);
	}

	/// <summary>
	/// Verifies that a custom operator with the name of an extension, which an engine without the extensions allows, is walked like any other operator.
	/// </summary>
	/// <param name="name">The operator name.</param>
	[Theory]
	[InlineData("val")]
	[InlineData("exists")]
	[InlineData("sort")]
	[InlineData("try")]
	public void TryCreate_WithACustomOperatorNamedLikeAnExtension_ReadsItsArgumentsAsBefore(string name)
	{
		// Arrange
		JsonLogicEngine engine = new([new NamedOperator(name)]);
		string json = $$"""{"{{name}}":["primary.z",{"var":"primary.a"},{"var":"candidate.b"}]}""";

		// Act
		Assert.True(TicketComparisonRule.TryCreate(json, engine, out TicketComparisonRule? rule, out string? error), error);

		// Assert
		Assert.Equal(["a", "b"], rule.Analysis.FieldPaths);
		Assert.False(rule.Analysis.RequiresComparisonFields);
	}

	private sealed class NamedOperator(string name) : IJsonLogicOperator
	{
		public string Name => name;

		public JsonNode? Evaluate(JsonLogicArguments arguments) => null;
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
