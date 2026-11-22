// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using GoldBull.Apps.Cli.TextExtract.Harness;

namespace GoldBull.Apps.Cli.TextExtract.CommandLine;

/// <summary>
/// Tests of every usage error of the <c>convert</c> command (section 4 of docs/dev/textextract/converter-spec.md): exit code 2, one line on standard error, and nothing written
/// or deleted, neither in the output directory nor in the source directory. A missing or unknown command word is a usage error of the application, shared with
/// the <c>lint</c> command, and is tested here with the others; the usage errors of <c>lint</c> are in <see cref="LintUsageErrorTests"/>.
/// </summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class UsageErrorTests
{
	/// <summary>Gets the labels of the command-line errors of check 1: unknown or repeated option, option without value, missing or surplus argument.</summary>
	public static TheoryData<string> CommandLineErrors =>
	new()
	{
		"unknown-option",
		"unknown-option-with-value",
		"repeated-tag",
		"repeated-tag-with-the-same-value",
		"repeated-source-prefix",
		"tag-without-value",
		"source-prefix-without-value",
		"no-arguments",
		"command-word-alone",
		"output-directory-missing",
		"surplus-argument",
		"unknown-command-word",
		"command-word-in-the-wrong-case",
		"no-command-word-but-the-directories",
	};

	/// <summary>Gets the labels of the tags that are refused: empty, with blanks at either end or with a control character.</summary>
	public static TheoryData<string> InvalidTags =>
	new()
	{
		"empty",
		"leading-space",
		"trailing-space",
		"leading-tab",
		"trailing-tab",
		"inner-tab",
		"inner-line-feed",
		"inner-carriage-return",
		"inner-control-01",
		"inner-delete",
		"inner-next-line",
	};

	/// <summary>Gets the labels of the version files that give no usable tag.</summary>
	public static TheoryData<string> UnusableVersionFiles =>
	new()
	{
		"empty-file",
		"line-feed-only",
		"blanks-only",
		"blank-first-line-then-a-tag",
		"control-character-in-the-first-line",
		"tab-inside-the-first-line",
	};

	/// <summary>Gets the labels of the prefixes that are refused: not empty and not ending with a slash, or breaking the rules of a source path.</summary>
	public static TheoryData<string> InvalidPrefixes =>
	new()
	{
		"no-trailing-slash",
		"slash-in-the-middle-only",
		"trailing-blank-after-slash",
		"leading-space",
		"leading-tab",
		"control-character",
	};

	/// <summary>Gets the labels of the byte sequences that are not valid UTF-8.</summary>
	public static TheoryData<string> InvalidUtf8Sequences =>
	new()
	{
		"lone-continuation-byte",
		"byte-ff",
		"overlong-nul",
		"truncated-three-byte-sequence-at-end",
		"encoded-surrogate",
		"invalid-second-byte",
	};

	/// <summary>Every command-line error is a usage error and changes nothing in an existing output directory or in the source directory.</summary>
	/// <param name="label">Which command line to use.</param>
	[Theory]
	[MemberData(nameof(CommandLineErrors))]
	public void Run_CommandLineError_ExitsTwoWithOneErrorLineAndChangesNothing(string label)
	{
		// Arrange
		using BundleWorkspace workspace = new();
		workspace.AddMinimalCollection();
		workspace.AddPreviousBundle();
		TreeSnapshot sourceBefore = workspace.SnapshotSource();
		TreeSnapshot outputBefore = workspace.SnapshotOutput();

		// Act
		ProbeResult result = workspace.RunWith(ArgumentsFor(label, workspace));

		// Assert
		BundleAssert.UsageError(result);
		outputBefore.AssertSameAs(workspace.SnapshotOutput(), "The output directory");
		sourceBefore.AssertSameAs(workspace.SnapshotSource(), "The source directory");
	}

	/// <summary>A command-line error does not even create an output directory that does not exist.</summary>
	/// <param name="label">Which command line to use.</param>
	[Theory]
	[MemberData(nameof(CommandLineErrors))]
	public void Run_CommandLineErrorWithoutOutputDirectory_CreatesNothing(string label)
	{
		// Arrange
		using BundleWorkspace workspace = new();
		workspace.AddMinimalCollection();
		TreeSnapshot sourceBefore = workspace.SnapshotSource();

		// Act
		ProbeResult result = workspace.RunWith(ArgumentsFor(label, workspace));

		// Assert
		BundleAssert.UsageError(result);
		Assert.False(Directory.Exists(workspace.Output) || File.Exists(workspace.Output), "The output directory was created.");
		sourceBefore.AssertSameAs(workspace.SnapshotSource(), "The source directory");
	}

	/// <summary>A source directory that does not exist is a usage error.</summary>
	[Fact]
	public void Run_SourceDirectoryMissing_ExitsTwoAndChangesNothing()
	{
		// Arrange
		using BundleWorkspace workspace = new();
		workspace.AddPreviousBundle();
		TreeSnapshot outputBefore = workspace.SnapshotOutput();
		string missing = Path.Combine(workspace.Root, "no-such-directory");

		// Act
		ProbeResult result = workspace.RunWith(["convert", missing, workspace.Output]);

		// Assert
		BundleAssert.UsageError(result);
		outputBefore.AssertSameAs(workspace.SnapshotOutput(), "The output directory");
	}

	/// <summary>A path that names a file where the source directory belongs is no source directory.</summary>
	[Fact]
	public void Run_SourceDirectoryIsAFile_ExitsTwoAndChangesNothing()
	{
		// Arrange
		using BundleWorkspace workspace = new();
		workspace.AddPreviousBundle();
		string file = Path.Combine(workspace.Root, "not-a-directory.txt");
		File.WriteAllText(file, "text");
		TreeSnapshot outputBefore = workspace.SnapshotOutput();

		// Act
		ProbeResult result = workspace.RunWith(["convert", file, workspace.Output]);

		// Assert
		BundleAssert.UsageError(result);
		outputBefore.AssertSameAs(workspace.SnapshotOutput(), "The output directory");
		Assert.Equal("text", File.ReadAllText(file));
	}

	/// <summary>Without <c>--tag</c> and without a version file there is no tag: a usage error.</summary>
	[Fact]
	public void Run_NoTagOptionAndNoVersionFile_ExitsTwoAndChangesNothing()
	{
		// Arrange
		using BundleWorkspace workspace = new();
		workspace.AddMinimalCollection();
		workspace.RemoveSource("NTC_TEMPLATES_VERSION");
		workspace.AddPreviousBundle();
		TreeSnapshot outputBefore = workspace.SnapshotOutput();

		// Act
		ProbeResult result = workspace.Run();

		// Assert
		BundleAssert.UsageError(result);
		outputBefore.AssertSameAs(workspace.SnapshotOutput(), "The output directory");
	}

	/// <summary>A tag given with <c>--tag</c> is not trimmed: an empty one, one with blanks at either end or one with a control character is refused.</summary>
	/// <param name="label">Which tag to use.</param>
	[Theory]
	[MemberData(nameof(InvalidTags))]
	public void Run_InvalidTagOption_ExitsTwoAndChangesNothing(string label)
	{
		// Arrange
		using BundleWorkspace workspace = new();
		workspace.AddMinimalCollection();
		workspace.AddPreviousBundle();
		TreeSnapshot outputBefore = workspace.SnapshotOutput();

		// Act
		ProbeResult result = workspace.Run("--tag", InvalidTagValue(label));

		// Assert
		BundleAssert.UsageError(result);
		outputBefore.AssertSameAs(workspace.SnapshotOutput(), "The output directory");
	}

	/// <summary>A version file whose first line, trimmed, is empty or holds a control character gives no valid tag.</summary>
	/// <param name="label">Which content of the version file to use.</param>
	[Theory]
	[MemberData(nameof(UnusableVersionFiles))]
	public void Run_UnusableVersionFile_ExitsTwoAndChangesNothing(string label)
	{
		// Arrange
		using BundleWorkspace workspace = new();
		workspace.AddMinimalCollection(UnusableVersionFileText(label));
		workspace.AddPreviousBundle();
		TreeSnapshot outputBefore = workspace.SnapshotOutput();

		// Act
		ProbeResult result = workspace.Run();

		// Assert
		BundleAssert.UsageError(result);
		outputBefore.AssertSameAs(workspace.SnapshotOutput(), "The output directory");
	}

	/// <summary>A prefix that does not end with a slash or that breaks the rules of a source path is a usage error.</summary>
	/// <param name="label">Which prefix to use.</param>
	[Theory]
	[MemberData(nameof(InvalidPrefixes))]
	public void Run_InvalidSourcePrefix_ExitsTwoAndChangesNothing(string label)
	{
		// Arrange
		using BundleWorkspace workspace = new();
		workspace.AddMinimalCollection();
		workspace.AddPreviousBundle();
		TreeSnapshot outputBefore = workspace.SnapshotOutput();

		// Act
		ProbeResult result = workspace.Run("--source-prefix", InvalidPrefixValue(label));

		// Assert
		BundleAssert.UsageError(result);
		outputBefore.AssertSameAs(workspace.SnapshotOutput(), "The output directory");
	}

	/// <summary>The file <c>index</c> is required.</summary>
	[Fact]
	public void Run_IndexMissing_ExitsTwoAndChangesNothing()
	{
		// Arrange
		using BundleWorkspace workspace = new();
		workspace.AddMinimalCollection();
		workspace.RemoveSource("index");
		workspace.AddPreviousBundle();
		TreeSnapshot outputBefore = workspace.SnapshotOutput();

		// Act
		ProbeResult result = workspace.Run();

		// Assert
		BundleAssert.UsageError(result);
		outputBefore.AssertSameAs(workspace.SnapshotOutput(), "The output directory");
	}

	/// <summary>The file <c>LICENSE</c> is required: the directory <c>ntc_templates/templates</c> of an upstream checkout has none.</summary>
	[Fact]
	public void Run_LicenseMissing_ExitsTwoAndChangesNothing()
	{
		// Arrange
		using BundleWorkspace workspace = new();
		workspace.AddMinimalCollection();
		workspace.RemoveSource("LICENSE");
		workspace.AddPreviousBundle();
		TreeSnapshot outputBefore = workspace.SnapshotOutput();

		// Act
		ProbeResult result = workspace.Run();

		// Assert
		BundleAssert.UsageError(result);
		outputBefore.AssertSameAs(workspace.SnapshotOutput(), "The output directory");
	}

	/// <summary>A template that is not valid UTF-8 is a usage error, not a diagnostic of the conversion.</summary>
	/// <param name="label">Which byte sequence to use.</param>
	[Theory]
	[MemberData(nameof(InvalidUtf8Sequences))]
	public void Run_TemplateThatIsNotValidUtf8_ExitsTwoAndChangesNothing(string label)
	{
		// Arrange
		using BundleWorkspace workspace = new();
		workspace.AddMinimalCollection();
		workspace.AddSourceBytes("a.textfsm", [.. Texts.Utf8().GetBytes("# note "), .. InvalidBytes(label), .. Texts.Utf8().GetBytes("\n")]);
		workspace.AddPreviousBundle();
		TreeSnapshot outputBefore = workspace.SnapshotOutput();

		// Act
		ProbeResult result = workspace.Run();

		// Assert
		BundleAssert.UsageError(result);
		outputBefore.AssertSameAs(workspace.SnapshotOutput(), "The output directory");
	}

	/// <summary>An index that is not valid UTF-8 is a usage error.</summary>
	[Fact]
	public void Run_IndexThatIsNotValidUtf8_ExitsTwoAndChangesNothing()
	{
		// Arrange
		using BundleWorkspace workspace = new();
		workspace.AddMinimalCollection();
		workspace.AddSourceBytes("index", [.. Texts.Utf8().GetBytes("# note "), 0xFF, .. Texts.Utf8().GetBytes("\n" + SampleTexts.LegacyIndex("a"))]);
		workspace.AddPreviousBundle();
		TreeSnapshot outputBefore = workspace.SnapshotOutput();

		// Act
		ProbeResult result = workspace.Run();

		// Assert
		BundleAssert.UsageError(result);
		outputBefore.AssertSameAs(workspace.SnapshotOutput(), "The output directory");
	}

	/// <summary>An output path that is an existing file cannot be made a directory: a usage error that leaves the file alone.</summary>
	[Fact]
	public void Run_OutputPathIsAFile_ExitsTwoAndChangesNothing()
	{
		// Arrange
		using BundleWorkspace workspace = new();
		workspace.AddMinimalCollection();
		File.WriteAllText(workspace.Output, "I am a file");
		TreeSnapshot sourceBefore = workspace.SnapshotSource();

		// Act
		ProbeResult result = workspace.Run();

		// Assert
		BundleAssert.UsageError(result);
		Assert.Equal("I am a file", File.ReadAllText(workspace.Output));
		sourceBefore.AssertSameAs(workspace.SnapshotSource(), "The source directory");
	}

	/// <summary>An output path below a file cannot be created either.</summary>
	[Fact]
	public void Run_OutputParentIsAFile_ExitsTwoAndChangesNothing()
	{
		// Arrange
		using BundleWorkspace workspace = new();
		workspace.AddMinimalCollection();
		File.WriteAllText(workspace.Output, "I am a file");
		string below = Path.Combine(workspace.Output, "bundle");
		TreeSnapshot sourceBefore = workspace.SnapshotSource();

		// Act
		ProbeResult result = workspace.RunWith(["convert", workspace.Source, below]);

		// Assert
		BundleAssert.UsageError(result);
		Assert.Equal("I am a file", File.ReadAllText(workspace.Output));
		sourceBefore.AssertSameAs(workspace.SnapshotSource(), "The source directory");
	}

	private static string[] ArgumentsFor(string label, BundleWorkspace workspace)
	{
		string source = workspace.Source;
		string output = workspace.Output;
		return label switch
		{
			"unknown-option" => ["convert", source, output, "--bogus"],
			"unknown-option-with-value" => ["convert", source, output, "--bogus", "value"],
			"repeated-tag" => ["convert", source, output, "--tag", "v1", "--tag", "v2"],
			"repeated-tag-with-the-same-value" => ["convert", source, output, "--tag", "v1", "--tag", "v1"],
			"repeated-source-prefix" => ["convert", source, output, "--source-prefix", "a/", "--source-prefix", "b/"],
			"tag-without-value" => ["convert", source, output, "--tag"],
			"source-prefix-without-value" => ["convert", source, output, "--source-prefix"],
			"no-arguments" => [],
			"command-word-alone" => ["convert"],
			"output-directory-missing" => ["convert", source],
			"surplus-argument" => ["convert", source, output, "surplus"],
			"unknown-command-word" => ["frobnicate", source, output],
			"command-word-in-the-wrong-case" => ["Convert", source, output],
			"no-command-word-but-the-directories" => [source, output],
			_ => throw new ArgumentOutOfRangeException(nameof(label), label, "Unknown case."),
		};
	}

	private static string InvalidTagValue(string label)
	{
		return label switch
		{
			"empty" => string.Empty,
			"leading-space" => " v1",
			"trailing-space" => "v1 ",
			"leading-tab" => "\tv1",
			"trailing-tab" => "v1\t",
			"inner-tab" => "v\t1",
			"inner-line-feed" => "v1\n2",
			"inner-carriage-return" => "v1\r2",
			"inner-control-01" => "v1\u0001x",
			"inner-delete" => "v1\u007Fx",
			"inner-next-line" => "v1\u0085x",
			_ => throw new ArgumentOutOfRangeException(nameof(label), label, "Unknown case."),
		};
	}

	private static string UnusableVersionFileText(string label)
	{
		return label switch
		{
			"empty-file" => string.Empty,
			"line-feed-only" => "\n",
			"blanks-only" => "   \t \n",
			"blank-first-line-then-a-tag" => "\nv1.2.3\n",
			"control-character-in-the-first-line" => "v1\u0001x\n",
			"tab-inside-the-first-line" => "v1\t2\n",
			_ => throw new ArgumentOutOfRangeException(nameof(label), label, "Unknown case."),
		};
	}

	private static string InvalidPrefixValue(string label)
	{
		return label switch
		{
			"no-trailing-slash" => "ntc_templates/templates",
			"slash-in-the-middle-only" => "a/b",
			"trailing-blank-after-slash" => "a/ ",
			"leading-space" => " a/",
			"leading-tab" => "\ta/",
			"control-character" => "a\u0001b/",
			_ => throw new ArgumentOutOfRangeException(nameof(label), label, "Unknown case."),
		};
	}

	private static byte[] InvalidBytes(string label)
	{
		return label switch
		{
			"lone-continuation-byte" => [0x80],
			"byte-ff" => [0xFF],
			"overlong-nul" => [0xC0, 0x80],
			"truncated-three-byte-sequence-at-end" => [0xE2, 0x82],
			"encoded-surrogate" => [0xED, 0xA0, 0x80],
			"invalid-second-byte" => [0xC3, 0x28],
			_ => throw new ArgumentOutOfRangeException(nameof(label), label, "Unknown case."),
		};
	}
}
