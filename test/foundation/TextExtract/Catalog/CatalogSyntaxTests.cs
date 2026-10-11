// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using static GoldBull.TextExtract.Shared.CatalogParsing;
using static GoldBull.TextExtract.Shared.DiagnosticFormat;
using static GoldBull.TextExtract.Support.ExtractionSupport;

namespace GoldBull.TextExtract.Catalog;

/// <summary>
/// Tests of the syntax of a catalog that is accepted (section 8.7 of the TextExtract specification, the grammar and the matching rules): the header, comments, white
/// space, the two pattern literals, the list of template names and the alphabet of the names; and the properties of the entries
/// read.
/// </summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class CatalogSyntaxTests
{
	/// <summary>Template names that the grammar accepts: they start with a letter, a digit or an underscore and continue with those and <c>-</c> and <c>.</c>.</summary>
	public static TheoryData<string> ValidNames => new()
	{
		"a",
		"A",
		"9",
		"_",
		"a.b",
		"A-b_c",
		"_x",
		"9lives",
		"x.",
		"x-",
		"1.2.3",
		"cisco_ios_show_ip_interface_brief",
		"a..b",
		"a--b",
		new string('n', 128),
	};

	private static TemplateCatalog Valid(params IReadOnlyList<string> lines)
	{
		return ParseValid(string.Join('\n', lines));
	}

	/// <summary>A catalog that holds only its header has no entries and no diagnostic.</summary>
	[Fact]
	public void Parse_OnlyTheHeader_YieldsAnEmptyCatalog()
	{
		// Act
		TemplateCatalog catalog = Valid("catalog 1");

		// Assert
		Assert.Empty(catalog.Entries);
		Assert.Null(catalog.Find("zz9", "qq8"));
	}

	/// <summary>The header without a final line terminator is accepted.</summary>
	[Fact]
	public void Parse_HeaderWithoutFinalTerminator_IsAccepted()
	{
		// Act
		CatalogParseResult result = TemplateCatalog.Parse("catalog 1");

		// Assert
		Assert.True(result.Succeeded);
		Assert.Empty(result.Diagnostics);
		Assert.Empty(result.Catalog!.Entries);
	}

	/// <summary>Comments and blank lines may precede the header and stand anywhere; a comment may follow any directive; they are not entries.</summary>
	[Fact]
	public void Parse_CommentsAndBlankLines_AreIgnored()
	{
		// Act
		TemplateCatalog catalog = Valid(
			"# a comment",
			string.Empty,
			"   ",
			"catalog 1   # trailing",
			"# another",
			"entry `a` `b` uses t   # tail",
			"\t# indented comment");

		// Assert
		CatalogEntry entry = Assert.Single(catalog.Entries);
		Assert.Equal(0, entry.Position);
		Assert.Equal(6, entry.Line);
	}

	/// <summary>An entry reports its position, its source line, its two patterns and its template names.</summary>
	[Fact]
	public void Parse_Entries_ReportPositionLinePatternsAndNames()
	{
		// Act
		TemplateCatalog catalog = Valid(
			"catalog 1",
			"entry `cisco_ios` `sh(o(w)?)? mod(u(l(e)?)?)?` uses cisco_ios_show_module, cisco_ios_show_module_status",
			string.Empty,
			"entry `(hp|aruba)_procurve` `show arp` uses hp_procurve_show_arp");

		// Assert
		Assert.Equal(2, catalog.Entries.Count);
		CatalogEntry first = catalog.Entries[0];
		Assert.Equal(0, first.Position);
		Assert.Equal(2, first.Line);
		Assert.Equal("cisco_ios", first.PlatformPattern);
		Assert.Equal("sh(o(w)?)? mod(u(l(e)?)?)?", first.CommandPattern);
		Assert.Equal(["cisco_ios_show_module", "cisco_ios_show_module_status"], first.TemplateNames.ToArray());
		CatalogEntry second = catalog.Entries[1];
		Assert.Equal(1, second.Position);
		Assert.Equal(4, second.Line);
		Assert.Equal("(hp|aruba)_procurve", second.PlatformPattern);
		Assert.Equal("show arp", second.CommandPattern);
		Assert.Equal(["hp_procurve_show_arp"], second.TemplateNames.ToArray());
	}

	/// <summary>The commas between the names may have white space on either side or none.</summary>
	[Fact]
	public void Parse_NamesWithAndWithoutSpacesAroundCommas_AreTheSameList()
	{
		// Act
		TemplateCatalog catalog = Valid(
			"catalog 1",
			"entry `a` `b` uses n1,n2 , n3 ,n4",
			"entry `a` `b` uses\tn1\t,\tn2");

		// Assert
		Assert.Equal(["n1", "n2", "n3", "n4"], catalog.Entries[0].TemplateNames.ToArray());
		Assert.Equal(["n1", "n2"], catalog.Entries[1].TemplateNames.ToArray());
	}

	/// <summary>White space is optional between a keyword and a pattern and between a pattern and <c>uses</c>; tabs are white space; the line may be indented.</summary>
	[Fact]
	public void Parse_OptionalWhiteSpaceAndTabs_AreAccepted()
	{
		// Act
		TemplateCatalog catalog = Valid(
			"catalog\t1",
			"  entry`a` `b`uses t",
			"\tentry\t`c`\t`d`\tuses\tu");

		// Assert
		Assert.Equal(2, catalog.Entries.Count);
		Assert.Equal("a", catalog.Entries[0].PlatformPattern);
		Assert.Equal("b", catalog.Entries[0].CommandPattern);
		Assert.Equal(["t"], catalog.Entries[0].TemplateNames.ToArray());
		Assert.Equal("c", catalog.Entries[1].PlatformPattern);
		Assert.Equal("d", catalog.Entries[1].CommandPattern);
		Assert.Equal(["u"], catalog.Entries[1].TemplateNames.ToArray());
	}

	/// <summary>A backtick inside a pattern is written as two backticks.</summary>
	[Fact]
	public void Parse_DoubledBacktick_IsOneBacktickOfThePattern()
	{
		// Act
		TemplateCatalog catalog = Valid("catalog 1", "entry `a``b` `c``d` uses t");

		// Assert
		Assert.Equal("a`b", catalog.Entries[0].PlatformPattern);
		Assert.Equal("c`d", catalog.Entries[0].CommandPattern);
	}

	/// <summary>A <c>#</c> inside a pattern is part of the pattern, not a comment.</summary>
	[Fact]
	public void Parse_HashInsideAPattern_IsNotAComment()
	{
		// Act
		TemplateCatalog catalog = Valid("catalog 1", "entry `a#b` `c#d` uses t # a real comment");

		// Assert
		CatalogEntry entry = Assert.Single(catalog.Entries);
		Assert.Equal("a#b", entry.PlatformPattern);
		Assert.Equal("c#d", entry.CommandPattern);
		Assert.Equal(["t"], entry.TemplateNames.ToArray());
	}

	/// <summary>Leading and trailing spaces inside a pattern literal are part of the pattern.</summary>
	[Fact]
	public void Parse_SpacesInsideAPattern_ArePartOfThePattern()
	{
		// Act
		TemplateCatalog catalog = Valid("catalog 1", "entry ` a ` ` b ` uses t");

		// Assert
		Assert.Equal(" a ", catalog.Entries[0].PlatformPattern);
		Assert.Equal(" b ", catalog.Entries[0].CommandPattern);
	}

	/// <summary>Every name of the alphabet of section 8.7 is accepted, up to 128 characters, and kept as written.</summary>
	/// <param name="name">The name.</param>
	[Theory]
	[MemberData(nameof(ValidNames))]
	public void Parse_ValidTemplateName_IsAccepted(string name)
	{
		// Arrange
		ArgumentNullException.ThrowIfNull(name);

		// Act
		TemplateCatalog catalog = Valid("catalog 1", "entry `a` `b` uses " + name);

		// Assert
		Assert.Equal([name], catalog.Entries[0].TemplateNames.ToArray());
	}

	/// <summary>An entry may list 16 templates, the most there can be.</summary>
	[Fact]
	public void Parse_SixteenNames_AreAccepted()
	{
		// Arrange
		string names = string.Join(", ", Enumerable.Range(0, 16).Select(static i => "t" + Inv(i)));

		// Act
		TemplateCatalog catalog = Valid("catalog 1", "entry `a` `b` uses " + names);

		// Assert
		Assert.Equal(16, catalog.Entries[0].TemplateNames.Count);
		Assert.Equal("t0", catalog.Entries[0].TemplateNames[0]);
		Assert.Equal("t15", catalog.Entries[0].TemplateNames[15]);
	}

	/// <summary>The same template name may appear in several entries, and twice in one entry.</summary>
	[Fact]
	public void Parse_RepeatedNames_AreAccepted()
	{
		// Act
		TemplateCatalog catalog = Valid("catalog 1", "entry `a` `b` uses t, t", "entry `c` `d` uses t");

		// Assert
		Assert.Equal(["t", "t"], catalog.Entries[0].TemplateNames.ToArray());
		Assert.Equal(["t"], catalog.Entries[1].TemplateNames.ToArray());
	}

	/// <summary>The entries keep the order of the file; their positions count from 0 and their lines are those of the file.</summary>
	[Fact]
	public void Parse_SeveralEntries_KeepFileOrderPositionsAndLines()
	{
		// Act
		TemplateCatalog catalog = Valid(
			"catalog 1",
			"entry `p0` `c0` uses t0",
			"# between",
			"entry `p1` `c1` uses t1",
			string.Empty,
			string.Empty,
			"entry `p2` `c2` uses t2");

		// Assert
		Assert.Equal([0, 1, 2], catalog.Entries.Select(static entry => entry.Position).ToArray());
		Assert.Equal([2, 4, 7], catalog.Entries.Select(static entry => entry.Line).ToArray());
		Assert.Equal(["p0", "p1", "p2"], catalog.Entries.Select(static entry => entry.PlatformPattern).ToArray());
		Assert.Equal(["c0", "c1", "c2"], catalog.Entries.Select(static entry => entry.CommandPattern).ToArray());
	}

	/// <summary>LF, CR LF, a lone CR and a last line without a terminator all end lines; the entries and their lines are the same.</summary>
	[Fact]
	public void Parse_AnyLineTerminator_GivesTheSameEntriesAndLines()
	{
		// Arrange
		string text = Decode("catalog 1\\r\\nentry `a` `b` uses t\\rentry `c` `d` uses u\\nentry `e` `f` uses v");

		// Act
		CatalogParseResult result = TemplateCatalog.Parse(text);

		// Assert
		Assert.True(result.Succeeded, Describe(result.Diagnostics));
		TemplateCatalog catalog = result.Catalog!;
		Assert.Equal([2, 3, 4], catalog.Entries.Select(static entry => entry.Line).ToArray());
		Assert.Equal(["t", "u", "v"], catalog.Entries.Select(static entry => entry.TemplateNames[0]).ToArray());
	}

	/// <summary>A form feed or a vertical tab does not end a line: it is not white space either, so it is an invalid character.</summary>
	[Fact]
	public void Parse_FormFeed_DoesNotEndALine()
	{
		// Arrange
		string text = "catalog 1\nentry `a` `b` uses t\f# one line?\nentry `c` `d` uses u\n";

		// Act
		CatalogParseResult result = TemplateCatalog.Parse(text);

		// Assert
		Assert.False(result.Succeeded);
		Assert.Equal(["TX0004 2:21"], Render(result.Diagnostics));
	}

	/// <summary>A leading U+FEFF is ignored and the first line is read as if it were not there.</summary>
	[Fact]
	public void Parse_LeadingByteOrderMark_IsIgnored()
	{
		// Act
		CatalogParseResult result = TemplateCatalog.Parse("﻿catalog 1\nentry `a` `b` uses t\n");

		// Assert
		Assert.True(result.Succeeded, Describe(result.Diagnostics));
		Assert.Equal(2, result.Catalog!.Entries[0].Line);
		Assert.Equal("a", result.Catalog.Entries[0].PlatformPattern);
	}

	/// <summary>Keywords are matched case-sensitively: <c>Entry</c> is not the keyword <c>entry</c>.</summary>
	[Fact]
	public void Parse_KeywordInOtherCase_IsAnUnknownKeyword()
	{
		// Act
		CatalogParseResult result = TemplateCatalog.Parse("catalog 1\nEntry `a` `b` uses t\n");

		// Assert
		Assert.False(result.Succeeded);
		Assert.Equal(["TX0011 2:1"], Render(result.Diagnostics));
		Assert.Equal("Unknown keyword 'Entry'.", result.Diagnostics[0].Message);
	}

	/// <summary>The patterns may use the whole of the regular-expression dialect of the platform, including constructs the non-backtracking engine lacks.</summary>
	[Fact]
	public void Parse_RichPatterns_AreAccepted()
	{
		// Act
		TemplateCatalog catalog = Valid(
			"catalog 1",
			@"entry `(hp|aruba)_procurve` `show(?= ip)\s+route` uses t",
			@"entry `[a-z]+\d{1,2}` `(?<q>a)\k<q>b|(?>c+)d` uses u");

		// Assert
		Assert.Equal(2, catalog.Entries.Count);
		Assert.Equal(@"show(?= ip)\s+route", catalog.Entries[0].CommandPattern);
		Assert.Equal(@"(?<q>a)\k<q>b|(?>c+)d", catalog.Entries[1].CommandPattern);
	}

	/// <summary>Parsing the same text twice gives catalogs with the same content.</summary>
	[Fact]
	public void Parse_SameTextTwice_GivesTheSameEntries()
	{
		// Arrange
		const string TEXT = """
			catalog 1
			entry `a` `b` uses t, u
			entry `c` `d` uses v
			""";

		// Act
		TemplateCatalog first = ParseValid(TEXT);
		TemplateCatalog second = ParseValid(TEXT);

		// Assert
		Assert.Equal(first.Entries.Count, second.Entries.Count);
		for (int i = 0; i < first.Entries.Count; i++)
		{
			Assert.Equal(first.Entries[i].Position, second.Entries[i].Position);
			Assert.Equal(first.Entries[i].Line, second.Entries[i].Line);
			Assert.Equal(first.Entries[i].PlatformPattern, second.Entries[i].PlatformPattern);
			Assert.Equal(first.Entries[i].CommandPattern, second.Entries[i].CommandPattern);
			Assert.Equal(first.Entries[i].TemplateNames.ToArray(), second.Entries[i].TemplateNames.ToArray());
		}
	}
}
