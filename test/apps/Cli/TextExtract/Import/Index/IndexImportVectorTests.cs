// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using static GoldBull.Apps.Cli.TextExtract.Import.Index.IndexImportSupport;
using static GoldBull.Apps.Cli.TextExtract.Harness.DiagnosticFormat;

namespace GoldBull.Apps.Cli.TextExtract.Import.Index;

/// <summary>
/// The vectors of Appendix E.6 that concern the index importer (E.TX3101.a to E.TX3106.b, E.IMPORT-5, and the index vectors of
/// the brace rewrite E.TX3051.c and E.TX3051.g), each with its id in the name of the test.
/// </summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class IndexImportVectorTests
{
	/// <summary>E.TX3101.a: a header without the <c>Command</c> column is TX3101 at 1:1, and the entry line is not examined as a header.</summary>
	[Fact]
	public void Convert_ETX3101a_HeaderWithoutCommand_FailsWithTX3101()
	{
		// Arrange
		string legacy = Legacy("""
			Template, Hostname, Platform
			x.textfsm, .*, p, c
			""");

		// Act
		ImportResult result = ConvertIndex(legacy);

		// Assert
		AssertRejected(result, "TX3101 1:1");
	}

	/// <summary>E.TX3101.b: an index with only a comment has no header; TX3101 at 1:1.</summary>
	[Fact]
	public void Convert_ETX3101b_OnlyAComment_FailsWithTX3101()
	{
		// Arrange
		string legacy = Legacy("""
			# only a comment
			""");

		// Act
		ImportResult result = ConvertIndex(legacy);

		// Assert
		AssertRejected(result, "TX3101 1:1");
	}

	/// <summary>E.TX3101.c: an entry line where the header should be is reported and consumed; it is not also read as an entry (no TX3102).</summary>
	[Fact]
	public void Convert_ETX3101c_EntryLineInPlaceOfTheHeader_IsConsumedAndNotReadAsAnEntry()
	{
		// Arrange
		string legacy = Legacy("""
			x.textfsm, .*, p
			x.textfsm, .*, p, c
			""");

		// Act
		ImportResult result = ConvertIndex(legacy);

		// Assert
		AssertRejected(result, "TX3101 1:1");
	}

	/// <summary>E.TX3102: an entry with three fields is TX3102 at its line.</summary>
	[Fact]
	public void Convert_ETX3102_EntryWithThreeFields_FailsWithTX3102()
	{
		// Arrange
		string legacy = Legacy("""
			Template, Hostname, Platform, Command
			x.textfsm, .*, p
			""");

		// Act
		ImportResult result = ConvertIndex(legacy);

		// Assert
		AssertRejected(result, "TX3102 2:1");
	}

	/// <summary>E.TX3103: a hostname other than the match-all patterns is TX3103.</summary>
	[Fact]
	public void Convert_ETX3103_HostnameFilter_FailsWithTX3103()
	{
		// Arrange
		string legacy = Legacy("""
			Template, Hostname, Platform, Command
			x.textfsm, core-.*, p, c
			""");

		// Act
		ImportResult result = ConvertIndex(legacy);

		// Assert
		AssertRejected(result, "TX3103 2:1");
	}

	/// <summary>E.TX3104: a template name with a blank in it is TX3104.</summary>
	[Fact]
	public void Convert_ETX3104_TemplateNameWithABlank_FailsWithTX3104()
	{
		// Arrange
		string legacy = Legacy("""
			Template, Hostname, Platform, Command
			bad name.textfsm, .*, p, c
			""");

		// Act
		ImportResult result = ConvertIndex(legacy);

		// Assert
		AssertRejected(result, "TX3104 2:1");
	}

	/// <summary>E.TX3104.b: a template name of 129 characters is TX3104 (the limit is 128).</summary>
	[Fact]
	public void Convert_ETX3104b_TemplateNameOf129Characters_FailsWithTX3104()
	{
		// Arrange
		string legacy = "Template, Hostname, Platform, Command\n" + new string('n', 129) + ".textfsm, .*, p, c\n";

		// Act
		ImportResult result = ConvertIndex(legacy);

		// Assert
		AssertRejected(result, "TX3104 2:1");
	}

	/// <summary>E.TX3105.a: an unclosed <c>[[</c> is TX3105.</summary>
	[Fact]
	public void Convert_ETX3105a_UnclosedCompletionGroup_FailsWithTX3105()
	{
		// Arrange
		string legacy = Legacy("""
			Template, Hostname, Platform, Command
			x.textfsm, .*, p, sh[[ow
			""");

		// Act
		ImportResult result = ConvertIndex(legacy);

		// Assert
		AssertRejected(result, "TX3105 2:1");
	}

	/// <summary>E.TX3105.b: an empty <c>[[]]</c> group is TX3105.</summary>
	[Fact]
	public void Convert_ETX3105b_EmptyCompletionGroup_FailsWithTX3105()
	{
		// Arrange
		string legacy = Legacy("""
			Template, Hostname, Platform, Command
			x.textfsm, .*, p, sh[[]]
			""");

		// Act
		ImportResult result = ConvertIndex(legacy);

		// Assert
		AssertRejected(result, "TX3105 2:1");
	}

	/// <summary>E.TX3105.c: a <c>]]</c> that closes nothing is the same error as an unclosed <c>[[</c>.</summary>
	[Fact]
	public void Convert_ETX3105c_ClosingBracketsWithoutOpening_FailsWithTX3105()
	{
		// Arrange
		string legacy = Legacy("""
			Template, Hostname, Platform, Command
			x.textfsm, .*, p, sh]]ow
			""");

		// Act
		ImportResult result = ConvertIndex(legacy);

		// Assert
		AssertRejected(result, "TX3105 2:1");
	}

	/// <summary>E.TX3106: an untranslatable construct in the command pattern is TX3106.</summary>
	[Fact]
	public void Convert_ETX3106_NamedGroupInTheCommand_FailsWithTX3106()
	{
		// Arrange
		string legacy = Legacy("""
			Template, Hostname, Platform, Command
			x.textfsm, .*, p, show (?P<v>\S+)
			""");

		// Act
		ImportResult result = ConvertIndex(legacy);

		// Assert
		AssertRejected(result, "TX3106 2:1");
	}

	/// <summary>E.TX3106.b: both patterns are untranslatable; the platform pattern is examined first and only one diagnostic is reported.</summary>
	[Fact]
	public void Convert_ETX3106b_BothPatternsUntranslatable_ReportsTheEntryOnce()
	{
		// Arrange
		string legacy = Legacy("""
			Template, Hostname, Platform, Command
			x.textfsm, .*, (?P<a>x), show (?P<v>\S+)
			""");

		// Act
		ImportResult result = ConvertIndex(legacy);

		// Assert
		AssertRejected(result, "TX3106 2:1");
		Assert.StartsWith("The platform pattern uses ", Assert.Single(result.Diagnostics).Message, StringComparison.Ordinal);
	}

	/// <summary>E.IMPORT-5: an index longer than <c>CatalogLimits.MaxCatalogChars</c> is rejected up front with TX0001 at 1:1, although its header is defective too.</summary>
	[Fact]
	public void Convert_EImport5_IndexOverTheSizeLimit_FailsWithOnlyTX0001()
	{
		// Arrange
		string legacy = Legacy("""
			Template, Hostname, Platform
			x.textfsm, .*, p, c
			""");
		ImportOptions options = Options() with { CatalogLimits = CatalogOptions.Default with { MaxCatalogChars = 20 } };

		// Act
		ImportResult result = ConvertIndex(legacy, options);

		// Assert
		AssertRejected(result, "TX0001 1:1");
		Assert.Equal(
			"The text has " + legacy.Length.ToString(CultureInfo.InvariantCulture) + " characters; the limit is 20.",
			Assert.Single(result.Diagnostics).Message);
	}

	/// <summary>E.TX3051.c: <c>{,3}</c> in a command pattern is rewritten to <c>{0,3}</c> and reported as information at the legacy line.</summary>
	[Fact]
	public void Convert_ETX3051c_BraceQuantifierInTheCommand_IsRewrittenAndReported()
	{
		// Arrange
		string legacy = Legacy("""
			Template, Hostname, Platform, Command
			x.textfsm, .*, p, show a{,3}
			""");

		// Act
		ImportResult result = ConvertIndex(legacy);

		// Assert
		AssertConverted(result, Legacy("""
			catalog 1

			entry `p` `show a{0,3}` uses x
			"""), "TX3051 2:1");
		Assert.Equal(DiagnosticSeverity.Info, Assert.Single(result.Diagnostics).Severity);
	}

	/// <summary>E.TX3051.g: only a <c>{,m}</c> outside a character class of the command pattern is rewritten and reported.</summary>
	[Fact]
	public void Convert_ETX3051g_BraceQuantifierOutsideAClass_IsRewrittenAndTheOneInsideStays()
	{
		// Arrange
		string legacy = Legacy("""
			Template, Hostname, Platform, Command
			x.textfsm, .*, p, show [b{,3}]x{,2}
			""");

		// Act
		ImportResult result = ConvertIndex(legacy);

		// Assert
		AssertConverted(result, Legacy("""
			catalog 1

			entry `p` `show [b{,3}]x{0,2}` uses x
			"""), "TX3051 2:1");
	}

	/// <summary>The conversion of E.TX3051.c with the notice is the notice and the same body, and the info diagnostic keeps its legacy line.</summary>
	[Fact]
	public void Convert_ETX3051c_WithTheNotice_KeepsTheLegacyLineOfTheDiagnostic()
	{
		// Arrange
		string legacy = Legacy("""
			Template, Hostname, Platform, Command
			x.textfsm, .*, p, show a{,3}
			""");

		// Act
		ImportResult result = ConvertIndex(legacy, Options(includeNotice: true));

		// Assert
		Assert.True(result.Succeeded);
		Assert.EndsWith("\ncatalog 1\n\nentry `p` `show a{0,3}` uses x\n", result.Text, StringComparison.Ordinal);
		Assert.Equal(["TX3051 2:1"], Render(result.Diagnostics));
	}
}
