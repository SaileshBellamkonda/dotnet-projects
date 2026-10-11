// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Text.RegularExpressions;
using static GoldBull.TextExtract.Support.ExtractionSupport;

namespace GoldBull.TextExtract.Linting;

/// <summary>
/// Tests of the small model of a pattern that the backtracking check reads: the shape it gives to each construct, the sets of characters
/// it computes, the constructs it refuses, and its bounds.
/// </summary>
/// <remarks>
/// The shape is written with <c>c</c> for a character that is consumed, <c>0</c> for an element that consumes nothing, <c>(...)</c> for
/// a group, <c>&lt;...&gt;</c> for an atomic group and <c>|</c> between alternatives; a repetition follows an element as <c>{min,max}</c>
/// with <c>*</c> for no greatest number, and an element that occurs once has none.
/// </remarks>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class PatternParserTests
{
	/// <summary>Patterns, and the shape that the parser gives them.</summary>
	public static TheoryData<string, string> Shapes => new()
	{
		{ "a", "c" },
		{ "ab", "cc" },
		{ "a|b", "c|c" },
		{ "a|", "c|" },
		{ "|a", "|c" },
		{ "()", "()" },
		{ "(|a)", "(|c)" },
		{ "a+b*c?", "c{1,*}c{0,*}c{0,1}" },
		{ "a{3}", "c{3,3}" },
		{ "a{2,}", "c{2,*}" },
		{ "a{2,5}", "c{2,5}" },
		{ "a{0}", "0{0,0}" },
		{ "a{0,0}b", "0{0,0}c" },
		{ "a{99999999999}", "c{100000,100000}" },
		{ "a{,5}", "ccccc" },
		{ "a{", "cc" },
		{ "a{2", "ccc" },
		{ "a{2,x}", "cccccc" },
		{ "a{2,5", "ccccc" },
		{ "{1}", "ccc" },
		{ "a*?", "c{0,*}" },
		{ "a+?b", "c{1,*}c" },
		{ "a??", "c{0,1}" },
		{ "a{2,3}?", "c{2,3}" },
		{ "(ab)", "(cc)" },
		{ "(?:ab)+", "(cc){1,*}" },
		{ "(?<n>a)", "(c)" },
		{ "(?<a-b>a)", "(c)" },
		{ "(?'n'a)", "(c)" },
		{ "(?=a)b", "0c" },
		{ "(?!a)", "0" },
		{ "(?<=a)b", "0c" },
		{ "(?<!a)", "0" },
		{ "(?>ab)", "<cc>" },
		{ "(?>a+)+", "<c{1,*}>{1,*}" },
		{ "(?#note)a", "0c" },
		{ "(?i)a", "0c" },
		{ "(?i-s)a", "0c" },
		{ "(?i:a)", "(c)" },
		{ "(?-i:a)b", "(c)c" },
		{ "^a$", "0c0" },
		{ @"\bword\B", "0cccc0" },
		{ @"\Aa\z\Z\G", "0c000" },
		{ @"\d\D\w\W\s\S.", "ccccccc" },
		{ @"\.\n\r\t\f\v\a\e\_\-", "cccccccccc" },
		{ @"\x41A\0\012", "cccc" },
		{ @"[abc][^a][a-z][]a][a-][-a][\d-z][\w.-]", "cccccccc" },
		{ @"[\b\n\x41A\0]", "c" },
		{ @"[a\-z]", "c" },
		{ "[[]", "c" },
		{ Char(0xE9) + Char(0x663) + Char(0x20AC), "ccc" },
	};

	/// <summary>Patterns that the parser refuses, so that the check keeps silent.</summary>
	public static TheoryData<string> Refused => new()
	{
		"a)",
		"(a",
		"(",
		"(?",
		"(?i",
		"(?imnsx)a",
		"(?x:a)",
		"(?(a)b)",
		"(?(?=a)a|b)",
		"(?P<n>a)",
		"(?<n",
		"(?<n-",
		"(?'n",
		"(?#abc",
		"*a",
		"+",
		"?",
		"a|*",
		@"\",
		@"(a)\1",
		@"\k<n>",
		@"\p{L}",
		@"\P{L}",
		@"\cA",
		@"\x4",
		@"\xZZ",
		@"\u00",
		@"\u00G0",
		"[a",
		"[",
		"[^",
		"[a-z-[aeiou]]",
		@"[a-\d]",
		@"[\p{L}]",
		@"[\1]",
		@"[\k]",
		@"[a\",
	};

	/// <summary>Patterns, and the set of characters of their one element.</summary>
	public static TheoryData<string, ulong, ulong, ulong> Sets => new()
	{
		{ "a", 0, 1UL << ('a' - 64), 0 },
		{ "-", 1UL << '-', 0, 0 },
		{ @"\n", 1UL << '\n', 0, 0 },
		{ @"\x41", 0, 1UL << ('A' - 64), 0 },
		{ Char(0xE9), 0, 0, 1UL << 9 },
		{ Char(0xEB), 0, 0, 1UL << 11 },
		{ Char(0x663), 0, 0, 1UL << (16 + 3) },
		{ Char(0xA0), 0, 0, 1UL << 32 },
		{ Char(0x20AC), 0, 0, 1UL << (48 + 12) },
		{ Range(0xC0, 0xFF), 0, 0, LETTER_BUCKETS },
		{ Range(0x660, 0x669), 0, 0, DIGIT_BUCKETS },
		{ Range(0x2000, 0x20FF), 0, 0, SYMBOL_BUCKETS },
		{ Range(0x0, 0xFFFF), ulong.MaxValue, ulong.MaxValue, ulong.MaxValue },
		{ "[b-a]", 0, 0, 0 },
		{ "[^\\s\\S]", 0, 0, 0 },
		{ "[\\s\\S]", ulong.MaxValue, ulong.MaxValue, ulong.MaxValue },
		{ "[^a-z]", ulong.MaxValue, ulong.MaxValue & ~(0x3FFFFFFUL << ('a' - 64)), ulong.MaxValue },
		{ @"\d", 0x3FFUL << '0', 0, DIGIT_BUCKETS },
		{ @"\W", ~(0x3FFUL << '0'), ~(0x3FFFFFFUL << ('A' - 64) | 0x3FFFFFFUL << ('a' - 64) | 1UL << ('_' - 64)), SPACE_BUCKETS | SYMBOL_BUCKETS },
	};

	/// <summary>Patterns of one element read with the option that ignores case, and the set of their last element.</summary>
	public static TheoryData<string, ulong, ulong, ulong> IgnoredCaseSets => new()
	{
		{ "(?i)a", 0, (1UL << ('a' - 64)) | (1UL << ('A' - 64)), 0 },
		{ @"(?i)\x41", 0, (1UL << ('a' - 64)) | (1UL << ('A' - 64)), 0 },
		{ "(?i)5", 1UL << '5', 0, 0 },
		{ "(?i)[a-c]", 0, 0x7UL << ('a' - 64) | 0x7UL << ('A' - 64), 0 },
		{ "(?i)[^a]", ulong.MaxValue, ulong.MaxValue & ~((1UL << ('a' - 64)) | (1UL << ('A' - 64))), ulong.MaxValue },
		{ "(?i)[A\\d]", 0x3FFUL << '0', (1UL << ('a' - 64)) | (1UL << ('A' - 64)), DIGIT_BUCKETS },
		{ "(?i)" + Char(0xE9), 0, 0, 1UL << 9 },
		{ "(?i)" + Char(0xC9), 0, 0, 1UL << 9 },
		{ "(?i)(?-i)a", 0, 1UL << ('a' - 64), 0 },
		{ "(?-i)a", 0, 1UL << ('a' - 64), 0 },
		{ "(?i-s)a", 0, (1UL << ('a' - 64)) | (1UL << ('A' - 64)), 0 },
		{ "(?s-i)a", 0, 1UL << ('a' - 64), 0 },
		{ "(?i)(?s)a", 0, (1UL << ('a' - 64)) | (1UL << ('A' - 64)), 0 },
		{ "(?:(?i)b)a", 0, 1UL << ('a' - 64), 0 },
		{ "(?i:b)a", 0, 1UL << ('a' - 64), 0 },
		{ "(?i)(?:(?-i)b)a", 0, (1UL << ('a' - 64)) | (1UL << ('A' - 64)), 0 },
		{ "(?:(?i)b|a)", 0, (1UL << ('a' - 64)) | (1UL << ('A' - 64)), 0 },
	};

	/// <summary>The shape of each construct is the one that the check relies on.</summary>
	/// <param name="pattern">The pattern.</param>
	/// <param name="shape">The expected shape.</param>
	[Theory]
	[MemberData(nameof(Shapes))]
	public void TryParse_Pattern_GivesTheExpectedShape(string pattern, string shape)
	{
		// Arrange & Act
		PatternAlternation? parsed = PatternParser.TryParse(pattern);

		// Assert
		Assert.NotNull(parsed);
		Assert.Equal(shape, Render(parsed));
	}

	/// <summary>A construct that the model does not cover, or a pattern that is not well formed, gives no model.</summary>
	/// <param name="pattern">The pattern.</param>
	[Theory]
	[MemberData(nameof(Refused))]
	public void TryParse_PatternTheModelDoesNotCover_ReturnsNull(string pattern)
	{
		// Arrange & Act & Assert
		Assert.Null(PatternParser.TryParse(pattern));
	}

	/// <summary>The characters of an element are computed as the engine reads them.</summary>
	/// <param name="pattern">The pattern of one element.</param>
	/// <param name="low">The expected characters U+0000 to U+003F.</param>
	/// <param name="high">The expected characters U+0040 to U+007F.</param>
	/// <param name="extra">The expected probes above ASCII.</param>
	[Theory]
	[MemberData(nameof(Sets))]
	public void TryParse_OneElement_GivesTheExpectedSet(string pattern, ulong low, ulong high, ulong extra)
	{
		// Arrange & Act
		PatternAlternation? parsed = PatternParser.TryParse(pattern);

		// Assert
		Assert.NotNull(parsed);
		PatternItem item = Assert.Single(Assert.Single(parsed.Alternatives).Items);
		Assert.Equal(new CharacterSet(low, high, extra), item.Set);
	}

	/// <summary>The option that ignores case adds the other case of each letter from where it is written to the end of its group, or inside the group that carries it.</summary>
	/// <param name="pattern">The pattern, whose last element that consumes is examined.</param>
	/// <param name="low">The expected characters U+0000 to U+003F.</param>
	/// <param name="high">The expected characters U+0040 to U+007F.</param>
	/// <param name="extra">The expected characters above ASCII.</param>
	[Theory]
	[MemberData(nameof(IgnoredCaseSets))]
	public void TryParse_OptionThatIgnoresCase_GivesTheExpectedSetOfTheLastElement(string pattern, ulong low, ulong high, ulong extra)
	{
		// Arrange & Act
		PatternAlternation? parsed = PatternParser.TryParse(pattern);

		// Assert
		Assert.NotNull(parsed);
		PatternItem last = Assert.Single(parsed.Alternatives).Items[^1];
		while (last.Group is not null)
		{
			last = last.Group.Alternatives[^1].Items[^1];
		}

		Assert.Equal(new CharacterSet(low, high, extra), last.Set);
	}

	/// <summary>The model reads the scope of the option that ignores case as the regular-expression engine does: to the end of the group, past a vertical bar, and not beyond a group.</summary>
	/// <param name="pattern">The pattern, whose last element that consumes is examined.</param>
	/// <param name="text">A text that ends with <c>A</c>, which the pattern matches as a whole only when its last element ignores case.</param>
	[Theory]
	[InlineData("(?:(?i)b|a)", "A")]
	[InlineData("(?:(?i)b)a", "bA")]
	[InlineData("(?i)(?:(?-i)b)a", "bA")]
	[InlineData("(?i:b)a", "bA")]
	public void TryParse_ScopeOfTheOptionThatIgnoresCase_AgreesWithTheEngine(string pattern, string text)
	{
		// Arrange
		bool engine = Regex.IsMatch(text, "^(?:" + pattern + ")$", RegexOptions.None, TimeSpan.FromSeconds(1));

		// Act
		PatternAlternation? parsed = PatternParser.TryParse(pattern);

		// Assert
		Assert.NotNull(parsed);
		PatternItem last = Assert.Single(parsed.Alternatives).Items[^1];
		while (last.Group is not null)
		{
			last = last.Group.Alternatives[^1].Items[^1];
		}

		Assert.Equal(engine, last.Set.Intersects(CharacterSet.Of('A')));
	}

	/// <summary>A group tells the characters that can start it and whether it can be empty.</summary>
	[Fact]
	public void TryParse_Groups_TellTheirFirstCharactersAndNullability()
	{
		// Arrange & Act
		PatternAlternation? parsed = PatternParser.TryParse(@"(\d+|x?)(y)");

		// Assert
		Assert.NotNull(parsed);
		PatternItem[] items = Assert.Single(parsed.Alternatives).Items;
		Assert.Equal(CharacterSet.Digit.Union(CharacterSet.Of('x')), items[0].First);
		Assert.True(items[0].IsNullable);
		Assert.Equal(CharacterSet.Of('y'), items[1].First);
		Assert.False(items[1].IsNullable);
		Assert.Equal(CharacterSet.Digit.Union(CharacterSet.Of('x')).Union(CharacterSet.Of('y')), parsed.First);
		Assert.False(parsed.IsNullable);
	}

	/// <summary>A pattern at the greatest nesting depth is read, and one level more is not.</summary>
	[Fact]
	public void TryParse_NestingAtAndOverTheDepthBound_IsReadThenRefused()
	{
		// Arrange
		string atBound = new string('(', PatternParser.MAX_DEPTH) + "a" + new string(')', PatternParser.MAX_DEPTH);
		string overBound = new string('(', PatternParser.MAX_DEPTH + 1) + "a" + new string(')', PatternParser.MAX_DEPTH + 1);

		// Act
		PatternAlternation? read = PatternParser.TryParse(atBound);
		PatternAlternation? refused = PatternParser.TryParse(overBound);

		// Assert
		Assert.NotNull(read);
		Assert.Null(refused);
	}

	/// <summary>A pattern with the greatest number of elements is read, and one element more is not.</summary>
	[Fact]
	public void TryParse_ElementsAtAndOverTheBound_AreReadThenRefused()
	{
		// Arrange
		string atBound = new('a', PatternParser.MAX_ITEMS);
		string overBound = new('a', PatternParser.MAX_ITEMS + 1);

		// Act
		PatternAlternation? read = PatternParser.TryParse(atBound);
		PatternAlternation? refused = PatternParser.TryParse(overBound);

		// Assert
		Assert.NotNull(read);
		Assert.Null(refused);
	}

	/// <summary>A missing pattern is an argument error.</summary>
	[Fact]
	public void TryParse_NullPattern_ThrowsArgumentNullException()
	{
		// Arrange & Act & Assert
		Assert.Throws<ArgumentNullException>("pattern", () => PatternParser.TryParse(null!));
	}

	private const ulong LETTER_BUCKETS = 0xFFFFUL;
	private const ulong DIGIT_BUCKETS = LETTER_BUCKETS << 16;
	private const ulong SPACE_BUCKETS = LETTER_BUCKETS << 32;
	private const ulong SYMBOL_BUCKETS = LETTER_BUCKETS << 48;

	private static string Char(int code) => ((char)code).ToString();

	private static string Range(int first, int last) => "[" + Char(first) + "-" + Char(last) + "]";

	private static string Render(PatternAlternation alternation)
	{
		return string.Join('|', alternation.Alternatives.Select(static sequence => string.Concat(sequence.Items.Select(RenderItem))));
	}

	private static string RenderItem(PatternItem item)
	{
		string body;
		if (item.IsZeroWidth)
		{
			body = "0";
		}
		else if (item.Group is null)
		{
			body = "c";
		}
		else
		{
			body = item.IsOpaque ? "<" + Render(item.Group) + ">" : "(" + Render(item.Group) + ")";
		}

		string repetition = item is { Min: 1, Max: 1 } ? string.Empty : "{" + Inv(item.Min) + "," + (item.IsUnbounded ? "*" : Inv(item.Max)) + "}";
		return body + repetition;
	}
}
