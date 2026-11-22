// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Apps.Cli.TextExtract.Harness;

/// <summary>The bundle that the converter writes for the collection of <see cref="BundleWorkspace.AddMinimalCollection(string)"/>.</summary>
internal static class MinimalBundle
{
	/// <summary>The report of a successful run on the minimal collection.</summary>
	internal const string SUMMARY = "converted 1 templates and 1 index entries; 0 errors, 0 warnings, 0 infos.";

	/// <summary>Builds the files that a run on the minimal collection writes.</summary>
	/// <param name="prefix">The value of <c>--source-prefix</c> (with the default, <see cref="SampleTexts.DEFAULT_PREFIX"/>).</param>
	/// <param name="tag">The release tag.</param>
	/// <returns>The expected files: name and text.</returns>
	internal static IReadOnlyDictionary<string, string> Expected(string prefix, string tag)
	{
		ArgumentNullException.ThrowIfNull(prefix);
		ArgumentNullException.ThrowIfNull(tag);
		return new Dictionary<string, string>
		{
			["LICENSE"] = SampleTexts.LICENSE_TEXT,
			["NTC_TEMPLATES_VERSION"] = tag + "\n",
			["a.textextract"] = SampleTexts.ConvertedTemplate(prefix + "a.textfsm", tag, SampleTexts.GoodBody()),
			["index.textextract-catalog"] = SampleTexts.ConvertedCatalog(prefix + "index", tag, SampleTexts.CatalogBody("a")),
		};
	}

	/// <summary>Fails unless the run succeeded with the report of the minimal collection and the output directory holds exactly its bundle.</summary>
	/// <param name="result">The result of the run.</param>
	/// <param name="workspace">The workspace of the run.</param>
	/// <param name="prefix">The value of <c>--source-prefix</c>.</param>
	/// <param name="tag">The release tag.</param>
	internal static void AssertBundle(ProbeResult result, BundleWorkspace workspace, string prefix, string tag)
	{
		ArgumentNullException.ThrowIfNull(result);
		ArgumentNullException.ThrowIfNull(workspace);
		result.AssertExitCode(0);
		string[] report = [SUMMARY];
		Assert.Equal(report, result.ReportLines);
		BundleAssert.Files(workspace.SnapshotOutput(), Expected(prefix, tag));
	}
}
