// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using GoldBull.Apps.Cli.TextExtract.Harness;

namespace GoldBull.Apps.Cli.TextExtract.Lint;

/// <summary>
/// The one in-process test of the <c>lint</c> command: a run that is cancelled ends like a cancelled <c>convert</c> run (section 5 of
/// docs/guide/textextract/cli.md). The interrupt of the real program is the cancellation of the token, which a started process cannot be given,
/// so the application is called directly with a token that is already cancelled.
/// </summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class LintCancellationTests
{
	/// <summary>A cancelled run prints one line on standard error, nothing on standard output, and ends with exit code 130.</summary>
	[Fact]
	public void Run_CancelledToken_ExitsWithTheCancelledCodeAndPrintsNoReport()
	{
		// Arrange
		using BundleWorkspace workspace = new();
		workspace.AddSource("a.textextract", LintSamples.DUPLICATE_RULE);
		workspace.AddSource("b.textextract", LintSamples.DUPLICATE_RULE);
		using MemoryStream standardOutput = new();
		using MemoryStream standardError = new();
		using CancellationTokenSource cancellation = new();
		cancellation.Cancel();

		// Act
		int exitCode = ConverterApplication.Run(["lint", workspace.Source], standardOutput, standardError, cancellation.Token);

		// Assert
		Assert.Equal(ExitCodes.CANCELLED, exitCode);
		Assert.Empty(standardOutput.ToArray());
		Assert.Equal("error: cancelled\n", Texts.StrictUtf8(standardError.ToArray()));
	}

	/// <summary>The same application call without a cancellation lints and ends with exit code 0, so the test above does not pass for another reason.</summary>
	[Fact]
	public void Run_TokenNotCancelled_LintsInProcess()
	{
		// Arrange
		using BundleWorkspace workspace = new();
		workspace.AddSource("a.textextract", LintSamples.DUPLICATE_RULE);
		using MemoryStream standardOutput = new();
		using MemoryStream standardError = new();

		// Act
		int exitCode = ConverterApplication.Run(["lint", workspace.Source], standardOutput, standardError, TestContext.Current.CancellationToken);

		// Assert
		Assert.Equal(ExitCodes.SUCCESS, exitCode);
		Assert.Empty(standardError.ToArray());
		Assert.EndsWith(LintSamples.Summary(1, 0, 1, 0) + "\n", Texts.StrictUtf8(standardOutput.ToArray()), StringComparison.Ordinal);
	}
}
