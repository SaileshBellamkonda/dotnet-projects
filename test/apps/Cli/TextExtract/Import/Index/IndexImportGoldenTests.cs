// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using static GoldBull.Apps.Cli.TextExtract.Import.Index.IndexImportSupport;
using static GoldBull.Apps.Cli.TextExtract.Harness.ExtractionSupport;

namespace GoldBull.Apps.Cli.TextExtract.Import.Index;

/// <summary>
/// The golden conversion of an index (Appendix E.7, E.GOLDEN-INDEX): the exact text with the notice and without it, and what the
/// engine's catalog reader makes of that text.
/// </summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class IndexImportGoldenTests
{
	private static string GoldenLegacy()
	{
		return Marked("""
			# Golden sample: a comment in column 1
			<SP><SP><TAB># an indented comment<SP><SP>
			Template, Hostname, Platform, Command

			quark_sw_dump_flash.textfsm, .*, quark_sw, dump[[ing]] fl[[ash]]
			a.textfsm:b.textfsm:c.textfsm, .*^, (hp|aruba)_procurve, show arp$
			""");
	}

	private static string GoldenNotice()
	{
		return Fence("""
			# Converted from ntc_templates/templates/index of the ntc-templates project, release v9.3.0.
			# Changed: converted to the TextExtract catalog syntax; otherwise unmodified.
			# Original work licensed under the Apache License, Version 2.0; the full text of the licence is at https://www.apache.org/licenses/LICENSE-2.0.
			# The copyright notice of the original work is in the LICENSE file shipped with the converted templates.
			""");
	}

	private static string GoldenBody()
	{
		return Fence("""
			catalog 1

			# Golden sample: a comment in column 1
			# an indented comment

			entry `quark_sw` `dump(i(n(g)?)?)? fl(a(s(h)?)?)?` uses quark_sw_dump_flash
			entry `(hp|aruba)_procurve` `show arp$` uses a, b, c
			""");
	}

	/// <summary>E.GOLDEN-INDEX with the notice: the exact text, every line ended by LF the last one included, and no diagnostic.</summary>
	[Fact]
	public void Convert_EGoldenIndex_WithTheNotice_IsExactlyTheGoldenText()
	{
		// Arrange
		string legacy = GoldenLegacy();
		ImportOptions options = Options(includeNotice: true);

		// Act
		ImportResult result = ConvertIndex(legacy, options);

		// Assert
		AssertConverted(result, GoldenNotice() + "\n" + GoldenBody());
	}

	/// <summary>E.GOLDEN-INDEX without the notice: the same text minus its first five lines.</summary>
	[Fact]
	public void Convert_EGoldenIndex_WithoutTheNotice_IsTheGoldenTextMinusTheNoticeAndItsBlankLine()
	{
		// Arrange
		string legacy = GoldenLegacy();

		// Act
		ImportResult result = ConvertIndex(legacy, Options(includeNotice: false));

		// Assert
		AssertConverted(result, GoldenBody());
		Assert.Equal(string.Concat(SplitLines(GoldenNotice() + "\n" + GoldenBody()).Skip(5).Select(static line => line + "\n")), result.Text);
	}

	/// <summary>E.GOLDEN-INDEX: the golden text has no CR, no tab, no trailing blank on any line and ends with one LF.</summary>
	[Fact]
	public void Convert_EGoldenIndex_Text_HasNoCarriageReturnTabOrTrailingBlank()
	{
		// Act
		ImportResult result = ConvertIndex(GoldenLegacy(), Options(includeNotice: true));

		// Assert
		string text = Assert.IsType<string>(result.Text);
		Assert.DoesNotContain('\r', text);
		Assert.DoesNotContain('\t', text);
		Assert.EndsWith("\n", text, StringComparison.Ordinal);
		Assert.DoesNotContain(" \n", text, StringComparison.Ordinal);
		Assert.False(text.StartsWith('\uFEFF'));
	}

	/// <summary>E.GOLDEN-INDEX: the same legacy text with CR LF or with lone CR line endings, and without the final terminator, gives the same text.</summary>
	/// <param name="terminator">The line terminator of the legacy text.</param>
	/// <param name="finalTerminator">Whether the legacy text ends with a terminator.</param>
	[Theory]
	[InlineData("\r\n", true)]
	[InlineData("\r\n", false)]
	[InlineData("\r", true)]
	[InlineData("\r", false)]
	[InlineData("\n", false)]
	public void Convert_EGoldenIndex_OtherLineEndings_GiveTheSameText(string terminator, bool finalTerminator)
	{
		// Arrange
		string[] lines = SplitLines(GoldenLegacy());
		string legacy = string.Join(terminator, lines) + (finalTerminator ? terminator : string.Empty);

		// Act
		ImportResult result = ConvertIndex(legacy, Options(includeNotice: true));

		// Assert
		AssertConverted(result, GoldenNotice() + "\n" + GoldenBody());
	}

	/// <summary>E.GOLDEN-INDEX: the golden text is a catalog the engine's reader accepts, with the entries at the lines of the produced text.</summary>
	[Fact]
	public void Convert_EGoldenIndex_Text_IsAcceptedByTheCatalogReader()
	{
		// Arrange
		ImportResult result = ConvertIndex(GoldenLegacy(), Options(includeNotice: true));

		// Act
		CatalogParseResult parsed = TemplateCatalog.Parse(result.Text!);

		// Assert
		Assert.True(parsed.Succeeded);
		Assert.Empty(parsed.Diagnostics);
		TemplateCatalog catalog = Assert.IsType<TemplateCatalog>(parsed.Catalog);
		Assert.Equal(2, catalog.Entries.Count);
		Assert.Equal(["quark_sw_dump_flash"], catalog.Entries[0].TemplateNames);
		Assert.Equal("quark_sw", catalog.Entries[0].PlatformPattern);
		Assert.Equal("dump(i(n(g)?)?)? fl(a(s(h)?)?)?", catalog.Entries[0].CommandPattern);
		Assert.Equal(11, catalog.Entries[0].Line);
		Assert.Equal(["a", "b", "c"], catalog.Entries[1].TemplateNames);
		Assert.Equal("(hp|aruba)_procurve", catalog.Entries[1].PlatformPattern);
		Assert.Equal("show arp$", catalog.Entries[1].CommandPattern);
		Assert.Equal(12, catalog.Entries[1].Line);
	}

	/// <summary>E.GOLDEN-INDEX: looking commands up in the converted catalog finds the entries (first match wins; the platform is matched whole).</summary>
	[Fact]
	public void Convert_EGoldenIndex_Catalog_FindsTheEntries()
	{
		// Arrange
		ImportResult result = ConvertIndex(GoldenLegacy(), Options(includeNotice: false));
		TemplateCatalog catalog = TemplateCatalog.Parse(result.Text!).Catalog!;

		// Act
		CatalogEntry? first = catalog.Find("quark_sw", "dump fl");
		CatalogEntry? second = catalog.Find("aruba_procurve", "show arp");
		CatalogEntry? tooLong = catalog.Find("hp_procurve", "show arp brief");
		CatalogEntry? otherPlatform = catalog.Find("quark_swx", "dumping flash");

		// Assert
		Assert.Equal(0, first?.Position);
		Assert.Equal(1, second?.Position);
		Assert.Null(tooLong);
		Assert.Null(otherPlatform);
	}
}
