// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using GoldBull.Apps.Cli.TextExtract.Harness;

namespace GoldBull.Apps.Cli.TextExtract.CommandLine;

/// <summary>
/// Tests of <c>--source-prefix</c> (section 4 of docs/dev/textextract/converter-spec.md): the text put before a file name to form <c>SourcePath</c>, the path of the legacy file
/// inside the upstream release, as it appears in the first line of every notice. Default <c>ntc_templates/templates/</c>.
/// </summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class SourcePrefixTests
{
	/// <summary>Gets prefixes that are accepted: empty, or ending with a slash and without a leading blank or a control character.</summary>
	public static TheoryData<string> ValidPrefixes => new()
	{
		string.Empty,
		"x/",
		"custom/dir/",
		"a/b/c/",
		"my dir/",
		"release v1/templates/",
	};

	/// <summary>The default prefix is the place of the template directory in a release of the collection.</summary>
	[Fact]
	public void Run_NoSourcePrefixOption_UsesTheDefaultUpstreamPrefix()
	{
		// Arrange
		using BundleWorkspace workspace = new();
		workspace.AddMinimalCollection();

		// Act
		ProbeResult result = workspace.Run();

		// Assert
		MinimalBundle.AssertBundle(result, workspace, "ntc_templates/templates/", SampleTexts.DEFAULT_TAG);
		Assert.StartsWith(
			"# Converted from ntc_templates/templates/a.textfsm of the ntc-templates project, release v1.2.3.\n",
			workspace.SnapshotOutput().TextOf("a.textextract"),
			StringComparison.Ordinal);
		Assert.StartsWith(
			"# Converted from ntc_templates/templates/index of the ntc-templates project, release v1.2.3.\n",
			workspace.SnapshotOutput().TextOf("index.textextract-catalog"),
			StringComparison.Ordinal);
	}

	/// <summary>The prefix is put before the file name in the notice of every template and before <c>index</c> in the notice of the catalog.</summary>
	/// <param name="prefix">The prefix.</param>
	[Theory]
	[MemberData(nameof(ValidPrefixes))]
	public void Run_ValidSourcePrefix_FormsTheSourcePathOfEveryNotice(string prefix)
	{
		// Arrange
		using BundleWorkspace workspace = new();
		workspace.AddMinimalCollection();
		workspace.AddSource("b-detail.textfsm", SampleTexts.GoodLegacy("B", "b"));

		// Act
		ProbeResult result = workspace.Run("--source-prefix", prefix);

		// Assert
		result.AssertExitCode(0);
		TreeSnapshot output = workspace.SnapshotOutput();
		Assert.Equal(
			SampleTexts.ConvertedTemplate(prefix + "a.textfsm", SampleTexts.DEFAULT_TAG, SampleTexts.GoodBody()),
			output.TextOf("a.textextract"));
		Assert.Equal(
			SampleTexts.ConvertedTemplate(prefix + "b-detail.textfsm", SampleTexts.DEFAULT_TAG, SampleTexts.GoodBody("B", "b")),
			output.TextOf("b-detail.textextract"));
		Assert.Equal(
			SampleTexts.ConvertedCatalog(prefix + "index", SampleTexts.DEFAULT_TAG, SampleTexts.CatalogBody("a")),
			output.TextOf("index.textextract-catalog"));
	}

	/// <summary>The prefix changes the notices and nothing else of the report or of the other files.</summary>
	[Fact]
	public void Run_SourcePrefix_DoesNotChangeTheReportOrTheOtherFiles()
	{
		// Arrange
		using BundleWorkspace workspace = new();
		WorkedExample.Populate(workspace);

		// Act
		ProbeResult result = workspace.Run("--source-prefix", "elsewhere/");

		// Assert
		result.AssertExitCode(0);
		Assert.Equal(WorkedExample.ExpectedReport, result.ReportLines);
		TreeSnapshot output = workspace.SnapshotOutput();
		Assert.Equal(WorkedExample.ExpectedOutput["LICENSE"], output.TextOf("LICENSE"));
		Assert.Equal(WorkedExample.ExpectedOutput["NTC_TEMPLATES_VERSION"], output.TextOf("NTC_TEMPLATES_VERSION"));
		Assert.Equal(
			WorkedExample.ExpectedOutput["cisco_show_a.textextract"].Replace("ntc_templates/templates/", "elsewhere/", StringComparison.Ordinal),
			output.TextOf("cisco_show_a.textextract"));
	}
}
