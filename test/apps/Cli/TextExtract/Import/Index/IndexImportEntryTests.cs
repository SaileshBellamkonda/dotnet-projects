// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using static GoldBull.Apps.Cli.TextExtract.Import.Index.IndexImportSupport;
using static GoldBull.Apps.Cli.TextExtract.Harness.DiagnosticFormat;

namespace GoldBull.Apps.Cli.TextExtract.Import.Index;

/// <summary>
/// Tests of the conversion of one entry line (section 3.5 of docs/dev/textextract/converter-spec.md): the four fields and their trimming, the template names and template
/// sets, the hostname column, the expansion of the command completion groups and the translation of the two patterns.
/// </summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class IndexImportEntryTests
{
	private static string IndexText(string entryLine)
	{
		return HEADER_LINE + "\n" + entryLine + "\n";
	}

	private static string CatalogText(string entryLine)
	{
		return "catalog 1\n\n" + entryLine + "\n";
	}

	/// <summary>Template fields and the <c>uses</c> list they become: the suffix is removed from every element, the order is kept.</summary>
	public static TheoryData<string, string> TemplateFields => new()
	{
		{ "a.textfsm", "a" },
		{ "a", "a" },
		{ "a.b.textfsm", "a.b" },
		{ "_a-b.c9.textfsm", "_a-b.c9" },
		{ "9a.textfsm", "9a" },
		{ "a:b:c", "a, b, c" },
		{ "a.textfsm:b.textfsm:c.textfsm", "a, b, c" },
		{ "a.textfsm:b:c.textfsm", "a, b, c" },
		{ "c.textfsm:a.textfsm:b.textfsm", "c, a, b" },
		{ "x.textfsm:x.textfsm", "x, x" },
	};

	/// <summary>Template fields that hold a name outside the template-name syntax (section 8.7).</summary>
	public static TheoryData<string> InvalidTemplateFields => new()
	{
		".textfsm",
		"-x.textfsm",
		".hidden.textfsm",
		"a/b.textfsm",
		"a b.textfsm",
		"a:.textfsm",
		":a.textfsm",
		"a::b.textfsm",
		"caf\u00E9.textfsm",
		"a$b.textfsm",
	};

	/// <summary>Entry lines with fewer than four non-empty fields.</summary>
	public static TheoryData<string> MalformedEntries => new()
	{
		"x.textfsm, .*, p",
		"x.textfsm, .*, p, ",
		"x.textfsm, , p, c",
		", .*, p, c",
		"x.textfsm",
		"x.textfsm,,,",
		"just text",
	};

	/// <summary>Hostname columns other than the two match-all patterns.</summary>
	public static TheoryData<string> UnsupportedHostnames => new()
	{
		".+",
		".*$",
		"^.*",
		"core-.*",
		"host",
		".*.*",
		"(.*)",
	};

	/// <summary>Completion groups: the command as written and the pattern it becomes.</summary>
	public static TheoryData<string, string> Completions => new()
	{
		{ "dump[[ing]] fl[[ash]]", "dump(i(n(g)?)?)? fl(a(s(h)?)?)?" },
		{ "a[[b]]", "a(b)?" },
		{ "s[[h]]ow", "s(h)?ow" },
		{ "[[sh]]ow", "(s(h)?)?ow" },
		{ "x[[a.b]]", "x(a(.(b)?)?)?" },
		{ "(sh[[ow]]|dis[[play]])", "(sh(o(w)?)?|dis(p(l(a(y)?)?)?)?)" },
		{ "a[[b]][[c]]", "a(b)?(c)?" },
		{ "a[[b]]c[[d]]e[[f]]g[[h]]i[[j]]k[[l]]m[[n]]", "a(b)?c(d)?e(f)?g(h)?i(j)?k(l)?m(n)?" },
		{ "x[[a\U0001F600b]]", "x(a(\U0001F600(b)?)?)?" },
		{ "x[[\U0001F600]]", "x(\U0001F600)?" },
	};

	/// <summary>Command fields with a completion group that is empty, nested or unbalanced.</summary>
	public static TheoryData<string> InvalidCompletions => new()
	{
		"sh[[ow",
		"sh[[]]",
		"sh]]ow",
		"sh[[o[[w]]]]",
		"sh[[o]]w]]",
		"[[",
		"]]",
		"[[[[a]]]]",
	};

	/// <summary>Platform and command patterns that pass through unchanged.</summary>
	public static TheoryData<string, string> UnchangedPatterns => new()
	{
		{ "cisco_ios", "show version" },
		{ "(hp|aruba)_procurve", "show arp$" },
		{ ".*vyos.*", "show ip route" },
		{ "cisco_(asa|ftd)", "show \\S+ \\d+" },
		{ "p", "sh(ow)? [a-z0-9_]+" },
		{ "p", "a|b" },
		{ "p", "show (?:ip|ipv6) (?=route)" },
		{ "p", "show \\d{1,3}\\.\\d{2,}" },
		{ "p", "show [^\\s]+? x*" },
	};

	/// <summary>Constructs of section 3.4 of docs/dev/textextract/converter-spec.md that have no spelling in the engine, in the command pattern.</summary>
	public static TheoryData<string> UntranslatableCommands => new()
	{
		"show (?P<v>x)",
		"show (?P=v)",
		"show (x) \\1",
		"show \\9",
		"show a\\Zb",
		"show \\U",
		"show \\N",
		"show (?i)x",
		"show (?i:x)",
		"show (?-i:x)",
		"show (?>x)",
		"show (?(1)a|b)",
		"show a*+",
		"show a++",
		"show a?+",
		"show a{1,2}+",
	};

	/// <summary>Constructs of section 3.4 of docs/dev/textextract/converter-spec.md that have no spelling in the engine, in the platform pattern (no comma can be written there).</summary>
	public static TheoryData<string> UntranslatablePlatforms => new()
	{
		"(?P<v>x)",
		"(x)\\1",
		"a\\Zb",
		"(?i)x",
		"(?>x)",
		"a++",
	};

	/// <summary>Blanks at both ends of every field are removed, tabs included; blanks inside the command stay.</summary>
	[Fact]
	public void Convert_BlanksAroundTheFields_AreTrimmed()
	{
		// Arrange
		string legacy = IndexText("  \tx.textfsm \t,\t .* ,  p  ,   show  version \t");

		// Act
		ImportResult result = ConvertIndex(legacy);

		// Assert
		AssertConverted(result, CatalogText("entry `p` `show  version` uses x"));
	}

	/// <summary>The template field becomes the <c>uses</c> list: the suffix is removed from every element and the order is kept.</summary>
	/// <param name="field">The template field.</param>
	/// <param name="uses">The expected names.</param>
	[Theory]
	[MemberData(nameof(TemplateFields))]
	public void Convert_TemplateField_BecomesTheUsesList(string field, string uses)
	{
		// Arrange
		ArgumentNullException.ThrowIfNull(field);
		ArgumentNullException.ThrowIfNull(uses);
		string legacy = IndexText(field + ", .*, p, c");

		// Act
		ImportResult result = ConvertIndex(legacy);

		// Assert
		AssertConverted(result, CatalogText("entry `p` `c` uses " + uses));
	}

	/// <summary>A name of exactly 128 characters is valid.</summary>
	[Fact]
	public void Convert_TemplateNameOf128Characters_IsAccepted()
	{
		// Arrange
		string name = new('n', 128);
		string legacy = IndexText(name + ".textfsm, .*, p, c");

		// Act
		ImportResult result = ConvertIndex(legacy);

		// Assert
		AssertConverted(result, CatalogText("entry `p` `c` uses " + name));
	}

	/// <summary>A name outside the template-name syntax is TX3104.</summary>
	/// <param name="field">The template field.</param>
	[Theory]
	[MemberData(nameof(InvalidTemplateFields))]
	public void Convert_InvalidTemplateName_FailsWithTX3104(string field)
	{
		// Arrange
		ArgumentNullException.ThrowIfNull(field);
		string legacy = IndexText(field + ", .*, p, c");

		// Act
		ImportResult result = ConvertIndex(legacy);

		// Assert
		AssertRejected(result, "TX3104 2:1");
	}

	/// <summary>An invalid element of a template set is TX3104 for the line, once.</summary>
	[Fact]
	public void Convert_OneInvalidNameInASet_FailsWithOneTX3104()
	{
		// Arrange
		string legacy = IndexText("a.textfsm:b c.textfsm:d.textfsm, .*, p, c");

		// Act
		ImportResult result = ConvertIndex(legacy);

		// Assert
		AssertRejected(result, "TX3104 2:1");
	}

	/// <summary>
	/// The elements of a <c>:</c> list are cut at the colons and not trimmed (section 3.5 of docs/dev/textextract/converter-spec.md): a blank beside a colon belongs to the name and
	/// makes it invalid, and the message quotes the name with the blank, <c>.textfsm</c> included because the element does not end with it.
	/// </summary>
	[Fact]
	public void Convert_BlanksBesideTheColonOfATemplateSet_BelongToTheNameAndFailWithTX3104()
	{
		// Arrange
		string legacy = IndexText("x.textfsm : y.textfsm, .*, p, c");

		// Act
		ImportResult result = ConvertIndex(legacy);

		// Assert
		AssertRejected(result, "TX3104 2:1");
		Assert.Equal("'x.textfsm ' is not a valid template name.", Assert.Single(result.Diagnostics).Message);
	}

	/// <summary>An entry with fewer than four non-empty fields is TX3102.</summary>
	/// <param name="entry">The entry line.</param>
	[Theory]
	[MemberData(nameof(MalformedEntries))]
	public void Convert_EntryWithFewerThanFourNonEmptyFields_FailsWithTX3102(string entry)
	{
		// Arrange
		ArgumentNullException.ThrowIfNull(entry);
		string legacy = IndexText(entry);

		// Act
		ImportResult result = ConvertIndex(legacy);

		// Assert
		AssertRejected(result, "TX3102 2:1");
	}

	/// <summary>Both match-all hostname columns are accepted and leave no trace in the catalog.</summary>
	/// <param name="hostname">The hostname column.</param>
	[Theory]
	[InlineData(".*")]
	[InlineData(".*^")]
	[InlineData("  .*  ")]
	[InlineData("\t.*^\t")]
	public void Convert_MatchAllHostname_IsDropped(string hostname)
	{
		// Arrange
		string legacy = IndexText("x.textfsm," + hostname + ",p,c");

		// Act
		ImportResult result = ConvertIndex(legacy);

		// Assert
		AssertConverted(result, CatalogText("entry `p` `c` uses x"));
	}

	/// <summary>Any other hostname column is TX3103.</summary>
	/// <param name="hostname">The hostname column.</param>
	[Theory]
	[MemberData(nameof(UnsupportedHostnames))]
	public void Convert_HostnameThatIsNotMatchAll_FailsWithTX3103(string hostname)
	{
		// Arrange
		ArgumentNullException.ThrowIfNull(hostname);
		string legacy = IndexText("x.textfsm, " + hostname + ", p, c");

		// Act
		ImportResult result = ConvertIndex(legacy);

		// Assert
		AssertRejected(result, "TX3103 2:1");
	}

	/// <summary>Only the first three commas separate fields: a command may contain commas.</summary>
	[Fact]
	public void Convert_CommandWithCommas_KeepsThemAndIsOneField()
	{
		// Arrange
		string legacy = IndexText("x.textfsm, .*, p, show a, b,c");

		// Act
		ImportResult result = ConvertIndex(legacy);

		// Assert
		AssertConverted(result, CatalogText("entry `p` `show a, b,c` uses x"));
	}

	/// <summary>The completion groups of a command are expanded to nested optional groups, the text taken literally.</summary>
	/// <param name="command">The command as written in the legacy index.</param>
	/// <param name="pattern">The pattern it becomes.</param>
	[Theory]
	[MemberData(nameof(Completions))]
	public void Convert_CompletionGroups_AreExpandedToNestedOptionalGroups(string command, string pattern)
	{
		// Arrange
		ArgumentNullException.ThrowIfNull(command);
		ArgumentNullException.ThrowIfNull(pattern);
		string legacy = IndexText("x.textfsm, .*, p, " + command);

		// Act
		ImportResult result = ConvertIndex(legacy);

		// Assert
		AssertConverted(result, CatalogText("entry `p` `" + pattern + "` uses x"));
	}

	/// <summary>A group longer than the stack buffer of the expander is expanded to the same nesting.</summary>
	[Fact]
	public void Convert_LongCompletionGroup_IsExpandedToTheSameNesting()
	{
		// Arrange
		const int LENGTH = 300;
		string legacy = IndexText("x.textfsm, .*, p, a[[" + new string('b', LENGTH) + "]]");
		string pattern = "a" + string.Concat(Enumerable.Repeat("(b", LENGTH)) + string.Concat(Enumerable.Repeat(")?", LENGTH));

		// Act
		ImportResult result = ConvertIndex(legacy);

		// Assert
		AssertConverted(result, CatalogText("entry `p` `" + pattern + "` uses x"));
	}

	/// <summary>An expanded command matches every left-to-right prefix of the bracketed text, and only those.</summary>
	[Fact]
	public void Convert_ExpandedCommand_MatchesEveryPrefixOfTheCompletion()
	{
		// Arrange
		string legacy = IndexText("x.textfsm, .*, p, dump[[ing]] fl[[ash]]");

		// Act
		ImportResult result = ConvertIndex(legacy);

		// Assert
		Assert.True(result.Succeeded, Describe(result.Diagnostics));
		CatalogEntry entry = Assert.Single(TemplateCatalog.Parse(result.Text!).Catalog!.Entries);
		Assert.True(entry.IsMatch("p", "dump fl"));
		Assert.True(entry.IsMatch("p", "dumpi fla"));
		Assert.True(entry.IsMatch("p", "dumping flash"));
		Assert.True(entry.IsMatch("p", "dumping flash brief"));
		Assert.False(entry.IsMatch("p", "dump"));
		Assert.False(entry.IsMatch("p", "dum fl"));
		Assert.False(entry.IsMatch("p", "dumpng fl"));
		Assert.False(entry.IsMatch("q", "dump fl"));
	}

	/// <summary>A group that is empty, nested or unbalanced is TX3105.</summary>
	/// <param name="command">The command field.</param>
	[Theory]
	[MemberData(nameof(InvalidCompletions))]
	public void Convert_InvalidCompletionGroup_FailsWithTX3105(string command)
	{
		// Arrange
		ArgumentNullException.ThrowIfNull(command);
		string legacy = IndexText("x.textfsm, .*, p, " + command);

		// Act
		ImportResult result = ConvertIndex(legacy);

		// Assert
		AssertRejected(result, "TX3105 2:1");
	}

	/// <summary>
	/// A <c>]]</c> that closes no group is TX3105 wherever it stands, and the scan takes no notice of character classes (section 3.5 of docs/dev/textextract/converter-spec.md):
	/// the <c>]</c> that ends a class followed by another, and a <c>]</c> that comes first in a class, are both such a <c>]]</c>.
	/// </summary>
	/// <param name="command">The command field.</param>
	[Theory]
	[InlineData("x[a-z]]")]
	[InlineData("[]]")]
	public void Convert_ClosingBracketsAfterAClass_AreAStrayCloseAndFailWithTX3105(string command)
	{
		// Arrange
		ArgumentNullException.ThrowIfNull(command);
		string legacy = IndexText("x.textfsm, .*, p, " + command);

		// Act
		ImportResult result = ConvertIndex(legacy);

		// Assert
		AssertRejected(result, "TX3105 2:1");
	}

	/// <summary>
	/// The platform pattern is not expanded, so the text of a completion group written there is a nested <c>[</c> inside a character
	/// class: TX3106 for the platform (section 3.5 of docs/dev/textextract/converter-spec.md).
	/// </summary>
	[Fact]
	public void Convert_CompletionGroupInThePlatform_FailsWithTX3106()
	{
		// Arrange
		string legacy = IndexText("x.textfsm, .*, [[x]], c");

		// Act
		ImportResult result = ConvertIndex(legacy);

		// Assert
		AssertRejected(result, "TX3106 2:1");
		Assert.StartsWith("The platform pattern uses ", Assert.Single(result.Diagnostics).Message, StringComparison.Ordinal);
	}

	/// <summary>
	/// The expansion comes before the scan for untranslatable constructs, so the POSIX form in a command is the completion group
	/// <c>:alpha:</c> (seven characters, seven nested optional groups) and not an error (section 3.5 of docs/dev/textextract/converter-spec.md).
	/// </summary>
	[Fact]
	public void Convert_PosixFormInTheCommand_IsACompletionGroup()
	{
		// Arrange
		string legacy = IndexText("x.textfsm, .*, p, [[:alpha:]]");

		// Act
		ImportResult result = ConvertIndex(legacy);

		// Assert
		AssertConverted(result, CatalogText("entry `p` `(:(a(l(p(h(a(:)?)?)?)?)?)?)?` uses x"));
	}

	/// <summary>An index pattern has no field references: a <c>${A}</c> inside a character class of a command or a platform is ordinary text and is copied unchanged (section 6.5 and section 3.4 of docs/dev/textextract/converter-spec.md).</summary>
	/// <param name="platform">The platform field.</param>
	/// <param name="command">The command field.</param>
	[Theory]
	[InlineData("p", "show [${A}]")]
	[InlineData("[${A}]", "show")]
	public void Convert_ReferenceTextInsideAClassOfAnIndexPattern_IsOrdinaryText(string platform, string command)
	{
		// Arrange
		ArgumentNullException.ThrowIfNull(platform);
		ArgumentNullException.ThrowIfNull(command);
		string legacy = IndexText("x.textfsm, .*, " + platform + ", " + command);

		// Act
		ImportResult result = ConvertIndex(legacy);

		// Assert
		AssertConverted(result, CatalogText("entry `" + platform + "` `" + command + "` uses x"));
	}

	/// <summary>The platform and command patterns are written unchanged when nothing needs translating.</summary>
	/// <param name="platform">The platform field.</param>
	/// <param name="command">The command field.</param>
	[Theory]
	[MemberData(nameof(UnchangedPatterns))]
	public void Convert_PatternsThatNeedNoTranslation_AreCopiedUnchanged(string platform, string command)
	{
		// Arrange
		ArgumentNullException.ThrowIfNull(platform);
		ArgumentNullException.ThrowIfNull(command);
		string legacy = IndexText("x.textfsm, .*, " + platform + ", " + command);

		// Act
		ImportResult result = ConvertIndex(legacy);

		// Assert
		AssertConverted(result, CatalogText("entry `" + platform + "` `" + command + "` uses x"));
	}

	/// <summary>A backtick in a pattern is written twice and read back as one.</summary>
	[Fact]
	public void Convert_BacktickInThePatterns_IsDoubledAndReadBack()
	{
		// Arrange
		string legacy = IndexText("x.textfsm, .*, a`b, c`d`");

		// Act
		ImportResult result = ConvertIndex(legacy);

		// Assert
		AssertConverted(result, CatalogText("entry `a``b` `c``d```" + " uses x"));
		CatalogEntry entry = Assert.Single(TemplateCatalog.Parse(result.Text!).Catalog!.Entries);
		Assert.Equal("a`b", entry.PlatformPattern);
		Assert.Equal("c`d`", entry.CommandPattern);
	}

	/// <summary>A construct of section 3.4 of docs/dev/textextract/converter-spec.md that has no spelling in the engine, in the command, is TX3106.</summary>
	/// <param name="command">The command field.</param>
	[Theory]
	[MemberData(nameof(UntranslatableCommands))]
	public void Convert_UntranslatableConstructInTheCommand_FailsWithTX3106(string command)
	{
		// Arrange
		ArgumentNullException.ThrowIfNull(command);
		string legacy = IndexText("x.textfsm, .*, p, " + command);

		// Act
		ImportResult result = ConvertIndex(legacy);

		// Assert
		AssertRejected(result, "TX3106 2:1");
		Assert.Contains("command", Assert.Single(result.Diagnostics).Message, StringComparison.Ordinal);
	}

	/// <summary>A construct of section 3.4 of docs/dev/textextract/converter-spec.md that has no spelling in the engine, in the platform, is TX3106.</summary>
	/// <param name="platform">The platform field.</param>
	[Theory]
	[MemberData(nameof(UntranslatablePlatforms))]
	public void Convert_UntranslatableConstructInThePlatform_FailsWithTX3106(string platform)
	{
		// Arrange
		ArgumentNullException.ThrowIfNull(platform);
		string legacy = IndexText("x.textfsm, .*, " + platform + ", show");

		// Act
		ImportResult result = ConvertIndex(legacy);

		// Assert
		AssertRejected(result, "TX3106 2:1");
		Assert.Contains("platform", Assert.Single(result.Diagnostics).Message, StringComparison.Ordinal);
	}

	/// <summary>Constructs that look untranslatable only to a careless scan are accepted: a back-reference digit in a class, an escaped backslash before a digit.</summary>
	/// <param name="command">The command field.</param>
	[Theory]
	[InlineData("show [\\1]")]
	[InlineData("show \\\\1")]
	[InlineData("show a\\+\\+")]
	[InlineData("show (?:a|b)+")]
	public void Convert_ConstructThatIsNotOnTheUntranslatableList_IsNotRefusedByTheImporter(string command)
	{
		// Arrange
		string legacy = IndexText("x.textfsm, .*, p, " + command);

		// Act
		ImportResult result = ConvertIndex(legacy);

		// Assert
		AssertConverted(result, CatalogText("entry `p` `" + command + "` uses x"));
	}

	/// <summary>Entries stay in the order of the file, even when it is not alphabetical, and repeated entries and names are all kept.</summary>
	[Fact]
	public void Convert_Entries_KeepTheOrderAndTheRepetitions()
	{
		// Arrange
		string legacy = Legacy("""
			Template, Hostname, Platform, Command
			z.textfsm, .*, zeta, show z
			a.textfsm, .*, alpha, show a
			z.textfsm, .*, zeta, show z
			a.textfsm:z.textfsm, .*^, alpha, show a
			""");

		// Act
		ImportResult result = ConvertIndex(legacy);

		// Assert
		AssertConverted(result, Legacy("""
			catalog 1

			entry `zeta` `show z` uses z
			entry `alpha` `show a` uses a
			entry `zeta` `show z` uses z
			entry `alpha` `show a` uses a, z
			"""));
	}

	/// <summary>Several errors in one index are all reported in one pass, in line order, and good lines between them change nothing.</summary>
	[Fact]
	public void Convert_SeveralBadEntries_AreAllReportedInLineOrder()
	{
		// Arrange
		string legacy = Legacy("""
			# first
			Template, Hostname, Platform, Command
			x.textfsm, .*, p, c
			x.textfsm, core, p, c

			y.textfsm, .*, p, c
			y.textfsm, .*, p
			# comment
			z.textfsm, .*, p, sh[[]]
			z.textfsm, .*, p, show (?P<v>x)
			bad name.textfsm, .*, p, c
			w.textfsm, .*, p, c
			""");

		// Act
		ImportResult result = ConvertIndex(legacy);

		// Assert
		AssertRejected(result, "TX3103 4:1", "TX3102 7:1", "TX3105 9:1", "TX3106 10:1", "TX3104 11:1");
	}

	/// <summary>One error per line: with two defects on a line only the first in the order of section 3.5 of docs/dev/textextract/converter-spec.md is reported (names, hostname, completion, patterns).</summary>
	[Fact]
	public void Convert_LineWithSeveralDefects_ReportsOnlyTheFirstInTheOrderOfTheSpecification()
	{
		// Arrange
		string legacy = Legacy("""
			Template, Hostname, Platform, Command
			bad name.textfsm, core, p, sh[[ow
			x.textfsm, core, p, sh[[ow
			x.textfsm, .*, (?P<a>x), sh[[ow
			x.textfsm, .*, (?P<a>x), show (?P<v>\S+)
			bad name.textfsm, core, p
			x.textfsm, core, (?P<a>x), show
			""");

		// Act
		ImportResult result = ConvertIndex(legacy);

		// Assert
		AssertRejected(result, "TX3104 2:1", "TX3103 3:1", "TX3105 4:1", "TX3106 5:1", "TX3102 6:1", "TX3103 7:1");
	}

	/// <summary>A command that is untranslatable and a platform that is fine: the command is reported.</summary>
	[Fact]
	public void Convert_OnlyTheCommandIsUntranslatable_ReportsTheEntryOnce()
	{
		// Arrange
		string legacy = IndexText("x.textfsm, .*, p, (?P<v>x) (?P=v)");

		// Act
		ImportResult result = ConvertIndex(legacy);

		// Assert
		AssertRejected(result, "TX3106 2:1");
	}

	/// <summary>A <c>{,m}</c> outside a class is rewritten once per occurrence, each reported at the line of the entry.</summary>
	[Fact]
	public void Convert_TwoBraceQuantifiersInOneCommand_AreBothRewrittenAndReported()
	{
		// Arrange
		string legacy = IndexText("x.textfsm, .*, p, a{,2} b{,3}");

		// Act
		ImportResult result = ConvertIndex(legacy);

		// Assert
		AssertConverted(result, CatalogText("entry `p` `a{0,2} b{0,3}` uses x"), "TX3051 2:1", "TX3051 2:1");
		Assert.All(result.Diagnostics, static diagnostic => Assert.Equal(DiagnosticSeverity.Info, diagnostic.Severity));
	}

	/// <summary>A <c>{,m}</c> inside a class is ordinary text: it stays and is not reported.</summary>
	[Fact]
	public void Convert_BraceQuantifierInsideAClass_IsLeftAloneAndNotReported()
	{
		// Arrange
		string legacy = IndexText("x.textfsm, .*, p, show [a{,3}] [^]{,3}]");

		// Act
		ImportResult result = ConvertIndex(legacy);

		// Assert
		AssertConverted(result, CatalogText("entry `p` `show [a{,3}] [^]{,3}]` uses x"));
	}

	/// <summary>An entry line that fails a check does not report the brace rewrite either (section 3.6 of docs/dev/textextract/converter-spec.md).</summary>
	[Fact]
	public void Convert_BraceQuantifierOnALineThatFails_IsNotReported()
	{
		// Arrange
		string legacy = IndexText("x.textfsm, core, p, a{,2}");

		// Act
		ImportResult result = ConvertIndex(legacy);

		// Assert
		AssertRejected(result, "TX3103 2:1");
	}

	/// <summary>A control character inside a pattern is not an importer error: the verification parse reports it, in the produced text.</summary>
	[Fact]
	public void Convert_ControlCharacterInTheCommand_IsReportedByTheVerificationParseNotByTheImporter()
	{
		// Arrange
		string legacy = IndexText("x.textfsm, .*, p, sh\u0001ow");

		// Act
		ImportResult result = ConvertIndex(legacy);

		// Assert
		AssertRejected(result, "TX0005 3:14");
	}

	/// <summary>A <c>{,m}</c> without digits, and one whose brace is escaped, are not quantifiers of the legacy dialect: they stay and are not reported.</summary>
	/// <param name="command">The command field.</param>
	[Theory]
	[InlineData("show a{,}")]
	[InlineData("show a{,x}")]
	[InlineData("show a\\{,3}")]
	[InlineData("show a{ ,3}")]
	public void Convert_BraceThatIsNotABraceQuantifier_IsLeftAloneAndNotReported(string command)
	{
		// Arrange
		string legacy = IndexText("x.textfsm, .*, p, " + command);

		// Act
		ImportResult result = ConvertIndex(legacy);

		// Assert
		AssertConverted(result, CatalogText("entry `p` `" + command + "` uses x"));
	}

	/// <summary>A <c>{,m}</c> inside a group, after an escaped bracket and next to a completion group is rewritten.</summary>
	[Fact]
	public void Convert_BraceQuantifierInsideAGroupAndNextToACompletion_IsRewritten()
	{
		// Arrange
		string legacy = IndexText("x.textfsm, .*, p, (a{,2}|b)\\[{,3}c[[d]]");

		// Act
		ImportResult result = ConvertIndex(legacy);

		// Assert
		AssertConverted(result, CatalogText("entry `p` `(a{0,2}|b)\\[{0,3}c(d)?` uses x"), "TX3051 2:1", "TX3051 2:1");
	}

	/// <summary>Every character of a completion group opens a group, a blank included.</summary>
	[Fact]
	public void Convert_CompletionGroupWithABlank_OpensAGroupForTheBlank()
	{
		// Arrange
		string legacy = IndexText("x.textfsm, .*, p, show[[ ip]]");

		// Act
		ImportResult result = ConvertIndex(legacy);

		// Assert
		AssertConverted(result, CatalogText("entry `p` `show( (i(p)?)?)?` uses x"));
	}

	/// <summary>Template names that are words of the catalog syntax (<c>entry</c>, <c>uses</c>, <c>catalog</c>), capitals and digits only are valid names.</summary>
	[Fact]
	public void Convert_TemplateNamesThatAreKeywordsOrCapitalsOrDigits_AreAccepted()
	{
		// Arrange
		string legacy = IndexText("entry.textfsm:uses.textfsm:catalog.textfsm:Cisco_IOS.textfsm:123.textfsm, .*, p, c");

		// Act
		ImportResult result = ConvertIndex(legacy);

		// Assert
		AssertConverted(result, CatalogText("entry `p` `c` uses entry, uses, catalog, Cisco_IOS, 123"));
		CatalogEntry entry = Assert.Single(TemplateCatalog.Parse(result.Text!).Catalog!.Entries);
		Assert.Equal(["entry", "uses", "catalog", "Cisco_IOS", "123"], entry.TemplateNames);
	}

	/// <summary>A <c>#</c> inside an entry is pattern text; only a line whose first non-blank character is <c>#</c> is a comment.</summary>
	[Fact]
	public void Convert_HashInsideAnEntry_IsPatternText()
	{
		// Arrange
		string legacy = IndexText("x.textfsm, .*, p#q, show # x");

		// Act
		ImportResult result = ConvertIndex(legacy);

		// Assert
		AssertConverted(result, CatalogText("entry `p#q` `show # x` uses x"));
		CatalogEntry entry = Assert.Single(TemplateCatalog.Parse(result.Text!).Catalog!.Entries);
		Assert.True(entry.IsMatch("p#q", "show # x"));
	}

	/// <summary>A rejected index returns no text even when the notice was asked for.</summary>
	[Fact]
	public void Convert_RejectedIndexWithTheNotice_HasNoText()
	{
		// Arrange
		string legacy = IndexText("x.textfsm, core, p, c");

		// Act
		ImportResult result = ConvertIndex(legacy, Options(includeNotice: true));

		// Assert
		AssertRejected(result, "TX3103 2:1");
	}
}
