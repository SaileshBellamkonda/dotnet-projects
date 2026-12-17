// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using static GoldBull.Apps.Cli.TextExtract.Import.Index.IndexImportSupport;
using static GoldBull.Apps.Cli.TextExtract.Harness.DiagnosticFormat;

namespace GoldBull.Apps.Cli.TextExtract.Import.Index;

public sealed partial class IndexImportEntryTests
{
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
}
