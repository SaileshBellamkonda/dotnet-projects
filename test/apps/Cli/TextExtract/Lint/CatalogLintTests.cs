// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using GoldBull.Apps.Cli.TextExtract.Harness;

namespace GoldBull.Apps.Cli.TextExtract.Lint;

/// <summary>
/// Tests of <c>lint --catalog</c>: the templates of a bundle directory are linted as usual and its catalog is checked for
/// templates that no entry names (CAT001), entries that name a missing template (CAT002) and entries that can never be selected
/// (CAT003).
/// </summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class CatalogLintTests
{
	private const string TEMPLATE = "textextract 1\nfield A `\\S+`\nstate Start\n  match `{{A}}` then emit\n";

	/// <summary>A catalog that names every template, each entry reachable, gives no catalog finding; the templates are linted.</summary>
	[Fact]
	public void Run_CleanBundle_LintsTheTemplatesAndFindsNothing()
	{
		// Arrange
		using BundleWorkspace workspace = Bundle("entry `lab` `show a` uses a\nentry `lab` `show b` uses b\n", "a", "b");

		// Act
		ProbeResult result = workspace.RunWith(["lint", "--catalog", workspace.Source]);

		// Assert
		result.AssertExitCode(0);
		Assert.Equal(["linted 2 templates; 0 errors, 0 warnings, 0 infos."], result.ReportLines);
		Assert.Empty(result.StandardErrorBytes);
	}

	/// <summary>A template that no entry names is a warning at the file, also one in a folder below, which no entry can name.</summary>
	[Fact]
	public void Run_UnreferencedTemplate_WarnsAtTheFile()
	{
		// Arrange
		using BundleWorkspace workspace = Bundle("entry `lab` `show a` uses a\n", "a", "orphan");
		workspace.AddSource("old/a.textextract", TEMPLATE);

		// Act
		ProbeResult result = workspace.RunWith(["lint", "--catalog", workspace.Source]);

		// Assert
		result.AssertExitCode(0);
		Assert.Equal(
			[
				Path.Combine(workspace.Source, "old", "a.textextract") + ":0:0: Warning CAT001: No entry of the catalog names this template.",
				Path.Combine(workspace.Source, "orphan.textextract") + ":0:0: Warning CAT001: No entry of the catalog names this template.",
				"CAT001 Warning 2",
				"linted 3 templates; 0 errors, 2 warnings, 0 infos.",
			],
			result.ReportLines);
	}

	/// <summary>An entry that names a template the directory does not hold is an error at its line.</summary>
	[Fact]
	public void Run_EntryWithAMissingTemplate_IsAnError()
	{
		// Arrange
		using BundleWorkspace workspace = Bundle("entry `lab` `show a` uses a, absent\n", "a");

		// Act
		ProbeResult result = workspace.RunWith(["lint", "--catalog", workspace.Source]);

		// Assert
		result.AssertExitCode(1);
		Assert.Equal([Catalog(workspace) + ":2:0: Error CAT002: The entry names the template 'absent', which the directory does not hold."], result.ErrorLines);
		Assert.Contains("CAT002 Error 1", result.ReportLines);
	}

	/// <summary>A directory whose catalog names only missing templates is linted, not refused.</summary>
	[Fact]
	public void Run_BundleWithoutTemplates_ReportsTheMissingOnes()
	{
		// Arrange
		using BundleWorkspace workspace = Bundle("entry `lab` `show a` uses a\n");

		// Act
		ProbeResult result = workspace.RunWith(["lint", "--catalog", workspace.Source]);

		// Assert
		result.AssertExitCode(1);
		Assert.Contains("linted 0 templates; 1 errors, 0 warnings, 0 infos.", result.ReportLines);
	}

	/// <summary>
	/// An entry is reported as never selected when an earlier one has the same two patterns, or when its platform and command are
	/// plain text that an earlier entry already matches.
	/// </summary>
	[Fact]
	public void Run_ShadowedEntries_AreWarnedAbout()
	{
		// Arrange
		string entries =
			"entry `lab` `sh(ow)? ver(sion)?` uses a\n"
			+ "entry `lab` `sh(ow)? ver(sion)?` uses a\n"
			+ "entry `lab` `show version` uses a\n"
			+ "entry `(lab|prod)` `show` uses a\n"
			+ "entry `prod` `show clock` uses a\n";
		using BundleWorkspace workspace = Bundle(entries, "a");

		// Act
		ProbeResult result = workspace.RunWith(["lint", "--catalog", workspace.Source]);

		// Assert
		result.AssertExitCode(0);
		Assert.Equal(
			[
				Catalog(workspace) + ":3:0: Warning CAT003: This entry is never selected: the entry at line 2 has the same platform and command patterns.",
				Catalog(workspace) + ":4:0: Warning CAT003: This entry is never selected: the entry at line 2 matches its platform 'lab' and command 'show version' first.",
				Catalog(workspace) + ":6:0: Warning CAT003: This entry is never selected: the entry at line 5 matches its platform 'prod' and command 'show clock' first.",
				"CAT003 Warning 3",
				"linted 1 templates; 0 errors, 3 warnings, 0 infos.",
			],
			result.ReportLines);
	}

	/// <summary>
	/// An entry that can be selected is not reported, and neither is one that the check does not judge: an earlier command pattern
	/// that looks past its match may not match every longer command, so it is left out, also where it would; an entry with a pattern
	/// is not judged by a single match; an earlier entry that does not match shadows nothing.
	/// </summary>
	[Fact]
	public void Run_EntriesThatCanBeSelected_AreNotWarnedAbout()
	{
		// Arrange
		string entries =
			"entry `lab` `show ver$` uses a\n"
			+ "entry `lab` `show ver` uses a\n"
			+ "entry `lab` `show ip\\b` uses a\n"
			+ "entry `lab` `show ip` uses a\n"
			+ "entry `lab` `show (?!x)` uses a\n"
			+ "entry `lab` `show int` uses a\n"
			+ "entry `lab` `sh(ow)? route` uses a\n"
			+ "entry `lab` `sh(ow)? rout` uses a\n"
			+ "entry `prod` `show` uses a\n"
			+ "entry `test` `show` uses a\n"
			+ "entry `lab` `x(?>abc|a)b` uses a\n"
			+ "entry `lab` `xab` uses a\n"
			+ "entry `lab` `za\\z` uses a\n"
			+ "entry `lab` `za` uses a\n"
			+ "entry `lab` `zb\\Z` uses a\n"
			+ "entry `lab` `zb` uses a\n"
			+ "entry `lab` `zc \\B` uses a\n"
			+ "entry `lab` `zc ` uses a\n"
			+ "entry `lab` `y(?=(?<n>abc|a))\\k<n>b` uses a\n"
			+ "entry `lab` `yab` uses a\n"
			+ "entry `lab` `w(?(abc)abc|a)b` uses a\n"
			+ "entry `lab` `wab` uses a\n"
			+ "entry `lab` `sh` uses a\n"
			+ "entry `lab` `sh?x` uses a\n"
			+ "entry `\\(.*` `qq` uses a\n"
			+ "entry `(m|n)` `qq` uses a\n";
		using BundleWorkspace workspace = Bundle(entries, "a");

		// Act
		ProbeResult result = workspace.RunWith(["lint", "--catalog", workspace.Source]);

		// Assert
		result.AssertExitCode(0);
		Assert.Equal(["linted 1 templates; 0 errors, 0 warnings, 0 infos."], result.ReportLines);
	}

	/// <summary>A catalog file that is not UTF-8 is an error of the run, and the templates are still linted.</summary>
	[Fact]
	public void Run_CatalogThatIsNotUtf8_IsAnError()
	{
		// Arrange
		using BundleWorkspace workspace = Bundle(string.Empty, "a");
		workspace.AddSourceBytes("index.textextract-catalog", [0xFF, 0x0A]);

		// Act
		ProbeResult result = workspace.RunWith(["lint", "--catalog", workspace.Source]);

		// Assert
		result.AssertExitCode(1);
		Assert.Equal(["error: '" + Catalog(workspace) + "' is not valid UTF-8"], result.ErrorLines);
		Assert.Contains("linted 1 templates; 1 errors, 0 warnings, 0 infos.", result.ReportLines);
	}

	/// <summary>A catalog that does not read is reported with its diagnostics and the templates are still linted.</summary>
	[Fact]
	public void Run_BrokenCatalog_ReportsItsDiagnosticsAndLintsTheTemplates()
	{
		// Arrange
		using BundleWorkspace workspace = Bundle("entry `lab`\n", "a");

		// Act
		ProbeResult result = workspace.RunWith(["lint", "--catalog", workspace.Source]);

		// Assert
		result.AssertExitCode(1);
		Assert.StartsWith(Catalog(workspace) + ":2:1: Error TX2012: ", Assert.Single(result.ErrorLines), StringComparison.Ordinal);
		Assert.Contains("linted 1 templates; 1 errors, 0 warnings, 0 infos.", result.ReportLines);
	}

	/// <summary>Paths can be linted along with a catalog, ceilings count as before, and a plain lint never checks a catalog.</summary>
	[Fact]
	public void Run_CatalogWithPathsAndCeilings_KeepsPlainLintAsItWas()
	{
		// Arrange
		using BundleWorkspace workspace = Bundle("entry `lab` `show a` uses a\n", "a", "orphan");
		workspace.AddSource("../extra/dup.textextract", LintSamples.DUPLICATE_RULE);
		string extra = Path.Combine(workspace.Root, "extra");

		// Act
		ProbeResult both = workspace.RunWith(["lint", extra, "--catalog", workspace.Source, "--max-warnings", "TX0603=0"]);
		ProbeResult plain = workspace.RunWith(["lint", workspace.Source]);

		// Assert
		both.AssertExitCode(3);
		Assert.Contains("linted 3 templates; 0 errors, 2 warnings, 0 infos.", both.ReportLines);
		Assert.Contains(both.ReportLines, static line => line.Contains("CAT001", StringComparison.Ordinal));
		plain.AssertExitCode(0);
		Assert.Equal(["linted 2 templates; 0 errors, 0 warnings, 0 infos."], plain.ReportLines);
	}

	/// <summary>The catalog option takes one directory, once.</summary>
	[Fact]
	public void Run_CatalogOptionMisused_ExitsTwo()
	{
		// Arrange
		using BundleWorkspace workspace = Bundle("entry `lab` `show a` uses a\n", "a");

		// Act
		ProbeResult last = workspace.RunWith(["lint", "--catalog"]);
		ProbeResult option = workspace.RunWith(["lint", "--catalog", "--max-warnings", "TX0603=0"]);
		ProbeResult twice = workspace.RunWith(["lint", "--catalog", workspace.Source, "--catalog", workspace.Source]);

		// Assert
		BundleAssert.UsageError(last);
		BundleAssert.UsageError(option);
		BundleAssert.UsageError(twice);
		Assert.Contains("option '--catalog' needs a value", last.StandardError, StringComparison.Ordinal);
		Assert.Contains("option '--catalog' needs a value", option.StandardError, StringComparison.Ordinal);
		Assert.Contains("option '--catalog' is given more than once", twice.StandardError, StringComparison.Ordinal);
	}

	/// <summary>A catalog directory that cannot be used is a usage error.</summary>
	[Fact]
	public void Run_DirectoryWithoutCatalog_ExitsTwo()
	{
		// Arrange
		using BundleWorkspace workspace = new();
		workspace.AddSource("a.textextract", TEMPLATE);

		// Act
		ProbeResult noCatalog = workspace.RunWith(["lint", "--catalog", workspace.Source]);
		ProbeResult noDirectory = workspace.RunWith(["lint", "--catalog", Path.Combine(workspace.Source, "none")]);

		// Assert
		BundleAssert.UsageError(noCatalog);
		BundleAssert.UsageError(noDirectory);
		Assert.Contains("has no 'index.textextract-catalog' file", noCatalog.StandardError, StringComparison.Ordinal);
		Assert.Contains("the catalog directory '", noDirectory.StandardError, StringComparison.Ordinal);
	}

	private static BundleWorkspace Bundle(string entries, params string[] templates)
	{
		BundleWorkspace workspace = new();
		workspace.AddSource("index.textextract-catalog", "catalog 1\n" + entries);
		foreach (string template in templates)
		{
			workspace.AddSource(template + ".textextract", TEMPLATE);
		}

		return workspace;
	}

	private static string Catalog(BundleWorkspace workspace) => Path.Combine(workspace.Source, "index.textextract-catalog");
}
