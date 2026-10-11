// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using static GoldBull.TextExtract.Reading.ReadingTestSupport;

namespace GoldBull.TextExtract.Reading;

/// <summary>
/// Tests of the diagnostic types of section 8.2 of the TextExtract specification: <see cref="Diagnostic"/> (value, text form and equality),
/// <see cref="DiagnosticSeverity"/> and <see cref="DiagnosticCodes"/> (the constants and the name lookup for the template codes).
/// </summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class DiagnosticApiTests
{
	/// <summary>The template codes of section 6.2: the identifier of the constant, its value and the name of the code.</summary>
	public static TheoryData<string, string, string> TemplateCodes
	{
		get
		{
			TheoryData<string, string, string> data = new();
			foreach ((string identifier, string value, string name) in CodeRows())
			{
				data.Add(identifier, value, name);
			}

			return data;
		}
	}

	/// <summary>The codes of the template linter of section 6.6: the identifier of the constant, its value and the name of the code.</summary>
	public static TheoryData<string, string, string> LinterCodes
	{
		get
		{
			TheoryData<string, string, string> data = new();
			foreach ((string identifier, string value, string name) in LinterCodeRows())
			{
				data.Add(identifier, value, name);
			}

			return data;
		}
	}

	/// <summary>Codes that are unknown or intentionally unassigned, and texts that are not codes.</summary>
	public static TheoryData<string> UnknownCodes =>
		new()
		{
			string.Empty,
			"TX0000",
			"TX0013",
			"TX0116",
			"TX0207",
			"TX0221",
			"TX0300",
			"TX0313",
			"TX0502",
			"TX0700",
			"TX0709",
			"TX0713",
			"TX1006",
			"TX2017",
			"TX3001",
			"TX3027",
			"TX9999",
			"tx0104",
			" TX0104",
			"TX0104 ",
			"TX104",
			"XX0104",
			"DuplicateField",
		};

	/// <summary>The severities have the numeric values of section 8.2.</summary>
	[Fact]
	public void DiagnosticSeverity_Values_AreInfoWarningError()
	{
		// Arrange & Act & Assert
		Assert.Equal(0, (int)DiagnosticSeverity.Info);
		Assert.Equal(1, (int)DiagnosticSeverity.Warning);
		Assert.Equal(2, (int)DiagnosticSeverity.Error);
	}

	/// <summary>Each code constant holds its own identifier as its value.</summary>
	/// <param name="identifier">The identifier of the constant.</param>
	/// <param name="value">The value of the constant.</param>
	/// <param name="name">The name of the code.</param>
	[Theory]
	[MemberData(nameof(TemplateCodes))]
	public void DiagnosticCodes_Constant_HoldsItsOwnIdentifier(string identifier, string value, string name)
	{
		// Arrange & Act & Assert
		Assert.Equal(identifier, value);
		Assert.False(string.IsNullOrEmpty(name));
	}

	/// <summary>GetName returns the name of section 6.2 for each template code.</summary>
	/// <param name="identifier">The identifier of the constant.</param>
	/// <param name="value">The value of the constant.</param>
	/// <param name="name">The name of the code.</param>
	[Theory]
	[MemberData(nameof(TemplateCodes))]
	public void GetName_TemplateCode_ReturnsTheNameOfTheSpecification(string identifier, string value, string name)
	{
		// Arrange & Act
		string? actual = DiagnosticCodes.GetName(value);

		// Assert
		Assert.Equal(name, actual);
		Assert.False(string.IsNullOrEmpty(identifier));
	}

	/// <summary>The names of the template codes are unique (section 6.1).</summary>
	[Fact]
	public void GetName_TemplateCodes_HaveUniqueNames()
	{
		// Arrange
		List<string> names = [];
		foreach ((string _, string value, string _) in CodeRows())
		{
			string? name = DiagnosticCodes.GetName(value);
			Assert.NotNull(name);
			names.Add(name);
		}

		// Act
		int distinct = names.Distinct(StringComparer.Ordinal).Count();

		// Assert
		Assert.Equal(69, names.Count);
		Assert.Equal(names.Count, distinct);
	}

	/// <summary>Each linter code (section 6.6) has a constant that holds its own identifier.</summary>
	/// <param name="identifier">The identifier of the constant.</param>
	/// <param name="value">The value of the constant.</param>
	/// <param name="name">The name of the code.</param>
	[Theory]
	[MemberData(nameof(LinterCodes))]
	public void DiagnosticCodes_LinterConstant_HoldsItsOwnIdentifier(string identifier, string value, string name)
	{
		// Arrange & Act & Assert
		Assert.Equal(identifier, value);
		Assert.False(string.IsNullOrEmpty(name));
	}

	/// <summary>GetName returns the name of section 6.6 for each linter code.</summary>
	/// <param name="identifier">The identifier of the constant.</param>
	/// <param name="value">The value of the constant.</param>
	/// <param name="name">The name of the code.</param>
	[Theory]
	[MemberData(nameof(LinterCodes))]
	public void GetName_LinterCode_ReturnsTheNameOfTheSpecification(string identifier, string value, string name)
	{
		// Arrange & Act
		string? actual = DiagnosticCodes.GetName(value);

		// Assert
		Assert.Equal(name, actual);
		Assert.False(string.IsNullOrEmpty(identifier));
	}

	/// <summary>The names of the linter codes are unique and differ from the names of the template codes (section 6.1).</summary>
	[Fact]
	public void GetName_LinterCodes_HaveNamesOfTheirOwn()
	{
		// Arrange
		string[] linter = [.. LinterCodeRows().Select(static row => DiagnosticCodes.GetName(row.Value) ?? string.Empty)];
		string[] template = [.. CodeRows().Select(static row => DiagnosticCodes.GetName(row.Value) ?? string.Empty)];

		// Act
		int distinct = linter.Distinct(StringComparer.Ordinal).Count();

		// Assert
		Assert.Equal(9, linter.Length);
		Assert.Equal(linter.Length, distinct);
		Assert.DoesNotContain(string.Empty, linter);
		Assert.Empty(linter.Intersect(template, StringComparer.Ordinal));
	}

	/// <summary>The numbers next to the linter block are not codes.</summary>
	/// <param name="code">The text.</param>
	[Theory]
	[InlineData("TX0600")]
	[InlineData("TX0610")]
	[InlineData("TX0709")]
	public void GetName_UnassignedLinterNumber_ReturnsNull(string code)
	{
		// Arrange & Act & Assert
		Assert.Null(DiagnosticCodes.GetName(code));
	}

	/// <summary>GetName returns null for an unknown or unassigned code (section 8.2).</summary>
	/// <param name="code">The text.</param>
	[Theory]
	[MemberData(nameof(UnknownCodes))]
	public void GetName_UnknownCode_ReturnsNull(string code)
	{
		// Arrange & Act & Assert
		Assert.Null(DiagnosticCodes.GetName(code));
	}

	/// <summary>GetName throws ArgumentNullException for a null code (section 8.2).</summary>
	[Fact]
	public void GetName_NullCode_ThrowsArgumentNullException()
	{
		// Arrange & Act & Assert
		Assert.Throws<ArgumentNullException>(() => DiagnosticCodes.GetName(null!));
	}

	/// <summary>The diagnostic record holds the values it is created with; the source defaults to null.</summary>
	[Fact]
	public void Diagnostic_New_HoldsItsValues()
	{
		// Arrange & Act
		Diagnostic diagnostic = new("TX0104", DiagnosticSeverity.Error, "message", 3, 7);
		Diagnostic withSource = new("TX0104", DiagnosticSeverity.Warning, "other", 4, 8, "template");

		// Assert
		Assert.Equal("TX0104", diagnostic.Code);
		Assert.Equal(DiagnosticSeverity.Error, diagnostic.Severity);
		Assert.Equal("message", diagnostic.Message);
		Assert.Equal(3, diagnostic.Line);
		Assert.Equal(7, diagnostic.Column);
		Assert.Null(diagnostic.Source);
		Assert.Equal("template", withSource.Source);
		Assert.Equal(DiagnosticSeverity.Warning, withSource.Severity);
	}

	/// <summary>The text form writes source, code, severity, position and message (section 8.2).</summary>
	[Fact]
	public void Diagnostic_ToString_WritesSourceCodeSeverityPositionAndMessage()
	{
		// Arrange
		Diagnostic diagnostic = new(
			"TX1001",
			DiagnosticSeverity.Error,
			"Extraction aborted by the rule at template line 6 in state 'Start' (boom): input line 2 is 'x'.",
			2,
			0,
			"second");

		// Act
		string text = diagnostic.ToString();

		// Assert
		Assert.Equal(
			"second: TX1001 Error at 2:0: Extraction aborted by the rule at template line 6 in state 'Start' (boom): input line 2 is 'x'.",
			text);
	}

	/// <summary>Without a source the text form starts with the code (section 8.2).</summary>
	[Fact]
	public void Diagnostic_ToString_WithoutSourceStartsWithTheCode()
	{
		// Arrange
		Diagnostic diagnostic = new("TX0104", DiagnosticSeverity.Error, "Field 'ok' duplicates the field.", 3, 7);

		// Act & Assert
		Assert.Equal("TX0104 Error at 3:7: Field 'ok' duplicates the field.", diagnostic.ToString());
	}

	/// <summary>When the line is 0 the position is left out (section 8.2).</summary>
	[Fact]
	public void Diagnostic_ToString_WithLineZeroLeavesThePositionOut()
	{
		// Arrange
		Diagnostic withSource = new("TX2002", DiagnosticSeverity.Error, "Template 'first' declares no key field.", 0, 0, "first");
		Diagnostic withoutSource = new("TX2001", DiagnosticSeverity.Error, "A template set needs at least one template.", 0, 0);
		Diagnostic columnOnly = new("TX9999", DiagnosticSeverity.Error, "m", 0, 5);

		// Act & Assert
		Assert.Equal("first: TX2002 Error: Template 'first' declares no key field.", withSource.ToString());
		Assert.Equal("TX2001 Error: A template set needs at least one template.", withoutSource.ToString());
		Assert.Equal("TX9999 Error: m", columnOnly.ToString());
	}

	/// <summary>The severity is written by its name (section 8.2).</summary>
	[Fact]
	public void Diagnostic_ToString_WritesTheSeverityName()
	{
		// Arrange & Act & Assert
		Assert.Equal("TX0112 Warning at 3:7: m", new Diagnostic("TX0112", DiagnosticSeverity.Warning, "m", 3, 7).ToString());
		Assert.Equal("TX0310 Info at 5:9: m", new Diagnostic("TX0310", DiagnosticSeverity.Info, "m", 5, 9).ToString());
	}

	/// <summary>The text form of a diagnostic produced by reading uses the position of the template (sections 6.1 and 8.2).</summary>
	[Fact]
	public void Diagnostic_ToString_OfAReadDiagnostic_UsesThePositionInTheTemplate()
	{
		// Arrange & Act
		TemplateParseResult result = TextExtractTemplate.Parse(string.Empty);

		// Assert
		Assert.Equal("TX0002 Error at 1:1: The first directive must be 'textextract 1', 'textextract 2' or 'textextract 3'.", result.Diagnostics[0].ToString());
	}

	/// <summary>Diagnostics have the structural equality of a record (section 8.2).</summary>
	[Fact]
	public void Diagnostic_Equality_IsStructural()
	{
		// Arrange
		Diagnostic first = new("TX0104", DiagnosticSeverity.Error, "m", 3, 7, "s");
		Diagnostic same = new("TX0104", DiagnosticSeverity.Error, "m", 3, 7, "s");

		// Act & Assert
		Assert.Equal(first, same);
		Assert.True(first == same);
		Assert.Equal(first.GetHashCode(), same.GetHashCode());
		Assert.NotEqual(first, first with { Code = "TX0105" });
		Assert.NotEqual(first, first with { Severity = DiagnosticSeverity.Warning });
		Assert.NotEqual(first, first with { Message = "n" });
		Assert.NotEqual(first, first with { Line = 4 });
		Assert.NotEqual(first, first with { Column = 8 });
		Assert.NotEqual(first, first with { Source = null });
		Assert.True(first != (first with { Source = "t" }));
	}

	/// <summary>Two reads of the same text return equal diagnostics.</summary>
	[Fact]
	public void Diagnostic_FromTwoReads_AreEqual()
	{
		// Arrange
		string source = Lines("textextract 1", "field OK `y`", "field A `x` bogus", "state S", "  match `{{OK}}`");

		// Act
		Diagnostic first = TextExtractTemplate.Parse(source).Diagnostics[0];
		Diagnostic second = TextExtractTemplate.Parse(source).Diagnostics[0];

		// Assert
		Assert.Equal(first, second);
		Assert.Equal(first.GetHashCode(), second.GetHashCode());
	}

	/// <summary>The code that a read reports is a defined code whose name can be looked up (sections 6.1 and 8.2).</summary>
	/// <param name="vectorId">The vector id.</param>
	[Theory]
	[MemberData(nameof(ReadingVectorTests.VectorIds), MemberType = typeof(ReadingVectorTests))]
	public void GetName_CodeReportedByAVector_IsKnown(string vectorId)
	{
		// Arrange
		ReadingVector vector = ReadingVectorCatalog.All().Single(candidate => candidate.Id == vectorId);

		// Act
		TemplateParseResult result = TextExtractTemplate.Parse(vector.Text, vector.Options);

		// Assert
		foreach (Diagnostic diagnostic in result.Diagnostics)
		{
			Assert.NotNull(DiagnosticCodes.GetName(diagnostic.Code));
		}
	}

	private static (string Identifier, string Value, string Name)[] LinterCodeRows()
	{
		return
		[
			(nameof(DiagnosticCodes.TX0601), DiagnosticCodes.TX0601, "StateNeverEntered"),
			(nameof(DiagnosticCodes.TX0602), DiagnosticCodes.TX0602, "FieldNeverRecorded"),
			(nameof(DiagnosticCodes.TX0603), DiagnosticCodes.TX0603, "DuplicateRule"),
			(nameof(DiagnosticCodes.TX0604), DiagnosticCodes.TX0604, "BacktrackingRisk"),
			(nameof(DiagnosticCodes.TX0605), DiagnosticCodes.TX0605, "StateNameDiffersInCase"),
			(nameof(DiagnosticCodes.TX0606), DiagnosticCodes.TX0606, "VersionTwoKeywordName"),
			(nameof(DiagnosticCodes.TX0607), DiagnosticCodes.TX0607, "DeadRuleAfterCatchAll"),
			(nameof(DiagnosticCodes.TX0608), DiagnosticCodes.TX0608, "CarryEmitsAtEnd"),
			(nameof(DiagnosticCodes.TX0609), DiagnosticCodes.TX0609, "TypeNeverConverts"),
		];
	}

	private static (string Identifier, string Value, string Name)[] CodeRows()
	{
		return
		[
			(nameof(DiagnosticCodes.TX0001), DiagnosticCodes.TX0001, "TextTooLarge"),
			(nameof(DiagnosticCodes.TX0002), DiagnosticCodes.TX0002, "MissingHeader"),
			(nameof(DiagnosticCodes.TX0003), DiagnosticCodes.TX0003, "UnsupportedVersion"),
			(nameof(DiagnosticCodes.TX0004), DiagnosticCodes.TX0004, "InvalidCharacter"),
			(nameof(DiagnosticCodes.TX0005), DiagnosticCodes.TX0005, "ControlCharacter"),
			(nameof(DiagnosticCodes.TX0006), DiagnosticCodes.TX0006, "UnterminatedPattern"),
			(nameof(DiagnosticCodes.TX0007), DiagnosticCodes.TX0007, "UnterminatedString"),
			(nameof(DiagnosticCodes.TX0008), DiagnosticCodes.TX0008, "InvalidStringEscape"),
			(nameof(DiagnosticCodes.TX0009), DiagnosticCodes.TX0009, "DuplicateHeader"),
			(nameof(DiagnosticCodes.TX0010), DiagnosticCodes.TX0010, "ExpectedKeyword"),
			(nameof(DiagnosticCodes.TX0011), DiagnosticCodes.TX0011, "UnknownKeyword"),
			(nameof(DiagnosticCodes.TX0012), DiagnosticCodes.TX0012, "UnexpectedToken"),
			(nameof(DiagnosticCodes.TX0101), DiagnosticCodes.TX0101, "FieldAfterState"),
			(nameof(DiagnosticCodes.TX0102), DiagnosticCodes.TX0102, "MalformedField"),
			(nameof(DiagnosticCodes.TX0103), DiagnosticCodes.TX0103, "InvalidFieldName"),
			(nameof(DiagnosticCodes.TX0104), DiagnosticCodes.TX0104, "DuplicateField"),
			(nameof(DiagnosticCodes.TX0105), DiagnosticCodes.TX0105, "UnknownFieldOption"),
			(nameof(DiagnosticCodes.TX0106), DiagnosticCodes.TX0106, "DuplicateFieldOption"),
			(nameof(DiagnosticCodes.TX0107), DiagnosticCodes.TX0107, "PlaceholderNeedsText"),
			(nameof(DiagnosticCodes.TX0108), DiagnosticCodes.TX0108, "IncompatibleOptions"),
			(nameof(DiagnosticCodes.TX0109), DiagnosticCodes.TX0109, "NoFields"),
			(nameof(DiagnosticCodes.TX0110), DiagnosticCodes.TX0110, "TooManyFields"),
			(nameof(DiagnosticCodes.TX0111), DiagnosticCodes.TX0111, "ReservedName"),
			(nameof(DiagnosticCodes.TX0112), DiagnosticCodes.TX0112, "UnusedField"),
			(nameof(DiagnosticCodes.TX0113), DiagnosticCodes.TX0113, "EmptyFieldPattern"),
			(nameof(DiagnosticCodes.TX0114), DiagnosticCodes.TX0114, "MalformedAtEnd"),
			(nameof(DiagnosticCodes.TX0115), DiagnosticCodes.TX0115, "DuplicateAtEnd"),
			(nameof(DiagnosticCodes.TX0201), DiagnosticCodes.TX0201, "MalformedState"),
			(nameof(DiagnosticCodes.TX0202), DiagnosticCodes.TX0202, "InvalidStateName"),
			(nameof(DiagnosticCodes.TX0203), DiagnosticCodes.TX0203, "DuplicateState"),
			(nameof(DiagnosticCodes.TX0204), DiagnosticCodes.TX0204, "NoStates"),
			(nameof(DiagnosticCodes.TX0205), DiagnosticCodes.TX0205, "TooManyStates"),
			(nameof(DiagnosticCodes.TX0206), DiagnosticCodes.TX0206, "UnreachableState"),
			(nameof(DiagnosticCodes.TX0210), DiagnosticCodes.TX0210, "RuleOutsideState"),
			(nameof(DiagnosticCodes.TX0211), DiagnosticCodes.TX0211, "MalformedRule"),
			(nameof(DiagnosticCodes.TX0212), DiagnosticCodes.TX0212, "ExpectedThen"),
			(nameof(DiagnosticCodes.TX0213), DiagnosticCodes.TX0213, "UnknownAction"),
			(nameof(DiagnosticCodes.TX0214), DiagnosticCodes.TX0214, "MissingGotoTarget"),
			(nameof(DiagnosticCodes.TX0215), DiagnosticCodes.TX0215, "MalformedActionList"),
			(nameof(DiagnosticCodes.TX0216), DiagnosticCodes.TX0216, "ConflictingActions"),
			(nameof(DiagnosticCodes.TX0217), DiagnosticCodes.TX0217, "AbortCombined"),
			(nameof(DiagnosticCodes.TX0218), DiagnosticCodes.TX0218, "TooManyRules"),
			(nameof(DiagnosticCodes.TX0219), DiagnosticCodes.TX0219, "TooManyRulesInState"),
			(nameof(DiagnosticCodes.TX0220), DiagnosticCodes.TX0220, "UnknownState"),
			(nameof(DiagnosticCodes.TX0301), DiagnosticCodes.TX0301, "InvalidPattern"),
			(nameof(DiagnosticCodes.TX0302), DiagnosticCodes.TX0302, "PatternTooLong"),
			(nameof(DiagnosticCodes.TX0303), DiagnosticCodes.TX0303, "ExpandedPatternTooLong"),
			(nameof(DiagnosticCodes.TX0304), DiagnosticCodes.TX0304, "ForeignCapture"),
			(nameof(DiagnosticCodes.TX0305), DiagnosticCodes.TX0305, "MalformedReference"),
			(nameof(DiagnosticCodes.TX0306), DiagnosticCodes.TX0306, "UnknownFieldReference"),
			(nameof(DiagnosticCodes.TX0307), DiagnosticCodes.TX0307, "DuplicateReference"),
			(nameof(DiagnosticCodes.TX0308), DiagnosticCodes.TX0308, "ReferenceInFieldPattern"),
			(nameof(DiagnosticCodes.TX0309), DiagnosticCodes.TX0309, "InvalidFieldPattern"),
			(nameof(DiagnosticCodes.TX0310), DiagnosticCodes.TX0310, "BacktrackingRule"),
			(nameof(DiagnosticCodes.TX0311), DiagnosticCodes.TX0311, "ScreenlessRuleRejected"),
			(nameof(DiagnosticCodes.TX0312), DiagnosticCodes.TX0312, "BacktrackingRiskRejected"),
			(nameof(DiagnosticCodes.TX0401), DiagnosticCodes.TX0401, "UnknownFieldType"),
			(nameof(DiagnosticCodes.TX0402), DiagnosticCodes.TX0402, "TypeNeedsName"),
			(nameof(DiagnosticCodes.TX0701), DiagnosticCodes.TX0701, "MalformedFragment"),
			(nameof(DiagnosticCodes.TX0702), DiagnosticCodes.TX0702, "FragmentAfterState"),
			(nameof(DiagnosticCodes.TX0703), DiagnosticCodes.TX0703, "InvalidFragmentName"),
			(nameof(DiagnosticCodes.TX0704), DiagnosticCodes.TX0704, "DuplicateFragment"),
			(nameof(DiagnosticCodes.TX0705), DiagnosticCodes.TX0705, "EmptyFragmentPattern"),
			(nameof(DiagnosticCodes.TX0706), DiagnosticCodes.TX0706, "InvalidFragmentPattern"),
			(nameof(DiagnosticCodes.TX0707), DiagnosticCodes.TX0707, "FieldReferenceInFragment"),
			(nameof(DiagnosticCodes.TX0708), DiagnosticCodes.TX0708, "UnknownFragment"),
			(nameof(DiagnosticCodes.TX0710), DiagnosticCodes.TX0710, "UnusedFragment"),
			(nameof(DiagnosticCodes.TX0711), DiagnosticCodes.TX0711, "DefaultNeedsText"),
			(nameof(DiagnosticCodes.TX0712), DiagnosticCodes.TX0712, "InvalidDefaultValue"),
		];
	}
}
