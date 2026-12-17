// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using static GoldBull.Apps.Cli.TextExtract.Import.Index.IndexImportSupport;
using static GoldBull.Apps.Cli.TextExtract.Harness.DiagnosticFormat;

namespace GoldBull.Apps.Cli.TextExtract.Import.Index;

public sealed partial class IndexImportEntryTests
{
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
}
