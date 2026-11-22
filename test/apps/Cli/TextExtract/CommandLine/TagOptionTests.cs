// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using GoldBull.Apps.Cli.TextExtract.Harness;

namespace GoldBull.Apps.Cli.TextExtract.CommandLine;

/// <summary>
/// Tests of the release tag (section 4 of docs/dev/textextract/converter-spec.md): <c>--tag</c> is used as given; without it the tag is the first line of
/// <c>NTC_TEMPLATES_VERSION</c> in the source directory with the blanks at both ends removed. The tag appears in every notice and, followed
/// by a line feed, as the file <c>NTC_TEMPLATES_VERSION</c> of the bundle.
/// </summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class TagOptionTests
{
	/// <summary>Gets the labels of the version files that hold the tag <c>v1.2.3</c> in their first line.</summary>
	public static TheoryData<string> VersionFilesWithTheTag => new()
	{
		"no-line-end",
		"line-feed",
		"carriage-return-line-feed",
		"blanks-around",
		"tabs-around-and-crlf",
		"more-lines",
		"more-lines-crlf",
		"second-line-is-another-tag",
	};

	/// <summary>Gets tags that <c>--tag</c> accepts: no blank at either end, no control character.</summary>
	public static TheoryData<string> ValidTags => new()
	{
		"v1",
		"9.3.0",
		"v1.2.3-beta+build.5",
		"release candidate 1",
		"v1-é",
		"日本",
	};

	/// <summary>The tag of the version file is its first line without the blanks at both ends and without the line terminator.</summary>
	/// <param name="label">Which content of the version file to use.</param>
	[Theory]
	[MemberData(nameof(VersionFilesWithTheTag))]
	public void Run_NoTagOption_UsesTheTrimmedFirstLineOfTheVersionFile(string label)
	{
		// Arrange
		using BundleWorkspace workspace = new();
		workspace.AddMinimalCollection(VersionFileText(label));

		// Act
		ProbeResult result = workspace.Run();

		// Assert
		MinimalBundle.AssertBundle(result, workspace, SampleTexts.DEFAULT_PREFIX, "v1.2.3");
	}

	/// <summary>A tag given with <c>--tag</c> replaces the version file in the notices and in the written version file.</summary>
	[Fact]
	public void Run_TagOption_OverridesTheVersionFile()
	{
		// Arrange
		using BundleWorkspace workspace = new();
		workspace.AddMinimalCollection("v1.2.3\n");

		// Act
		ProbeResult result = workspace.Run("--tag", "v2.0.0-rc.1");

		// Assert
		MinimalBundle.AssertBundle(result, workspace, SampleTexts.DEFAULT_PREFIX, "v2.0.0-rc.1");
	}

	/// <summary>With <c>--tag</c> the version file is not needed: the bundle still gets its own version file.</summary>
	[Fact]
	public void Run_TagOptionWithoutVersionFile_UsesTheTagAndWritesTheVersionFile()
	{
		// Arrange
		using BundleWorkspace workspace = new();
		workspace.AddMinimalCollection();
		workspace.RemoveSource("NTC_TEMPLATES_VERSION");

		// Act
		ProbeResult result = workspace.Run("--tag", "v3");

		// Assert
		MinimalBundle.AssertBundle(result, workspace, SampleTexts.DEFAULT_PREFIX, "v3");
	}

	/// <summary>With <c>--tag</c> the version file is not read, so an unusable one does not matter.</summary>
	[Fact]
	public void Run_TagOptionWithEmptyVersionFile_IgnoresTheVersionFile()
	{
		// Arrange
		using BundleWorkspace workspace = new();
		workspace.AddMinimalCollection(string.Empty);

		// Act
		ProbeResult result = workspace.Run("--tag", "v5");

		// Assert
		MinimalBundle.AssertBundle(result, workspace, SampleTexts.DEFAULT_PREFIX, "v5");
	}

	/// <summary>Any tag without blanks at either end and without control characters is accepted and written as given.</summary>
	/// <param name="tag">The tag.</param>
	[Theory]
	[MemberData(nameof(ValidTags))]
	public void Run_ValidTagOption_IsWrittenAsGivenInEveryNotice(string tag)
	{
		// Arrange
		using BundleWorkspace workspace = new();
		workspace.AddMinimalCollection();

		// Act
		ProbeResult result = workspace.Run("--tag", tag);

		// Assert
		MinimalBundle.AssertBundle(result, workspace, SampleTexts.DEFAULT_PREFIX, tag);
	}

	/// <summary>The options may come in either order.</summary>
	[Fact]
	public void Run_TagAndSourcePrefixInEitherOrder_GiveTheSameBundle()
	{
		// Arrange
		using BundleWorkspace workspace = new();
		workspace.AddMinimalCollection();

		// Act
		ProbeResult tagFirst = workspace.Run("--tag", "v7", "--source-prefix", "up/");
		TreeSnapshot tagFirstOutput = workspace.SnapshotOutput();
		ProbeResult prefixFirst = workspace.Run("--source-prefix", "up/", "--tag", "v7");

		// Assert
		MinimalBundle.AssertBundle(tagFirst, workspace, "up/", "v7");
		tagFirstOutput.AssertSameAs(workspace.SnapshotOutput(), "The output directory of the second order");
		Assert.Equal(tagFirst.StandardOutputBytes, prefixFirst.StandardOutputBytes);
	}

	private static string VersionFileText(string label)
	{
		return label switch
		{
			"no-line-end" => "v1.2.3",
			"line-feed" => "v1.2.3\n",
			"carriage-return-line-feed" => "v1.2.3\r\n",
			"blanks-around" => "  v1.2.3 \t \n",
			"tabs-around-and-crlf" => "\tv1.2.3\t\r\n",
			"more-lines" => "v1.2.3\nsecond line\nthird\n",
			"more-lines-crlf" => "v1.2.3\r\nsecond line\r\n",
			"second-line-is-another-tag" => "v1.2.3\nv9.9.9\n",
			_ => throw new ArgumentOutOfRangeException(nameof(label), label, "Unknown case."),
		};
	}
}
