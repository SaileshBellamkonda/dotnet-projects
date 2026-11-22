// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using static GoldBull.Apps.Cli.TextExtract.Import.Index.IndexImportSupport;

namespace GoldBull.Apps.Cli.TextExtract.Import.Index;

/// <summary>
/// Tests of the verification parse of a converted index (section 6.5 and sections 2 and 3.8 of docs/dev/textextract/converter-spec.md): the importer reads its own output with the
/// engine's catalog reader using <c>CatalogLimits</c> and appends that reader's diagnostics unchanged, positions in the produced
/// text; and of the size limit that is checked up front on the legacy text.
/// </summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class IndexImportVerificationTests
{
	private const string TWO_ENTRIES = HEADER_LINE + "\na.textfsm, .*, p, c\nb.textfsm, .*, q, d\n";

	private static ImportOptions WithCatalogLimits(CatalogOptions limits, bool includeNotice = false)
	{
		return Options(includeNotice) with { CatalogLimits = limits };
	}

	private static string Nested(string letters)
	{
		StringBuilder builder = new();
		foreach (char letter in letters)
		{
			builder.Append('(').Append(letter);
		}

		for (int i = 0; i < letters.Length; i++)
		{
			builder.Append(")?");
		}

		return builder.ToString();
	}

	private static string Names(int count)
	{
		return string.Join(':', Enumerable.Range(1, count).Select(static number => "n" + number.ToString(CultureInfo.InvariantCulture)));
	}

	/// <summary>A set of 16 templates is the largest the catalog reader accepts, and the importer converts it.</summary>
	[Fact]
	public void Convert_SixteenTemplatesInOneEntry_IsAccepted()
	{
		// Arrange
		string legacy = HEADER_LINE + "\n" + Names(16) + ", .*, p, c\n";

		// Act
		ImportResult result = ConvertIndex(legacy);

		// Assert
		Assert.True(result.Succeeded, Harness.DiagnosticFormat.Describe(result.Diagnostics));
		Assert.Equal(16, Assert.Single(TemplateCatalog.Parse(result.Text!).Catalog!.Entries).TemplateNames.Count);
	}

	/// <summary>Seventeen templates in one entry pass the importer's checks and are refused by the verification parse: TX2012 at the <c>entry</c> keyword of the produced text.</summary>
	[Fact]
	public void Convert_SeventeenTemplatesInOneEntry_ReportsTX2012FromTheVerificationParse()
	{
		// Arrange
		string legacy = HEADER_LINE + "\n" + Names(17) + ", .*, p, c\n";

		// Act
		ImportResult result = ConvertIndex(legacy);

		// Assert
		AssertRejected(result, "TX2012 3:1");
	}

	/// <summary>More entries than <c>CatalogLimits.MaxEntries</c> is TX2016 of the verification parse, at the first entry beyond the limit.</summary>
	[Fact]
	public void Convert_MoreEntriesThanTheLimit_ReportsTX2016AtTheFirstEntryBeyondIt()
	{
		// Arrange
		ImportOptions options = WithCatalogLimits(CatalogOptions.Default with { MaxEntries = 1 });

		// Act
		ImportResult result = ConvertIndex(TWO_ENTRIES, options);

		// Assert
		AssertRejected(result, "TX2016 4:1");
	}

	/// <summary>The same index is accepted when the limit equals the number of entries.</summary>
	[Fact]
	public void Convert_EntriesAtTheLimit_AreAccepted()
	{
		// Arrange
		ImportOptions options = WithCatalogLimits(CatalogOptions.Default with { MaxEntries = 2 });

		// Act
		ImportResult result = ConvertIndex(TWO_ENTRIES, options);

		// Assert
		AssertConverted(result, "catalog 1\n\nentry `p` `c` uses a\nentry `q` `d` uses b\n");
	}

	/// <summary>A command pattern longer than <c>CatalogLimits.MaxPatternChars</c> is TX0302 of the verification parse, at its opening backtick.</summary>
	[Fact]
	public void Convert_CommandLongerThanThePatternLimit_ReportsTX0302AtTheCommand()
	{
		// Arrange
		string legacy = HEADER_LINE + "\nx.textfsm, .*, p, show version\n";
		ImportOptions options = WithCatalogLimits(CatalogOptions.Default with { MaxPatternChars = 5 });

		// Act
		ImportResult result = ConvertIndex(legacy, options);

		// Assert
		AssertRejected(result, "TX0302 3:11");
	}

	/// <summary>Both patterns of an entry are checked, so both are reported.</summary>
	[Fact]
	public void Convert_BothPatternsLongerThanTheLimit_ReportsBoth()
	{
		// Arrange
		string legacy = HEADER_LINE + "\nx.textfsm, .*, platform, show version\n";
		ImportOptions options = WithCatalogLimits(CatalogOptions.Default with { MaxPatternChars = 5 });

		// Act
		ImportResult result = ConvertIndex(legacy, options);

		// Assert
		AssertRejected(result, "TX0302 3:7", "TX0302 3:18");
	}

	/// <summary>A pattern of exactly <c>MaxPatternChars</c> characters is accepted.</summary>
	[Fact]
	public void Convert_PatternsAtThePatternLimit_AreAccepted()
	{
		// Arrange
		string legacy = HEADER_LINE + "\nx.textfsm, .*, abcde, fghij\n";
		ImportOptions options = WithCatalogLimits(CatalogOptions.Default with { MaxPatternChars = 5 });

		// Act
		ImportResult result = ConvertIndex(legacy, options);

		// Assert
		AssertConverted(result, "catalog 1\n\nentry `abcde` `fghij` uses x\n");
	}

	/// <summary>The limit applies to the expanded command: the completion groups count with the text they become.</summary>
	[Fact]
	public void Convert_CommandLongerThanThePatternLimitAfterTheExpansion_ReportsTX0302()
	{
		// Arrange
		string legacy = HEADER_LINE + "\nx.textfsm, .*, p, a[[bc]]\n";
		ImportOptions options = WithCatalogLimits(CatalogOptions.Default with { MaxPatternChars = 6 });

		// Act
		ImportResult result = ConvertIndex(legacy, options);

		// Assert
		AssertRejected(result, "TX0302 3:11");
	}

	/// <summary>A platform pattern that does not compile on its own is TX2013 of the verification parse, at the platform pattern.</summary>
	[Fact]
	public void Convert_UnbalancedPlatform_ReportsTX2013AtThePlatform()
	{
		// Arrange
		string legacy = HEADER_LINE + "\nx.textfsm, .*, (p, c\n";

		// Act
		ImportResult result = ConvertIndex(legacy);

		// Assert
		AssertRejected(result, "TX2013 3:7");
		Assert.StartsWith("The platform pattern cannot be compiled (", Assert.Single(result.Diagnostics).Message, StringComparison.Ordinal);
	}

	/// <summary>A command pattern that does not compile on its own is TX2013 of the verification parse, at the command pattern.</summary>
	[Fact]
	public void Convert_UnbalancedCommand_ReportsTX2013AtTheCommand()
	{
		// Arrange
		string legacy = HEADER_LINE + "\nx.textfsm, .*, p, show (\n";

		// Act
		ImportResult result = ConvertIndex(legacy);

		// Assert
		AssertRejected(result, "TX2013 3:11");
		Assert.StartsWith("The command pattern cannot be compiled (", Assert.Single(result.Diagnostics).Message, StringComparison.Ordinal);
	}

	/// <summary>
	/// Three brackets are the completion group <c>[a</c> followed by a plain <c>]</c> (section 3.5 of docs/dev/textextract/converter-spec.md), expanded to <c>([(a)?)?]</c>, which
	/// does not compile: the verification parse reports TX2013 at the command pattern of the produced entry, the same diagnostic as the
	/// reader gives for that produced text.
	/// </summary>
	[Fact]
	public void Convert_ThreeBracketsAroundAText_ReportsTX2013AtTheCommand()
	{
		// Arrange
		string legacy = HEADER_LINE + "\nx.textfsm, .*, p, [[[a]]]\n";
		string produced = "catalog 1\n\nentry `p` `([(a)?)?]` uses x\n";

		// Act
		ImportResult result = ConvertIndex(legacy);
		CatalogParseResult parsed = TemplateCatalog.Parse(produced);

		// Assert
		AssertRejected(result, "TX2013 3:11");
		Assert.StartsWith("The command pattern cannot be compiled (", Assert.Single(result.Diagnostics).Message, StringComparison.Ordinal);
		Diagnostic[] fromReader = [.. parsed.Diagnostics];
		Diagnostic[] fromImporter = [.. result.Diagnostics];
		Assert.Equal(fromReader, fromImporter);
	}

	/// <summary>An entry that the reader drops leaves the entries around it alone: only the bad entry is reported.</summary>
	[Fact]
	public void Convert_OneBadPatternAmongGoodEntries_ReportsOnlyThatEntry()
	{
		// Arrange
		string legacy = HEADER_LINE + "\na.textfsm, .*, p, c\nb.textfsm, .*, q, (\nc.textfsm, .*, r, e\n";

		// Act
		ImportResult result = ConvertIndex(legacy);

		// Assert
		AssertRejected(result, "TX2013 4:11");
	}

	/// <summary>A legacy index at exactly <c>MaxCatalogChars</c> passes the size check; one character less allowed rejects it up front (TX0001).</summary>
	[Fact]
	public void Convert_LegacyIndexAtAndOverTheSizeLimit_IsAcceptedAndRejected()
	{
		// Arrange
		string legacy = HEADER_LINE + "\nx.textfsm, .*, p, c\n";

		// Act
		ImportResult atLimit = ConvertIndex(legacy, WithCatalogLimits(CatalogOptions.Default with { MaxCatalogChars = legacy.Length }));
		ImportResult overLimit = ConvertIndex(legacy, WithCatalogLimits(CatalogOptions.Default with { MaxCatalogChars = legacy.Length - 1 }));

		// Assert
		AssertConverted(atLimit, "catalog 1\n\nentry `p` `c` uses x\n");
		AssertRejected(overLimit, "TX0001 1:1");
		Assert.Equal(
			"The text has " + legacy.Length.ToString(CultureInfo.InvariantCulture) + " characters; the limit is " + (legacy.Length - 1).ToString(CultureInfo.InvariantCulture) + ".",
			Assert.Single(overLimit.Diagnostics).Message);
	}

	/// <summary>The size limit counts the legacy text as given, a leading byte-order mark included.</summary>
	[Fact]
	public void Convert_ByteOrderMark_CountsTowardsTheSizeLimit()
	{
		// Arrange
		string legacy = "\uFEFF" + HEADER_LINE + "\nx.textfsm, .*, p, c\n";

		// Act
		ImportResult atLimit = ConvertIndex(legacy, WithCatalogLimits(CatalogOptions.Default with { MaxCatalogChars = legacy.Length }));
		ImportResult overLimit = ConvertIndex(legacy, WithCatalogLimits(CatalogOptions.Default with { MaxCatalogChars = legacy.Length - 1 }));

		// Assert
		AssertConverted(atLimit, "catalog 1\n\nentry `p` `c` uses x\n");
		AssertRejected(overLimit, "TX0001 1:1");
	}

	/// <summary>
	/// The produced text can be longer than the legacy text (a completion expands). The verification parse applies the same limit to
	/// it, so an index that passes the size check can still fail with TX0001 at 1:1 of the produced text.
	/// </summary>
	[Fact]
	public void Convert_ProducedTextLongerThanTheLimit_ReportsTX0001FromTheVerificationParse()
	{
		// Arrange
		const string LETTERS = "abcdefghijklmnopqrstuvwxyzabcd";
		string legacy = HEADER_LINE + "\nx.textfsm, .*, p, a[[" + LETTERS + "]]\n";
		string produced = "catalog 1\n\nentry `p` `a" + Nested(LETTERS) + "` uses x\n";
		Assert.True(produced.Length > legacy.Length, "The scenario needs a produced text longer than the legacy text.");

		// Act
		ImportResult tooSmall = ConvertIndex(legacy, WithCatalogLimits(CatalogOptions.Default with { MaxCatalogChars = legacy.Length }));
		ImportResult justRight = ConvertIndex(legacy, WithCatalogLimits(CatalogOptions.Default with { MaxCatalogChars = produced.Length }));

		// Assert
		AssertRejected(tooSmall, "TX0001 1:1");
		Assert.Equal(
			"The text has " + produced.Length.ToString(CultureInfo.InvariantCulture) + " characters; the limit is " + legacy.Length.ToString(CultureInfo.InvariantCulture) + ".",
			Assert.Single(tooSmall.Diagnostics).Message);
		AssertConverted(justRight, produced);
	}

	/// <summary>With the notice the produced text is longer, and the verification parse counts the notice.</summary>
	[Fact]
	public void Convert_NoticeCountsTowardsTheSizeLimitOfTheVerificationParse()
	{
		// Arrange
		string legacy = HEADER_LINE + "\nx.textfsm, .*, p, c\n";
		ImportOptions options = WithCatalogLimits(CatalogOptions.Default with { MaxCatalogChars = legacy.Length }, includeNotice: true);

		// Act
		ImportResult result = ConvertIndex(legacy, options);

		// Assert
		AssertRejected(result, "TX0001 1:1");
	}

	/// <summary>The template limits have no part in the verification parse of an index: even an impossible <c>MaxPatternChars</c> of the templates changes nothing.</summary>
	[Fact]
	public void Convert_TemplateLimits_DoNotAffectTheVerificationOfAnIndex()
	{
		// Arrange
		ImportOptions options = Options() with { Limits = TemplateLimits.Default with { MaxPatternChars = 1, MaxNameChars = 1, MaxTemplateChars = 1 } };

		// Act
		ImportResult result = ConvertIndex(HEADER_LINE + "\nx.textfsm, .*, platform, show version\n", options);

		// Assert
		AssertConverted(result, "catalog 1\n\nentry `platform` `show version` uses x\n");
	}

	/// <summary>With the default limit an index of exactly 2,097,152 characters is converted and one character more is rejected up front, the count written in plain digits.</summary>
	[Fact]
	public void Convert_DefaultSizeLimit_AcceptsTheLimitAndRejectsOneMore()
	{
		// Arrange
		string head = HEADER_LINE + "\n#";
		string atLimit = head + new string('x', 2_097_152 - head.Length);
		string overLimit = atLimit + "x";

		// Act
		ImportResult accepted = ConvertIndex(atLimit);
		ImportResult rejected = ConvertIndex(overLimit);

		// Assert
		Assert.Equal(2_097_152, atLimit.Length);
		Assert.True(accepted.Succeeded, Harness.DiagnosticFormat.Describe(accepted.Diagnostics));
		Assert.Empty(accepted.Diagnostics);
		AssertRejected(rejected, "TX0001 1:1");
		Assert.Equal("The text has 2097153 characters; the limit is 2097152.", Assert.Single(rejected.Diagnostics).Message);
	}
}
