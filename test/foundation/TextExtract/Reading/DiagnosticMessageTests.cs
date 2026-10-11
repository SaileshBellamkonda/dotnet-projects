// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using static GoldBull.TextExtract.Reading.ReadingTestSupport;

namespace GoldBull.TextExtract.Reading;

/// <summary>
/// Tests of the message of the template diagnostics (sections 6.1 and 6.2): the message templates are used verbatim with their
/// placeholders replaced, author text and input excerpts are cut to 64 characters, and control characters are shown as a question
/// mark. The wording of the reason that the platform's regular-expression parser gives is never asserted.
/// </summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class DiagnosticMessageTests
{
	private const string ACTIONS = "actions are emit, reset, reset-all, fall-through, goto, stop, finish and abort.";

	/// <summary>The message of a diagnostic for a text and limits, each row being text, limits, code and expected message.</summary>
	public static TheoryData<string, string, string, string> Messages
	{
		get
		{
			TheoryData<string, string, string, string> data = new();
			data.Add(BASE_TEMPLATE, "MaxTemplateChars=20", "TX0001", "The text has " + Inv(BASE_TEMPLATE.Length) + " characters; the limit is 20.");
			data.Add(Lines("field OK `y`", "state S", "  match `{{OK}}`"), string.Empty, "TX0002", "The first directive must be 'textextract 1', 'textextract 2' or 'textextract 3'.");
			data.Add(Lines("textextract 4", "field OK `y`", "state S", "  match `{{OK}}`"), string.Empty, "TX0003", "Format version '4' is not supported; this engine reads versions 1 to 3.");
			data.Add(Lines("textextract", "field OK `y`", "state S", "  match `{{OK}}`"), string.Empty, "TX0003", "Format version '' is not supported; this engine reads versions 1 to 3.");
			data.Add(At3("field A `x"), string.Empty, "TX0006", "The pattern starting here is not closed by a backtick on the same line.");
			data.Add(At3("field A `x` collect placeholder \"None"), string.Empty, "TX0007", "The string starting here is not closed by a double quote on the same line.");
			data.Add(At3("field A `x` collect placeholder \"a\\nb\""), string.Empty, "TX0008", "Only \\\" and \\\\ may follow a backslash in a string.");
			data.Add(Lines("textextract 1", "textextract 1", "field OK `y`", "state S", "  match `{{OK}}`"), string.Empty, "TX0009", "The header 'textextract 1' appears more than once.");
			data.Add(At3("`x`"), string.Empty, "TX0010", "A line must start with a keyword: textextract, field, at-end, state, match.");
			data.Add(At3("feild A `x`"), string.Empty, "TX0011", "Unknown keyword 'feild'.");
			data.Add(At3("at-end emit extra"), string.Empty, "TX0012", "Unexpected 'extra'; the line should end here.");
			data.Add(Rule5("field B `y`"), string.Empty, "TX0101", "Fields must be declared before the first state.");
			data.Add(At3("field A"), string.Empty, "TX0102", "Expected: field NAME PATTERN [options].");
			data.Add(At3("field 1A `x`"), string.Empty, "TX0103", "'1A' is not a valid field name: use letters, digits and underscores, do not start with a digit, at most 64 characters.");
			data.Add(At3("field ok `x`"), string.Empty, "TX0104", "Field 'ok' duplicates the field declared at line 2 (names are compared ignoring case).");
			data.Add(At3("field A `x` filldown"), string.Empty, "TX0105", "'filldown' is not a field option; the options are carry, backfill, collect, required, key and placeholder.");
			data.Add(At3("field A `x` carry carry"), string.Empty, "TX0106", "Option 'carry' is given twice.");
			data.Add(At3("field A `x` collect placeholder"), string.Empty, "TX0107", "'placeholder' must be followed by a double-quoted string.");
			data.Add(Lines("textextract 1", "state S", "  match `x`"), string.Empty, "TX0109", "The template declares no fields.");
			data.Add(At3("field A `x`"), "MaxFields=1", "TX0110", "More than 1 fields are declared.");
			data.Add(At3("field emit `x`"), string.Empty, "TX0111", "'emit' is a reserved word and cannot be used as a name.");
			data.Add(At3("field A `x`"), string.Empty, "TX0112", "Field 'A' is never referenced by a rule; its value is always empty.");
			data.Add(At3("field A ``"), string.Empty, "TX0113", "A field pattern must not be empty.");
			data.Add(At3("at-end keep"), string.Empty, "TX0114", "Expected: at-end emit  or  at-end discard.");
			data.Add(Lines("textextract 1", "field OK `y`", "at-end emit", "at-end discard", "state S", "  match `{{OK}}`"), string.Empty, "TX0115", "at-end is already set at line 3.");
			data.Add(Rule5("state"), string.Empty, "TX0201", "Expected: state NAME.");
			data.Add(Rule5("state Bad-Name"), string.Empty, "TX0202", "'Bad-Name' is not a valid state name: use letters, digits and underscores, at most 64 characters.");
			data.Add(Rule5("state S"), string.Empty, "TX0203", "State 'S' is already declared at line 3.");
			data.Add(Lines("textextract 1", "field OK `y`"), string.Empty, "TX0204", "The template declares no states.");
			data.Add(Rule5("state T"), "MaxStates=1", "TX0205", "More than 1 states are declared.");
			data.Add(Rule5("state Orphan"), string.Empty, "TX0206", "State 'Orphan' is never the target of goto and is not the first state.");
			data.Add(Lines("textextract 1", "field OK `y`", "  match `{{OK}}`", "state S", "  match `{{OK}}`"), string.Empty, "TX0210", "A match line must follow a state line.");
			data.Add(Rule5("  match"), string.Empty, "TX0211", "Expected: match PATTERN [then ACTION, ACTION, ...].");
			data.Add(Rule5("  match `{{OK}}` emit"), string.Empty, "TX0212", "Expected 'then' before the actions.");
			data.Add(Rule5("  match `{{OK}}` then record"), string.Empty, "TX0213", "Unknown action 'record'; " + ACTIONS);
			data.Add(Rule5("  match `{{OK}}` then"), string.Empty, "TX0213", "Unknown action ''; " + ACTIONS);
			data.Add(Rule5("  match `{{OK}}` then goto"), string.Empty, "TX0214", "goto must be followed by a state name.");
			data.Add(Rule5("  match `{{OK}}` then emit,"), string.Empty, "TX0215", "Actions are separated by single commas and the list must not end with a comma.");
			data.Add(
				Rule5("  match `{{OK}}` then emit, reset"),
				string.Empty,
				"TX0216",
				"'reset' conflicts with 'emit': a rule has at most one record action (emit, reset, reset-all) and at most one flow action (fall-through, goto, stop, finish, abort).");
			data.Add(Rule5("  match `{{OK}}` then emit, abort"), string.Empty, "TX0217", "abort cannot be combined with other actions.");
			data.Add(Rule5("  match `x`"), "MaxRules=1", "TX0218", "More than 1 rules are declared.");
			data.Add(Rule5("  match `x`"), "MaxRulesPerState=1", "TX0219", "State 'S' has more than 1 rules.");
			data.Add(Rule5("  match `{{OK}}` then goto Nowhere"), string.Empty, "TX0220", "State 'Nowhere' is not declared.");
			data.Add(Rule5("  match `abcdefgh`"), "MaxPatternChars=6", "TX0302", "The pattern has 8 characters; the limit is 6.");
			data.Add(Rule5("  match `{{OK}}a`"), "MaxExpandedPatternChars=8", "TX0303", "The pattern has 9 characters after field patterns are inserted; the limit is 8.");
			data.Add(Rule5("  match `(?<extra>y){{OK}}`"), string.Empty, "TX0304", "The pattern defines a capture group named 'extra'; only {{NAME}} references may capture.");
			data.Add(Rule5("  match `(?'q'y){{OK}}`"), string.Empty, "TX0304", "The pattern defines a capture group named 'q'; only {{NAME}} references may capture.");
			data.Add(Rule5("  match `(?<1>y){{OK}}`"), string.Empty, "TX0304", "The pattern defines a capture group named '1'; only {{NAME}} references may capture.");
			data.Add(Rule5("  match `{{ x }}`"), string.Empty, "TX0305", "'{{' must start a reference of the form {{NAME}}; write \\{ for a literal brace.");
			data.Add(Rule5("  match `{{MISSING}}`"), string.Empty, "TX0306", "Field 'MISSING' is not declared.");
			data.Add(Rule5("  match `{{OK}}{{OK}}`"), string.Empty, "TX0307", "Field 'OK' is referenced twice in one pattern.");
			data.Add(At3("field B `{{OK}}`"), string.Empty, "TX0308", "A field pattern cannot reference other fields.");
			data.Add(
				Rule5("  match `{{OK}}(?=a)`"),
				string.Empty,
				"TX0310",
				"This rule runs on the backtracking engine because its pattern uses a construct the non-backtracking engine does not support.");
			data.Add(Version3("field A `x` as integer"), string.Empty, "TX0401", "'integer' is not a field type; the types are int, uint, bool, ipv4, ipv6, mac, duration, bytes, decimal, cidr4 and cidr6.");
			data.Add(Version3("fragment w"), string.Empty, "TX0701", "A fragment line must be: fragment NAME `pattern`.");
			data.Add(Version3After("fragment w `x`"), string.Empty, "TX0702", "Fragments must be declared before the first state.");
			data.Add(Version3("fragment 1w `x`"), string.Empty, "TX0703", "'1w' is not a valid fragment name: use letters, digits and underscores, do not start with a digit, at most 64 characters.");
			data.Add(Version3("fragment w `x`", "fragment W `x`"), string.Empty, "TX0704", "Fragment 'W' duplicates the fragment declared at line 2 (names are compared ignoring case).");
			data.Add(Version3("fragment w ``"), string.Empty, "TX0705", "A fragment pattern must not be empty.");
			data.Add(Version3("fragment w `{{OK}}`"), string.Empty, "TX0707", "A fragment cannot reference fields.");
			data.Add(Version3("fragment w `{{@nope}}`"), string.Empty, "TX0708", "Fragment 'nope' is not declared on an earlier line.");
			data.Add(Version3("fragment w `x`"), string.Empty, "TX0710", "Fragment 'w' is never referenced.");
			data.Add(Version3("field A `x` default"), string.Empty, "TX0711", "'default' must be followed by a double-quoted string.");
			data.Add(Version3("field A `\\d+` as int default \"x\""), string.Empty, "TX0712", "The default of field 'A' is not a valid int.");
			return data;
		}
	}

	private static string Version3(params ReadOnlySpan<string> lines) => Lines(["textextract 3", .. lines, "field OK `y`", "state S", "  match `{{OK}}`"]);

	private static string Version3After(string line) => Lines("textextract 3", "field OK `y`", "state S", line, "  match `{{OK}}`");

	/// <summary>The message of each diagnostic is its template from section 6.2 of the TextExtract specification with the placeholders replaced.</summary>
	/// <param name="source">The template text.</param>
	/// <param name="limits">The limits that differ from the defaults, as <c>Name=value;Name=value</c>.</param>
	/// <param name="code">The code whose message is checked.</param>
	/// <param name="expected">The expected message.</param>
	[Theory]
	[MemberData(nameof(Messages))]
	public void Read_Diagnostic_UsesTheMessageTemplateVerbatim(string source, string limits, string code, string expected)
	{
		// Arrange
		ArgumentNullException.ThrowIfNull(limits);
		TemplateOptions options = Limited(ParseLimits(limits));

		// Act
		TemplateParseResult result = TextExtractTemplate.Parse(source, options);

		// Assert
		Assert.Equal(expected, Single(result, code).Message);
	}

	/// <summary>No message of a reading vector is empty or still holds a placeholder (the platform's reasons of TX0301 and TX0309 aside).</summary>
	/// <param name="vectorId">The vector id.</param>
	[Theory]
	[MemberData(nameof(ReadingVectorTests.VectorIds), MemberType = typeof(ReadingVectorTests))]
	public void Read_Vector_ProducesCompleteMessages(string vectorId)
	{
		// Arrange
		ReadingVector vector = ReadingVectorCatalog.All().Single(candidate => candidate.Id == vectorId);

		// Act
		TemplateParseResult result = TextExtractTemplate.Parse(vector.Text, vector.Options);

		// Assert
		foreach (Diagnostic diagnostic in result.Diagnostics)
		{
			Assert.False(string.IsNullOrWhiteSpace(diagnostic.Message));
			if (diagnostic.Code is not "TX0301" and not "TX0309")
			{
				Assert.DoesNotMatch("<[A-Za-z]+>", diagnostic.Message);
			}
		}
	}

	/// <summary>TX0301: the message states that the pattern cannot be compiled and gives the platform's reason in parentheses, whose wording is not asserted.</summary>
	[Fact]
	public void Read_TX0301_Message_HasTheDocumentedFrame()
	{
		// Arrange
		string source = Rule5("  match `{{OK}}(`");

		// Act
		TemplateParseResult result = TextExtractTemplate.Parse(source);

		// Assert
		string message = Single(result, "TX0301").Message;
		Assert.StartsWith("The pattern cannot be compiled (", message, StringComparison.Ordinal);
		Assert.EndsWith(").", message, StringComparison.Ordinal);
		Assert.True(message.Length > "The pattern cannot be compiled ().".Length);
	}

	/// <summary>TX0309: the message states that the field pattern cannot be compiled and gives the platform's reason in parentheses, whose wording is not asserted.</summary>
	[Fact]
	public void Read_TX0309_Message_HasTheDocumentedFrame()
	{
		// Arrange
		string source = Lines("textextract 1", "field OK `y`", "field B `(x`", "state S", "  match `{{OK}}{{B}}`");

		// Act
		TemplateParseResult result = TextExtractTemplate.Parse(source);

		// Assert
		string message = Single(result, "TX0309").Message;
		Assert.StartsWith("The field pattern cannot be compiled (", message, StringComparison.Ordinal);
		Assert.EndsWith(").", message, StringComparison.Ordinal);
		Assert.True(message.Length > "The field pattern cannot be compiled ().".Length);
	}

	/// <summary>TX0311: the message says that the rule has no screen and why, for a construct and for a refusal of the platform.</summary>
	/// <param name="line">The rule line.</param>
	/// <param name="reason">The expected reason.</param>
	[Theory]
	[InlineData("  match `{{OK}}(?=a)`", "its pattern uses a construct the non-backtracking engine does not support")]
	[InlineData("  match `(?:[ab]{1000}){1000}`", "the platform refuses to build one for its pattern")]
	public void Read_TX0311_Message_GivesTheReason(string line, string reason)
	{
		// Arrange
		TemplateOptions options = TemplateOptions.Default with { RequireScreens = true };

		// Act
		TemplateParseResult result = TextExtractTemplate.Parse(Rule5(line), options);

		// Assert
		Assert.Equal("This rule has no screen and screens are required: " + reason + ".", Single(result, "TX0311").Message);
	}

	/// <summary>TX0312: the message says that the rule is rejected and gives the reason: either shape of the risk, or a pattern that cannot be examined.</summary>
	/// <param name="line">The rule line.</param>
	/// <param name="reason">The expected reason.</param>
	[Theory]
	[InlineData("  match `(a+)+{{OK}}`", "a repeated group holds a repetition that can match characters which the rest of the group, or the next repetition of the group, could match")]
	[InlineData("  match `(a|aa)+{{OK}}`", "a repeated group has alternatives that can match the same text")]
	[InlineData("  match `\\p{L}{{OK}}`", "the check cannot rule it out, because the pattern has a construct or a size that the check does not examine")]
	public void Read_TX0312_Message_GivesTheReason(string line, string reason)
	{
		// Arrange
		TemplateOptions options = TemplateOptions.Default with { RejectBacktrackingRisk = true };

		// Act
		TemplateParseResult result = TextExtractTemplate.Parse(Rule5(line), options);

		// Assert
		Assert.Equal("This rule is rejected because its pattern may backtrack catastrophically: " + reason + ".", Single(result, "TX0312").Message);
	}

	/// <summary>TX0004: a non-ASCII letter is shown as itself with its code point in at least four uppercase hexadecimal digits.</summary>
	[Fact]
	public void Read_TX0004_NonAsciiLetter_IsShownWithItsCodePoint()
	{
		// Arrange
		string source = At3("field A é `x`");

		// Act
		TemplateParseResult result = TextExtractTemplate.Parse(source);

		// Assert
		Assert.Equal(
			"Unexpected character 'é' (U+00E9); patterns go in backticks and strings in double quotes.",
			Single(result, "TX0004").Message);
	}

	/// <summary>TX0004: a lone surrogate is shown as a question mark with its code unit.</summary>
	[Fact]
	public void Read_TX0004_LoneSurrogate_IsShownAsAQuestionMark()
	{
		// Arrange
		string source = At3("field A \uD800 `x`");

		// Act
		TemplateParseResult result = TextExtractTemplate.Parse(source);

		// Assert
		Assert.Equal(
			"Unexpected character '?' (U+D800); patterns go in backticks and strings in double quotes.",
			Single(result, "TX0004").Message);
	}

	/// <summary>TX0004: a control character is shown as a question mark with its code point.</summary>
	/// <param name="control">The control character.</param>
	/// <param name="code">The expected code point text.</param>
	[Theory]
	[InlineData('\u007F', "007F")]
	[InlineData('\u0085', "0085")]
	[InlineData('\u000B', "000B")]
	public void Read_TX0004_ControlCharacter_IsShownAsAQuestionMark(char control, string code)
	{
		// Arrange
		string source = At3("field A " + control + " `x`");

		// Act
		TemplateParseResult result = TextExtractTemplate.Parse(source);

		// Assert
		Assert.Equal(
			"Unexpected character '?' (U+" + code + "); patterns go in backticks and strings in double quotes.",
			Single(result, "TX0004").Message);
	}

	/// <summary>TX0005: the control character is named by its code point in at least four uppercase hexadecimal digits.</summary>
	/// <param name="control">The control character.</param>
	/// <param name="code">The expected code point text.</param>
	[Theory]
	[InlineData('\u0000', "0000")]
	[InlineData('\u0001', "0001")]
	[InlineData('\u007F', "007F")]
	[InlineData('\u0085', "0085")]
	[InlineData('\u009F', "009F")]
	public void Read_TX0005_ControlCharacter_IsNamedByItsCodePoint(char control, string code)
	{
		// Arrange
		string source = At3("field A `x" + control + "y`");

		// Act
		TemplateParseResult result = TextExtractTemplate.Parse(source);

		// Assert
		Assert.Equal("Control character U+" + code + " is not allowed in a pattern or string.", Single(result, "TX0005").Message);
	}

	/// <summary>Template text in a message is cut to 64 characters followed by three dots (section 6.1).</summary>
	[Fact]
	public void Read_TX0011_WordLongerThan64Characters_IsCutAndEllipsized()
	{
		// Arrange
		string source = At3(new string('x', 70) + " A `x`");

		// Act
		TemplateParseResult result = TextExtractTemplate.Parse(source);

		// Assert
		Assert.Equal("Unknown keyword '" + new string('x', 64) + "...'.", Single(result, "TX0011").Message);
	}

	/// <summary>A word of exactly 64 characters is shown whole, without dots (section 6.1).</summary>
	[Fact]
	public void Read_TX0011_WordOf64Characters_IsShownWhole()
	{
		// Arrange
		string source = At3(new string('x', 64) + " A `x`");

		// Act
		TemplateParseResult result = TextExtractTemplate.Parse(source);

		// Assert
		Assert.Equal("Unknown keyword '" + new string('x', 64) + "'.", Single(result, "TX0011").Message);
	}

	/// <summary>A cut never splits a surrogate pair: when the 64th character would be the first half of a pair, the cut is one character earlier (section 6.1).</summary>
	[Fact]
	public void Read_TX0003_CutThroughASurrogatePair_StopsOneCharacterEarlier()
	{
		// Arrange
		string token = "`" + new string('a', 62) + "\U0001F600`";
		string source = Lines("textextract " + token, "field OK `y`", "state S", "  match `{{OK}}`");

		// Act
		TemplateParseResult result = TextExtractTemplate.Parse(source);

		// Assert
		Assert.Equal(66, token.Length);
		Assert.Equal(
			"Format version '`" + new string('a', 62) + "...' is not supported; this engine reads versions 1 to 3.",
			Single(result, "TX0003").Message);
	}

	/// <summary>Template text that is long enough to be cut is bounded to 64 characters in every diagnostic that echoes it (section 6.1).</summary>
	[Fact]
	public void Read_DiagnosticsThatEchoTemplateText_NeverShowMoreThan64Characters()
	{
		// Arrange
		string longWord = new('q', 90);
		string source = Lines(
			"textextract " + new string('1', 90),
			"field OK `y`",
			"field A `x` " + longWord,
			"state S",
			"  match `{{OK}}{{" + longWord + "}}`",
			"  match `{{OK}}` then " + longWord);

		// Act
		TemplateParseResult result = TextExtractTemplate.Parse(source);

		// Assert
		Assert.Contains(result.Diagnostics, static diagnostic => diagnostic.Code == "TX0003");
		Assert.Contains(result.Diagnostics, static diagnostic => diagnostic.Code == "TX0105");
		Assert.Contains(result.Diagnostics, static diagnostic => diagnostic.Code == "TX0306");
		Assert.Contains(result.Diagnostics, static diagnostic => diagnostic.Code == "TX0213");
		foreach (Diagnostic diagnostic in result.Diagnostics)
		{
			Assert.DoesNotContain(new string('q', 65), diagnostic.Message, StringComparison.Ordinal);
			Assert.DoesNotContain(new string('1', 65), diagnostic.Message, StringComparison.Ordinal);
		}

		Assert.Contains(new string('q', 64), Single(result, "TX0105").Message, StringComparison.Ordinal);
		Assert.Contains(new string('q', 64), Single(result, "TX0213").Message, StringComparison.Ordinal);
		Assert.Contains(new string('q', 64), Single(result, "TX0306").Message, StringComparison.Ordinal);
		Assert.Contains(new string('1', 64), Single(result, "TX0003").Message, StringComparison.Ordinal);
	}

	/// <summary>A control character in echoed template text, a tab included, is shown as a question mark (section 6.1).</summary>
	[Fact]
	public void Read_TX0213_ControlCharacterInEchoedText_IsShownAsAQuestionMark()
	{
		// Arrange
		string source = Rule5("  match `{{OK}}` then `a\tb`");

		// Act
		TemplateParseResult result = TextExtractTemplate.Parse(source);

		// Assert
		Assert.Equal("Unknown action '`a?b`'; " + ACTIONS, Single(result, "TX0213").Message);
	}

	/// <summary>The messages do not depend on the current culture: numbers are written without grouping or native digits (section 4.6).</summary>
	[Fact]
	public void Read_Diagnostics_DoNotDependOnTheCurrentCulture()
	{
		// Arrange
		bool hasArabic = TryGetCulture("ar-SA", out CultureInfo? arabic);
		bool hasGerman = TryGetCulture("de-DE", out CultureInfo? german);
		if (!hasArabic || !hasGerman)
		{
			Assert.Skip("The cultures ar-SA and de-DE are not available on this platform.");
		}

		TemplateOptions options = Limited(TemplateLimits.Default with { MaxFields = 1 });
		string source = At3("field A `x`");
		CultureInfo previous = CultureInfo.CurrentCulture;
		try
		{
			// Act
			CultureInfo.CurrentCulture = arabic!;
			string inArabic = Single(TextExtractTemplate.Parse(source, options), "TX0110").Message;
			CultureInfo.CurrentCulture = german!;
			string inGerman = Single(TextExtractTemplate.Parse(source, options), "TX0110").Message;

			// Assert
			Assert.Equal("More than 1 fields are declared.", inArabic);
			Assert.Equal("More than 1 fields are declared.", inGerman);
		}
		finally
		{
			CultureInfo.CurrentCulture = previous;
		}
	}

	/// <summary>TX1003 gives the length of a line of a string; a reader is not read to the end of such a line, so the message says that it has more than the limit.</summary>
	[Fact]
	public void Extract_TX1003_Message_GivesTheLengthForAStringAndOnlyTheLimitForAReader()
	{
		// Arrange
		TextExtractTemplate template = TextExtractTemplate.ParseOrThrow("textextract 1\nfield L `.*`\nstate Start\n  match `{{L}}`\n");
		ExtractOptions options = ExtractOptions.Default with { Limits = ExtractLimits.Default with { MaxLineChars = 3 } };
		using StringReader reader = new("abcdefg\n");

		// Act
		ExtractResult fromString = template.Extract("abcdefg\n", options, TestContext.Current.CancellationToken);
		ExtractResult fromReader = template.Extract(reader, options, TestContext.Current.CancellationToken);

		// Assert
		Assert.Equal("Input line 1 has 7 characters; the limit is 3.", Assert.Single(fromString.Diagnostics).Message);
		Assert.Equal("Input line 1 has more than 3 characters; the limit is 3.", Assert.Single(fromReader.Diagnostics).Message);
	}

	private static string At3(string line)
	{
		return Lines("textextract 1", "field OK `y`", line, "state S", "  match `{{OK}}`");
	}

	private static string Rule5(string line)
	{
		return BASE_TEMPLATE + line + "\n";
	}

	private static TemplateLimits ParseLimits(string text)
	{
		TemplateLimits limits = TemplateLimits.Default;
		if (text.Length == 0)
		{
			return limits;
		}

		foreach (string assignment in text.Split(';'))
		{
			string[] parts = assignment.Split('=');
			int value = int.Parse(parts[1], CultureInfo.InvariantCulture);
			limits = parts[0] switch
			{
				nameof(TemplateLimits.MaxTemplateChars) => limits with { MaxTemplateChars = value },
				nameof(TemplateLimits.MaxFields) => limits with { MaxFields = value },
				nameof(TemplateLimits.MaxStates) => limits with { MaxStates = value },
				nameof(TemplateLimits.MaxRules) => limits with { MaxRules = value },
				nameof(TemplateLimits.MaxRulesPerState) => limits with { MaxRulesPerState = value },
				nameof(TemplateLimits.MaxPatternChars) => limits with { MaxPatternChars = value },
				nameof(TemplateLimits.MaxExpandedPatternChars) => limits with { MaxExpandedPatternChars = value },
				nameof(TemplateLimits.MaxNameChars) => limits with { MaxNameChars = value },
				_ => throw new ArgumentOutOfRangeException(nameof(text), text, "Unknown limit."),
			};
		}

		return limits;
	}
}
