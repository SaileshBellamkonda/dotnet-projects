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
public sealed partial class IndexImportEntryTests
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
