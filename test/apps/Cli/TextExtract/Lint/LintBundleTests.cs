// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Text.RegularExpressions;
using GoldBull.Apps.Cli.TextExtract.Harness;
using Xunit.Sdk;

namespace GoldBull.Apps.Cli.TextExtract.Lint;

/// <summary>
/// The <c>lint</c> command on every bundle of templates that the repository commits (section 5 of docs/guide/textextract/cli.md): in each folder every
/// template reads without error and the command ends with exit code 0. The test pins no count of warnings; a ceiling for each code is the
/// business of the step that runs the command. The folders are the ones the test project bakes; a second check runs the same assertions over two
/// folders of its own, so that a folder in the list that is not linted is noticed.
/// </summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed partial class LintBundleTests
{
	private const string TEMPLATE_EXTENSION = ".textextract";

	private const int TIMEOUT_MINUTES = 10;

	/// <summary>No committed bundle has a template that fails to read, and the command lints every template file of each folder.</summary>
	[Fact]
	public void Run_CommittedBundle_ReportsNoErrorAndLintsEveryTemplate()
	{
		// Arrange
		IReadOnlyList<string> bundles = BundleFolders.Committed();

		// Act & Assert
		AssertLintsEveryTemplate(bundles);
	}

	/// <summary>Over two folders the command runs on each of them, and each report counts the templates of its own folder.</summary>
	[Fact]
	public void Run_TwoBundleFolders_LintsBothFolders()
	{
		// Arrange
		using BundleWorkspace workspace = new();
		workspace.AddSource("one/a.textextract", LintSamples.CLEAN);
		workspace.AddSource("two/b.textextract", LintSamples.CLEAN);
		workspace.AddSource("two/c.textextract", LintSamples.DUPLICATE_RULE);
		string[] folders = [Path.Combine(workspace.Source, "one"), Path.Combine(workspace.Source, "two")];

		// Act & Assert
		AssertLintsEveryTemplate(folders);
	}

	/// <summary>A template that fails to read in the second folder fails the check, so the second folder is not skipped.</summary>
	[Fact]
	public void Run_SecondBundleFolderWithAnError_FailsTheCheck()
	{
		// Arrange
		using BundleWorkspace workspace = new();
		workspace.AddSource("one/a.textextract", LintSamples.CLEAN);
		workspace.AddSource("two/b.textextract", LintSamples.INVALID_PATTERN);
		string[] folders = [Path.Combine(workspace.Source, "one"), Path.Combine(workspace.Source, "two")];

		// Act
		XunitException failure = Assert.ThrowsAny<XunitException>(() => AssertLintsEveryTemplate(folders));

		// Assert
		Assert.Contains("exit code", failure.Message, StringComparison.OrdinalIgnoreCase);
	}

	private static void AssertLintsEveryTemplate(IReadOnlyList<string> bundles)
	{
		Assert.NotEmpty(bundles);
		foreach (string bundle in bundles)
		{
			int templates = Directory.EnumerateFiles(bundle, "*", SearchOption.AllDirectories).Count(static file => file.EndsWith(TEMPLATE_EXTENSION, StringComparison.Ordinal));

			ProbeResult result = ConverterProbe.Run(["lint", bundle], timeout: TimeSpan.FromMinutes(TIMEOUT_MINUTES));

			result.AssertExitCode(0);
			Assert.Empty(result.StandardErrorBytes);
			Assert.True(templates > 0, $"The bundle '{bundle}' holds no template.");
			Match summary = SummaryLine().Match(result.ReportLines[^1]);
			Assert.True(summary.Success, "The last line is not the summary: " + result.ReportLines[^1]);
			Assert.Equal(Texts.Inv(templates), summary.Groups["templates"].Value);
			Assert.Equal("0", summary.Groups["errors"].Value);
			Assert.DoesNotContain(result.ReportLines, static line => line.Contains(": Error ", StringComparison.Ordinal));
		}
	}

	[GeneratedRegex(@"^linted (?<templates>\d+) templates; (?<errors>\d+) errors, (?<warnings>\d+) warnings, (?<infos>\d+) infos\.$", RegexOptions.CultureInvariant)]
	private static partial Regex SummaryLine();
}
