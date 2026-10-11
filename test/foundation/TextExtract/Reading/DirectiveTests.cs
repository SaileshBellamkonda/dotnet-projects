// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using static GoldBull.TextExtract.Reading.ReadingTestSupport;

namespace GoldBull.TextExtract.Reading;

/// <summary>
/// Tests of the directives of section 2.5 of the TextExtract specification: <c>field</c> and its options, <c>at-end</c>, <c>state</c> and <c>match</c> with its
/// actions. Valid forms are read and the compiled shape is asserted; the invalid forms are covered by the diagnostic tests.
/// </summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class DirectiveTests
{
	/// <summary>Every valid <c>then</c> clause of section 2.5.4: single actions and one record action with one flow action.</summary>
	public static TheoryData<string> ValidActionClauses =>
		new()
		{
			"emit",
			"reset",
			"reset-all",
			"fall-through",
			"stop",
			"finish",
			"goto S",
			"abort",
			"abort \"text\"",
			"abort \"\"",
			"emit, goto S",
			"emit,goto S",
			"emit , goto S",
			"goto S, emit",
			"reset, fall-through",
			"fall-through, reset",
			"reset-all, finish",
			"finish, reset-all",
			"emit, stop",
			"stop, emit",
			"emit, finish",
			"reset, goto S",
			"reset-all, fall-through",
		};

	/// <summary>Each valid combination of field options, with the flags it sets (in the order carry, backfill, collect, required, key).</summary>
	public static TheoryData<string, string> ValidOptionSets =>
		new()
		{
			{ string.Empty, string.Empty },
			{ "carry", "carry" },
			{ "backfill", "backfill" },
			{ "collect", "collect" },
			{ "required", "required" },
			{ "key", "key" },
			{ "carry required", "carry,required" },
			{ "required carry", "carry,required" },
			{ "carry collect", "carry,collect" },
			{ "collect carry", "carry,collect" },
			{ "collect required", "collect,required" },
			{ "required collect", "collect,required" },
			{ "carry key", "carry,key" },
			{ "key carry", "carry,key" },
			{ "required key", "required,key" },
			{ "carry required key", "carry,required,key" },
			{ "key required carry", "carry,required,key" },
			{ "collect carry required", "carry,collect,required" },
		};

	// ---------------------------------------------------------------- field

	/// <summary>The options of a field set exactly the matching flags, in any order (section 2.5.1).</summary>
	/// <param name="options">The options as written after the pattern.</param>
	/// <param name="expectedFlags">The expected flags, joined by commas.</param>
	[Theory]
	[MemberData(nameof(ValidOptionSets))]
	public void Parse_ValidFieldOptions_SetTheMatchingFlags(string options, string expectedFlags)
	{
		// Arrange
		string source = Lines("textextract 1", "field OK `y`", "field A `x` " + options, "state S", "  match `{{OK}}{{A}}`");

		// Act
		TextExtractTemplate template = ParseClean(source);

		// Assert
		FieldDefinition field = template.Fields[1];
		List<string> flags = [];
		if (field.IsCarry)
		{
			flags.Add("carry");
		}

		if (field.IsBackfill)
		{
			flags.Add("backfill");
		}

		if (field.IsCollect)
		{
			flags.Add("collect");
		}

		if (field.IsRequired)
		{
			flags.Add("required");
		}

		if (field.IsKey)
		{
			flags.Add("key");
		}

		Assert.Equal(expectedFlags, string.Join(',', flags));
		Assert.Null(field.Placeholder);
		Assert.False(template.Fields[0].IsCarry || template.Fields[0].IsBackfill || template.Fields[0].IsCollect || template.Fields[0].IsRequired || template.Fields[0].IsKey);
	}

	/// <summary><c>placeholder</c> goes with <c>collect</c>, in either order, and the text is recorded (section 2.5.1).</summary>
	/// <param name="options">The options as written after the pattern.</param>
	[Theory]
	[InlineData("collect placeholder \"None\"")]
	[InlineData("placeholder \"None\" collect")]
	[InlineData("collect required carry placeholder \"None\"")]
	[InlineData("placeholder \"None\" required collect carry")]
	public void Parse_PlaceholderWithCollect_RecordsTheText(string options)
	{
		// Arrange
		string source = Lines("textextract 1", "field OK `y`", "field A `x` " + options, "state S", "  match `{{OK}}{{A}}`");

		// Act
		TextExtractTemplate template = ParseClean(source);

		// Assert
		Assert.True(template.Fields[1].IsCollect);
		Assert.Equal("None", template.Fields[1].Placeholder);
	}

	/// <summary>The field pattern is the fragment itself, without a surrounding capture (section 8.5).</summary>
	[Fact]
	public void Parse_FieldPattern_IsTheFragmentWithoutACapture()
	{
		// Arrange
		string source = Lines("textextract 1", "field OK `(?:a|b)+\\s*`", "state S", "  match `{{OK}}`");

		// Act
		TextExtractTemplate template = ParseClean(source);

		// Assert
		Assert.Equal("(?:a|b)+\\s*", template.Fields[0].Pattern);
	}

	/// <summary>The key fields are listed in declaration order, key fields only (sections 2.5.1 and 8.5).</summary>
	[Fact]
	public void Parse_KeyFields_AreListedInDeclarationOrder()
	{
		// Arrange
		string source = Lines(
			"textextract 1",
			"field B `b` key",
			"field C `c`",
			"field D `d` key required",
			"field A `a` carry key",
			"field E `e`",
			"state S",
			"  match `{{B}}{{C}}{{D}}{{A}}{{E}}`");

		// Act
		TextExtractTemplate template = ParseClean(source);

		// Assert
		AssertNames(template.KeyFieldNames, "B", "D", "A");
		AssertNames(template.FieldNames, "B", "C", "D", "A", "E");
		bool[] expectedKeys = [true, false, true, true, false];
		Assert.Equal(expectedKeys, template.Fields.Select(static field => field.IsKey).ToArray());
	}

	/// <summary>A template without a key field has no key field names (section 2.5.1).</summary>
	[Fact]
	public void Parse_WithoutKeyFields_HasNoKeyFieldNames()
	{
		// Arrange & Act
		TextExtractTemplate template = ParseClean(BASE_TEMPLATE);

		// Assert
		Assert.Empty(template.KeyFieldNames);
	}

	/// <summary>A field may be referenced by several rules, each at most once per rule (section 2.5.1).</summary>
	[Fact]
	public void Parse_FieldReferencedByManyRules_IsValid()
	{
		// Arrange
		string source = Lines(
			"textextract 1",
			"field OK `y`",
			"state S",
			"  match `a{{OK}}`",
			"  match `b{{OK}}`",
			"  match `c{{OK}}` then emit");

		// Act
		TextExtractTemplate template = ParseClean(source);

		// Assert
		Assert.Equal(3, template.RuleCount);
	}

	// ---------------------------------------------------------------- state and match

	/// <summary>A rule without <c>then</c> only captures (section 2.5.4).</summary>
	[Fact]
	public void Parse_RuleWithoutActions_IsValid()
	{
		// Arrange
		string source = Lines("textextract 1", "field OK `y`", "state S", "  match `{{OK}}`", "  match `no field at all`");

		// Act
		TextExtractTemplate template = ParseClean(source);

		// Assert
		Assert.Equal(2, template.RuleCount);
	}

	/// <summary>Every valid action list is accepted: single actions, and one record action together with one flow action (sections 2.4 and 2.5.4).</summary>
	/// <param name="clause">The actions after <c>then</c>.</param>
	[Theory]
	[MemberData(nameof(ValidActionClauses))]
	public void Parse_ValidActionList_IsAccepted(string clause)
	{
		// Arrange
		string source = Lines("textextract 1", "field OK `y`", "state S", "  match `{{OK}}` then " + clause);

		// Act
		TextExtractTemplate template = ParseClean(source);

		// Assert
		Assert.Equal(1, template.RuleCount);
		AssertNames(template.StateNames, "S");
	}

	/// <summary>A <c>goto</c> to the current state is allowed (section 3.6).</summary>
	[Fact]
	public void Parse_GotoToTheCurrentState_IsAllowed()
	{
		// Arrange
		string source = Lines("textextract 1", "field OK `y`", "state S", "  match `{{OK}}` then goto S");

		// Act & Assert
		Assert.Equal(1, ParseClean(source).RuleCount);
	}

	/// <summary>The number of rules counts the rules of every state (section 8.5).</summary>
	[Fact]
	public void Parse_RuleCount_CountsTheRulesOfEveryState()
	{
		// Arrange
		string source = Lines(
			"textextract 1",
			"field OK `y`",
			"state A",
			"  match `{{OK}}` then goto B",
			"  match `x`",
			"state B",
			"  match `{{OK}}` then goto C",
			"state C",
			"  match `x` then goto A",
			"  match `y`",
			"  match `z`");

		// Act
		TextExtractTemplate template = ParseClean(source);

		// Assert
		Assert.Equal(6, template.RuleCount);
		AssertNames(template.StateNames, "A", "B", "C");
	}

	/// <summary>The same pattern may appear in several rules and several states (section 2.5.4).</summary>
	[Fact]
	public void Parse_RepeatedRulePatterns_AreAccepted()
	{
		// Arrange
		string source = Lines(
			"textextract 1",
			"field OK `y`",
			"state A",
			"  match `{{OK}}`",
			"  match `{{OK}}`",
			"  match `{{OK}}` then goto B",
			"state B",
			"  match `{{OK}}` then goto A");

		// Act & Assert
		Assert.Equal(4, ParseClean(source).RuleCount);
	}

	/// <summary>A rule may use any number of different fields, each once (section 3.4).</summary>
	[Fact]
	public void Parse_RuleWithSeveralFields_IsAccepted()
	{
		// Arrange
		string source = Lines(
			"textextract 1",
			"field A `a`",
			"field B `b`",
			"field C `c`",
			"state S",
			"  match `{{A}}-{{B}}-{{C}}` then emit");

		// Act & Assert
		Assert.Equal(1, ParseClean(source).RuleCount);
	}
}
