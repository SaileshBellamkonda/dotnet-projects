// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using GoldBull.Apps.Cli.TextExtract.Harness;

namespace GoldBull.Apps.Cli.TextExtract.Bundle;

/// <summary>
/// Tests of what a successful run does to an existing output directory (section 4 of docs/dev/textextract/converter-spec.md): it deletes the files an earlier run could have
/// written (names ending <c>.textextract</c>, the catalog file, <c>LICENSE</c>, <c>NTC_TEMPLATES_VERSION</c>), writes the new files over
/// them, and leaves files of other names alone; the output directory is created when it does not exist.
/// </summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class StaleFileTests
{
	/// <summary>
	/// A template that disappeared from the collection disappears from the bundle, the files of the new run replace the old ones
	/// completely (an old file longer than the new one leaves no tail), and files of other names stay with their bytes.
	/// </summary>
	[Fact]
	public void Run_OverAnEarlierBundle_DeletesStaleFilesReplacesTheOthersAndLeavesOtherNamesAlone()
	{
		// Arrange
		using BundleWorkspace workspace = new();
		workspace.AddMinimalCollection();
		workspace.AddPreviousBundle();
		workspace.AddOutput("x.textextract.bak", "backup\n");
		workspace.AddOutput("sub/inner.textextract", "inner\n");
		workspace.AddOutput("sub/other.txt", "other\n");
		TreeSnapshot before = workspace.SnapshotOutput();

		// Act
		ProbeResult result = workspace.Run();

		// Assert
		result.AssertExitCode(0);
		Dictionary<string, string> expected = new(MinimalBundle.Expected(SampleTexts.DEFAULT_PREFIX, SampleTexts.DEFAULT_TAG))
		{
			["notes.txt"] = "my notes\n",
			["README.md"] = "readme\n",
			["x.textextract.bak"] = "backup\n",
			["sub/inner.textextract"] = "inner\n",
			["sub/other.txt"] = "other\n",
		};
		TreeSnapshot after = workspace.SnapshotOutput();
		Assert.Contains("gone.textextract", before.Paths);
		BundleAssert.Files(after, expected, ["sub"]);
	}

	/// <summary>The output directory is created when it does not exist, with its missing parents.</summary>
	[Fact]
	public void Run_OutputDirectoryThatDoesNotExist_IsCreatedWithItsParents()
	{
		// Arrange
		using BundleWorkspace workspace = new();
		workspace.AddMinimalCollection();
		string output = Path.Combine(workspace.Root, "deep", "er", "out");

		// Act
		ProbeResult result = workspace.RunWith(["convert", workspace.Source, output]);

		// Assert
		result.AssertExitCode(0);
		BundleAssert.Files(TreeSnapshot.Take(output), MinimalBundle.Expected(SampleTexts.DEFAULT_PREFIX, SampleTexts.DEFAULT_TAG));
	}

	/// <summary>An existing but empty output directory is used as it is.</summary>
	[Fact]
	public void Run_EmptyOutputDirectory_ReceivesTheBundle()
	{
		// Arrange
		using BundleWorkspace workspace = new();
		workspace.AddMinimalCollection();
		workspace.AddOutputDirectory(string.Empty);

		// Act
		ProbeResult result = workspace.Run();

		// Assert
		MinimalBundle.AssertBundle(result, workspace, SampleTexts.DEFAULT_PREFIX, SampleTexts.DEFAULT_TAG);
	}

	/// <summary>
	/// A successful run over a collection that has fewer templates than the earlier bundle: the earlier bundle of the worked example is
	/// reduced to the files of the collection.
	/// </summary>
	[Fact]
	public void Run_CollectionThatLostTemplates_RemovesTheirFilesFromTheBundle()
	{
		// Arrange
		using BundleWorkspace workspace = new();
		WorkedExample.Populate(workspace);
		ProbeResult first = workspace.Run();
		first.AssertExitCode(0);
		workspace.RemoveSource("cisco_show_b.textfsm");
		workspace.RemoveSource("cisco_show_a-detail.textfsm");
		workspace.AddSource(
			"index",
			Texts.Lines(
				SampleTexts.INDEX_HEADER,
				"cisco_show_a.textfsm, .*, cisco_ios, sh[[ow]] a"));

		// Act
		ProbeResult second = workspace.Run();

		// Assert
		second.AssertExitCode(0);
		Assert.Equal(
			["LICENSE", "NTC_TEMPLATES_VERSION", "cisco_show_a.textextract", "index.textextract-catalog"],
			workspace.SnapshotOutput().Paths.ToArray());
		Assert.Equal(
			SampleTexts.ConvertedCatalog("ntc_templates/templates/index", "v1.2.3", "catalog 1", string.Empty, "entry `cisco_ios` `sh(o(w)?)? a` uses cisco_show_a"),
			workspace.SnapshotOutput().TextOf("index.textextract-catalog"));
	}
}
