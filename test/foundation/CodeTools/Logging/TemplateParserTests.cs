// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.CodeTools.Logging;

/// <summary>
/// Unit tests for <see cref="MessageTemplate"/>: parsing <c>{Name,alignment:format}</c> templates and writing them back.
/// </summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class TemplateParserTests
{
	#region Plain text

	/// <summary>
	/// Text without braces parses into a single literal segment.
	/// </summary>
	[Fact]
	public void TryParse_PlainText_ReturnsOneLiteralSegment()
	{
		// Arrange
		const string TEXT = "Nothing to substitute here.";

		// Act
		bool parsed = MessageTemplate.TryParse(TEXT, out MessageTemplate template, out string error);

		// Assert
		Assert.True(parsed);
		Assert.Equal(string.Empty, error);
		TemplateSegment segment = Assert.Single(template.Segments);
		Assert.Equal(TEXT, segment.Literal);
		Assert.Null(segment.Hole);
	}

	/// <summary>
	/// An empty message is valid and has no segments.
	/// </summary>
	[Fact]
	public void TryParse_EmptyMessage_ReturnsNoSegments()
	{
		// Arrange & Act
		bool parsed = MessageTemplate.TryParse(string.Empty, out MessageTemplate template, out string error);

		// Assert
		Assert.True(parsed);
		Assert.Equal(string.Empty, error);
		Assert.Empty(template.Segments);
		Assert.Equal(0, template.HoleCount);
		Assert.Equal(0, template.LiteralLength);
	}

	/// <summary>
	/// Text that is only white space is kept as it is.
	/// </summary>
	[Fact]
	public void TryParse_WhiteSpaceOnly_KeepsTheWhiteSpace()
	{
		// Arrange & Act
		MessageTemplate template = Parse("  \t ");

		// Assert
		Assert.Equal("  \t ", Assert.Single(template.Segments).Literal);
	}

	#endregion

	#region Holes

	/// <summary>
	/// A message that is one placeholder has no literal segments.
	/// </summary>
	[Fact]
	public void TryParse_OnlyAHole_ReturnsOneHoleSegment()
	{
		// Arrange & Act
		MessageTemplate template = Parse("{Name}");

		// Assert
		TemplateSegment segment = Assert.Single(template.Segments);
		Assert.Null(segment.Literal);
		Assert.Equal(new TemplateHole(string.Empty, "Name", null, null), segment.Hole);
	}

	/// <summary>
	/// Text before and after a placeholder becomes separate literal segments.
	/// </summary>
	[Fact]
	public void TryParse_TextAroundAHole_ReturnsLiteralHoleLiteral()
	{
		// Arrange
		List<TemplateSegment> expected =
		[
			new("Hello ", null),
			new(null, new TemplateHole(string.Empty, "Name", null, null)),
			new("!", null),
		];

		// Act
		MessageTemplate template = Parse("Hello {Name}!");

		// Assert
		Assert.Equal(expected, template.Segments.ToList());
	}

	/// <summary>
	/// Placeholders that touch each other produce no empty literal between them.
	/// </summary>
	[Fact]
	public void TryParse_AdjacentHoles_ReturnsNoEmptyLiteral()
	{
		// Arrange & Act
		MessageTemplate template = Parse("{First}{Second}");

		// Assert
		Assert.Equal(2, template.Segments.Length);
		Assert.All(template.Segments, segment => Assert.NotNull(segment.Hole));
		Assert.Equal(0, template.LiteralLength);
	}

	/// <summary>
	/// A placeholder that appears twice is kept twice, in the order it was written.
	/// </summary>
	[Fact]
	public void TryParse_RepeatedHoles_KeepsEveryOccurrenceInOrder()
	{
		// Arrange
		List<string> expected = ["B", "A", "B", "A", "C"];

		// Act
		MessageTemplate template = Parse("{B} {A} {B} {A} {C}");

		// Assert
		List<string> names = [.. template.Holes.Select(hole => hole.Name)];
		Assert.Equal(expected, names);
		Assert.Equal(5, template.HoleCount);
	}

	/// <summary>
	/// Placeholder names may contain digits, underscores and dots.
	/// </summary>
	[Theory]
	[InlineData("Order_Id")]
	[InlineData("Item2")]
	[InlineData("a.b.c")]
	[InlineData("ünï")]
	public void TryParse_UnusualButValidNames_AreAccepted(string name)
	{
		// Arrange & Act
		MessageTemplate template = Parse("{" + name + "}");

		// Assert
		Assert.Equal(name, Assert.Single(template.Holes).Name);
	}

	#endregion

	#region Alignment

	/// <summary>
	/// The alignment after the comma is read as a signed integer, white space around it ignored.
	/// </summary>
	[Theory]
	[InlineData("{A,5}", 5)]
	[InlineData("{A,-5}", -5)]
	[InlineData("{A,+5}", 5)]
	[InlineData("{A, 5}", 5)]
	[InlineData("{A,5 }", 5)]
	[InlineData("{A,  -12  }", -12)]
	[InlineData("{A,0}", 0)]
	public void TryParse_Alignment_IsReadAsAnInteger(string text, int expected)
	{
		// Arrange & Act
		MessageTemplate template = Parse(text);

		// Assert
		TemplateHole hole = Assert.Single(template.Holes);
		Assert.Equal("A", hole.Name);
		Assert.Equal(expected, hole.Alignment);
		Assert.Null(hole.Format);
	}

	/// <summary>
	/// A placeholder without a comma has no alignment.
	/// </summary>
	[Fact]
	public void TryParse_NoComma_HasNoAlignment()
	{
		// Arrange & Act
		MessageTemplate template = Parse("{A:N2}");

		// Assert
		Assert.Null(Assert.Single(template.Holes).Alignment);
	}

	#endregion

	#region Format

	/// <summary>
	/// Everything after the first colon is the format, including further colons.
	/// </summary>
	[Theory]
	[InlineData("{When:HH:mm}", "HH:mm")]
	[InlineData("{When:HH:mm:ss}", "HH:mm:ss")]
	[InlineData("{Amount:N2}", "N2")]
	[InlineData("{Amount:#,##0.00}", "#,##0.00")]
	[InlineData("{Amount:  N2}", "  N2")]
	[InlineData("{Value:N2,3}", "N2,3")]
	public void TryParse_Format_IsEverythingAfterTheFirstColon(string text, string expected)
	{
		// Arrange & Act
		MessageTemplate template = Parse(text);

		// Assert
		Assert.Equal(expected, Assert.Single(template.Holes).Format);
	}

	/// <summary>
	/// An empty format after the colon is treated as no format at all.
	/// </summary>
	[Fact]
	public void TryParse_EmptyFormat_IsTreatedAsNone()
	{
		// Arrange & Act
		MessageTemplate template = Parse("{A:}");

		// Assert
		Assert.Null(Assert.Single(template.Holes).Format);
	}

	/// <summary>
	/// Alignment and format may be combined.
	/// </summary>
	[Fact]
	public void TryParse_AlignmentAndFormat_AreBothRead()
	{
		// Arrange & Act
		MessageTemplate template = Parse("{Amount,-10:C2}");

		// Assert
		Assert.Equal(new TemplateHole(string.Empty, "Amount", -10, "C2"), Assert.Single(template.Holes));
	}

	#endregion

	#region Prefixes

	/// <summary>
	/// The <c>@</c> and <c>$</c> prefixes are split from the name.
	/// </summary>
	[Theory]
	[InlineData("{@Order}", "@", "Order")]
	[InlineData("{$Order}", "$", "Order")]
	[InlineData("{Order}", "", "Order")]
	public void TryParse_Prefix_IsSplitFromTheName(string text, string prefix, string name)
	{
		// Arrange & Act
		MessageTemplate template = Parse(text);

		// Assert
		TemplateHole hole = Assert.Single(template.Holes);
		Assert.Equal(prefix, hole.Prefix);
		Assert.Equal(name, hole.Name);
	}

	/// <summary>
	/// A prefix may come with an alignment and a format.
	/// </summary>
	[Fact]
	public void TryParse_PrefixWithAlignmentAndFormat_ReadsAll()
	{
		// Arrange & Act
		MessageTemplate template = Parse("{@Order,6:N0}");

		// Assert
		Assert.Equal(new TemplateHole("@", "Order", 6, "N0"), Assert.Single(template.Holes));
	}

	/// <summary>
	/// A prefix without a name is not a placeholder.
	/// </summary>
	[Theory]
	[InlineData("{@}")]
	[InlineData("{$}")]
	[InlineData("{@,5}")]
	public void TryParse_PrefixWithoutAName_Fails(string text)
	{
		// Arrange & Act
		bool parsed = MessageTemplate.TryParse(text, out _, out string error);

		// Assert
		Assert.False(parsed);
		Assert.Contains("no name", error, StringComparison.Ordinal);
	}

	#endregion

	#region Escapes

	/// <summary>
	/// Doubled braces are literal braces.
	/// </summary>
	[Fact]
	public void TryParse_EscapedBraces_BecomeLiteralText()
	{
		// Arrange & Act
		MessageTemplate template = Parse("{{not a hole}}");

		// Assert
		TemplateSegment segment = Assert.Single(template.Segments);
		Assert.Equal("{not a hole}", segment.Literal);
		Assert.Equal(0, template.HoleCount);
	}

	/// <summary>
	/// A placeholder between escaped braces is still a placeholder.
	/// </summary>
	[Fact]
	public void TryParse_HoleBetweenEscapedBraces_IsStillAHole()
	{
		// Arrange
		List<TemplateSegment> expected =
		[
			new("{", null),
			new(null, new TemplateHole(string.Empty, "Name", null, null)),
			new("}", null),
		];

		// Act
		MessageTemplate template = Parse("{{{Name}}}");

		// Assert
		Assert.Equal(expected, template.Segments.ToList());
	}

	/// <summary>
	/// An escape directly before a literal does not split the literal into two segments.
	/// </summary>
	[Fact]
	public void TryParse_EscapeInsideText_KeepsOneLiteral()
	{
		// Arrange & Act
		MessageTemplate template = Parse("a {{ b }} c");

		// Assert
		Assert.Equal("a { b } c", Assert.Single(template.Segments).Literal);
	}

	#endregion

	#region Malformed templates

	/// <summary>
	/// Each of these is malformed and is rejected with an explanation.
	/// </summary>
	[Theory]
	[InlineData("Hello {Name")]
	[InlineData("{")]
	[InlineData("Hello }")]
	[InlineData("}")]
	[InlineData("{}")]
	[InlineData("{ }")]
	[InlineData("{Na me}")]
	[InlineData("{Name,abc}")]
	[InlineData("{Name,}")]
	[InlineData("{Name,1.5}")]
	[InlineData("{Name,99999999999}")]
	[InlineData("{Na{me}")]
	[InlineData("{{}")]
	[InlineData("}{")]
	[InlineData("{Name}}")]
	public void TryParse_Malformed_ReturnsFalseWithAMessage(string text)
	{
		// Arrange & Act
		bool parsed = MessageTemplate.TryParse(text, out MessageTemplate template, out string error);

		// Assert
		Assert.False(parsed);
		Assert.False(string.IsNullOrWhiteSpace(error));
		Assert.Empty(template.Segments);
	}

	/// <summary>
	/// An opening brace that is never closed is reported with its position.
	/// </summary>
	[Fact]
	public void TryParse_UnclosedBrace_NamesThePosition()
	{
		// Arrange & Act
		bool parsed = MessageTemplate.TryParse("ab {Name", out _, out string error);

		// Assert
		Assert.False(parsed);
		Assert.Contains("position 3", error, StringComparison.Ordinal);
		Assert.Contains("never closed", error, StringComparison.Ordinal);
	}

	/// <summary>
	/// A closing brace without an opening one is reported with its position.
	/// </summary>
	[Fact]
	public void TryParse_StrayClosingBrace_NamesThePosition()
	{
		// Arrange & Act
		bool parsed = MessageTemplate.TryParse("ab } cd", out _, out string error);

		// Assert
		Assert.False(parsed);
		Assert.Contains("position 3", error, StringComparison.Ordinal);
		Assert.Contains("no matching", error, StringComparison.Ordinal);
	}

	/// <summary>
	/// A name with white space is rejected and quoted back.
	/// </summary>
	[Fact]
	public void TryParse_NameWithWhiteSpace_QuotesTheName()
	{
		// Arrange & Act
		bool parsed = MessageTemplate.TryParse("{First Name}", out _, out string error);

		// Assert
		Assert.False(parsed);
		Assert.Contains("'First Name'", error, StringComparison.Ordinal);
		Assert.Contains("white space", error, StringComparison.Ordinal);
	}

	/// <summary>
	/// A non-integer alignment is rejected and quoted back.
	/// </summary>
	[Fact]
	public void TryParse_NonIntegerAlignment_QuotesTheAlignment()
	{
		// Arrange & Act
		bool parsed = MessageTemplate.TryParse("{Name,wide}", out _, out string error);

		// Assert
		Assert.False(parsed);
		Assert.Contains("'wide'", error, StringComparison.Ordinal);
		Assert.Contains("not an integer", error, StringComparison.Ordinal);
	}

	/// <summary>
	/// A failed parse never leaves a partial template behind.
	/// </summary>
	[Fact]
	public void TryParse_Malformed_ReturnsAnEmptyTemplate()
	{
		// Arrange & Act
		bool parsed = MessageTemplate.TryParse("fine {Good} then {bad", out MessageTemplate template, out _);

		// Assert
		Assert.False(parsed);
		Assert.Equal(0, template.HoleCount);
		Assert.Equal(0, template.LiteralLength);
	}

	#endregion

	#region Counts

	/// <summary>
	/// The literal length counts the text after escapes are resolved and excludes the placeholders.
	/// </summary>
	[Fact]
	public void LiteralLength_CountsResolvedText()
	{
		// Arrange & Act
		MessageTemplate template = Parse("ab{X}cd{{");

		// Assert
		Assert.Equal(5, template.LiteralLength);
	}

	/// <summary>
	/// The hole count includes repeats.
	/// </summary>
	[Fact]
	public void HoleCount_IncludesRepeats()
	{
		// Arrange & Act
		MessageTemplate template = Parse("{A}{A}{B} x {A}");

		// Assert
		Assert.Equal(4, template.HoleCount);
	}

	#endregion

	#region ToOriginalFormat

	/// <summary>
	/// With an identity map, a well-formed template is written back unchanged.
	/// </summary>
	[Theory]
	[InlineData("Plain text")]
	[InlineData("Hello {Name}.")]
	[InlineData("{@Order,-5:N0} and {$Text} and {Plain}")]
	[InlineData("{{escaped}} and {Value:HH:mm}")]
	[InlineData("{A}{B}")]
	public void ToOriginalFormat_WithIdentityMap_RoundTrips(string text)
	{
		// Arrange
		MessageTemplate template = Parse(text);

		// Act
		string rendered = template.ToOriginalFormat(name => name);

		// Assert
		Assert.Equal(text, rendered);
	}

	/// <summary>
	/// Placeholder names are rewritten through the supplied map.
	/// </summary>
	[Fact]
	public void ToOriginalFormat_RewritesNamesThroughTheMap()
	{
		// Arrange
		MessageTemplate template = Parse("Gerät {devicetype} auf {HOST}");
		Dictionary<string, string> spellings = new(StringComparer.Ordinal)
		{
			["devicetype"] = "DeviceType",
			["HOST"] = "Host",
		};

		// Act
		string rendered = template.ToOriginalFormat(name => spellings[name]);

		// Assert
		Assert.Equal("Gerät {DeviceType} auf {Host}", rendered);
	}

	/// <summary>
	/// The prefix, alignment and format survive the rewrite of the name.
	/// </summary>
	[Fact]
	public void ToOriginalFormat_KeepsPrefixAlignmentAndFormat()
	{
		// Arrange
		MessageTemplate template = Parse("{@devicetype,-8:HH:mm}");

		// Act
		string rendered = template.ToOriginalFormat(name => name.ToUpperInvariant());

		// Assert
		Assert.Equal("{@DEVICETYPE,-8:HH:mm}", rendered);
	}

	/// <summary>
	/// The map receives the name without its prefix.
	/// </summary>
	[Fact]
	public void ToOriginalFormat_PassesTheNameWithoutThePrefixToTheMap()
	{
		// Arrange
		MessageTemplate template = Parse("{@Order} {$Text} {Plain}");
		List<string> expected = ["Order", "Text", "Plain"];
		List<string> seen = [];

		// Act
		_ = template.ToOriginalFormat(name =>
		{
			seen.Add(name);

			return name;
		});

		// Assert
		Assert.Equal(expected, seen);
	}

	/// <summary>
	/// Braces in the literal text are escaped again.
	/// </summary>
	[Fact]
	public void ToOriginalFormat_ReEscapesBracesInLiterals()
	{
		// Arrange
		MessageTemplate template = Parse("a {{ b }} {X} {{c}}");

		// Act
		string rendered = template.ToOriginalFormat(name => name);

		// Assert
		Assert.Equal("a {{ b }} {X} {{c}}", rendered);
	}

	/// <summary>
	/// An empty format is not written back.
	/// </summary>
	[Fact]
	public void ToOriginalFormat_DropsAnEmptyFormat()
	{
		// Arrange
		MessageTemplate template = Parse("{A:} {B,3:}");

		// Act
		string rendered = template.ToOriginalFormat(name => name);

		// Assert
		Assert.Equal("{A} {B,3}", rendered);
	}

	/// <summary>
	/// A positive alignment written with a sign is written back without it.
	/// </summary>
	[Fact]
	public void ToOriginalFormat_NormalizesTheAlignment()
	{
		// Arrange
		MessageTemplate template = Parse("{A, +7 }");

		// Act
		string rendered = template.ToOriginalFormat(name => name);

		// Assert
		Assert.Equal("{A,7}", rendered);
	}

	/// <summary>
	/// An empty template renders as an empty string.
	/// </summary>
	[Fact]
	public void ToOriginalFormat_OfAnEmptyTemplate_IsEmpty()
	{
		// Arrange
		MessageTemplate template = Parse(string.Empty);

		// Act
		string rendered = template.ToOriginalFormat(name => name);

		// Assert
		Assert.Equal(string.Empty, rendered);
	}

	#endregion

	#region Equality

	/// <summary>
	/// Two parses of the same text are equal by value, which is what lets the incremental pipeline cache them.
	/// </summary>
	[Fact]
	public void TryParse_SameText_ProducesEqualTemplates()
	{
		// Arrange & Act
		MessageTemplate first = Parse("Hello {Name,5:N0} {{x}}");
		MessageTemplate second = Parse("Hello {Name,5:N0} {{x}}");

		// Assert
		Assert.Equal(first, second);
		Assert.Equal(first.GetHashCode(), second.GetHashCode());
	}

	/// <summary>
	/// Different text produces different templates.
	/// </summary>
	[Fact]
	public void TryParse_DifferentFormat_ProducesDifferentTemplates()
	{
		// Arrange & Act
		MessageTemplate first = Parse("{A:N0}");
		MessageTemplate second = Parse("{A:N2}");

		// Assert
		Assert.NotEqual(first, second);
	}

	#endregion

	private static MessageTemplate Parse(string text)
	{
		bool parsed = MessageTemplate.TryParse(text, out MessageTemplate template, out string error);
		Assert.True(parsed, error);

		return template;
	}
}
