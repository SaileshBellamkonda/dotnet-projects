// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using GoldBull.Apps.Cli.TextExtract.Harness;

namespace GoldBull.Apps.Cli.TextExtract.CommandLine;

/// <summary>
/// Tests of the command line of <c>--platforms</c> (section 4 of docs/dev/textextract/converter-spec.md): the option takes the path of the platform file, may stand
/// anywhere among the options and the two positional arguments, may be given once, and needs a value; a file that is missing, is a
/// directory, is not valid UTF-8 or has a name the notice cannot hold is a usage error (exit code 2, one line on standard error, nothing
/// written). The synopsis in the message of a command-line error names the option.
/// </summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class PlatformsOptionTests
{
	/// <summary>Gets the labels of the places the option can stand on the command line.</summary>
	public static TheoryData<string> Positions => new()
	{
		"after-the-directories",
		"before-the-directories",
		"between-the-directories",
		"before-the-tag",
		"between-the-tag-and-the-prefix",
		"after-the-tag-and-the-prefix",
		"first-of-three-options",
	};

	/// <summary>Gets the labels of the command lines with an error in the use of the option, with the words the message holds.</summary>
	public static TheoryData<string, string> CommandLineErrors => new()
	{
		{ "repeated", "option '--platforms' is given more than once" },
		{ "repeated-with-the-same-value", "option '--platforms' is given more than once" },
		{ "without-value", "option '--platforms' needs a value" },
		{ "without-value-before-another-option", "option '--platforms' needs a value" },
		{ "empty-value", "the platform file '' does not exist" },
	};

	/// <summary>The option works wherever it stands among the options and the directories, and with the other two options.</summary>
	/// <param name="label">Where the option stands.</param>
	[Theory]
	[MemberData(nameof(Positions))]
	public void Run_PlatformsOptionAtAnyPosition_FiltersTheBundle(string label)
	{
		// Arrange
		using BundleWorkspace workspace = new();
		PlatformSamples.Populate(workspace);
		string platforms = PlatformSamples.WritePlatforms(workspace, "juniper_junos");

		// Act
		ProbeResult result = workspace.RunWith(ArgumentsFor(label, workspace, platforms));

		// Assert
		result.AssertExitCode(0);
		string prefix = label.Contains("prefix", StringComparison.Ordinal) || label == "first-of-three-options" ? "up/" : SampleTexts.DEFAULT_PREFIX;
		string tag = label.Contains("tag", StringComparison.Ordinal) || label == "first-of-three-options" ? "v7" : SampleTexts.DEFAULT_TAG;
		TreeSnapshot output = workspace.SnapshotOutput();
		string[] expectedPaths = ["LICENSE", BundleNames.VERSION_FILE, "index.textextract-catalog", "junos_a.textextract"];
		Assert.Equal(expectedPaths.Order(StringComparer.Ordinal).ToArray(), output.Paths.ToArray());
		Assert.Equal(tag + "\n", output.TextOf(BundleNames.VERSION_FILE));
		Assert.StartsWith(SampleTexts.Notice(prefix + "index", tag, catalog: true)[0] + "\n", output.TextOf("index.textextract-catalog"), StringComparison.Ordinal);
	}

	/// <summary>A repeated option, one without a value and one with an empty value are command-line errors; nothing is written and an existing bundle stays.</summary>
	/// <param name="label">Which command line to use.</param>
	/// <param name="message">The words the message on standard error holds.</param>
	[Theory]
	[MemberData(nameof(CommandLineErrors))]
	public void Run_PlatformsOptionUsedWrongly_ExitsTwoAndChangesNothing(string label, string message)
	{
		// Arrange
		using BundleWorkspace workspace = new();
		PlatformSamples.Populate(workspace);
		workspace.AddPreviousBundle();
		string platforms = PlatformSamples.WritePlatforms(workspace, "linux");
		TreeSnapshot before = workspace.SnapshotOutput();

		// Act
		ProbeResult result = workspace.RunWith(WrongArgumentsFor(label, workspace, platforms));

		// Assert
		BundleAssert.UsageError(result);
		Assert.Contains(message, result.StandardError, StringComparison.Ordinal);
		before.AssertSameAs(workspace.SnapshotOutput(), "The output directory");
	}

	/// <summary>A platform file that does not exist is a usage error that names the path as given.</summary>
	[Fact]
	public void Run_PlatformFileMissing_ExitsTwoNamingTheFile()
	{
		// Arrange
		using BundleWorkspace workspace = new();
		PlatformSamples.Populate(workspace);
		workspace.AddPreviousBundle();
		string missing = Path.Combine(workspace.Root, "no-such-platforms.txt");
		TreeSnapshot before = workspace.SnapshotOutput();

		// Act
		ProbeResult result = workspace.Run("--platforms", missing);

		// Assert
		BundleAssert.UsageError(result);
		Assert.Contains("'" + missing + "' does not exist", result.StandardError, StringComparison.Ordinal);
		before.AssertSameAs(workspace.SnapshotOutput(), "The output directory");
	}

	/// <summary>A directory in the place of the platform file is a usage error.</summary>
	[Fact]
	public void Run_PlatformFileIsADirectory_ExitsTwoSayingSo()
	{
		// Arrange
		using BundleWorkspace workspace = new();
		PlatformSamples.Populate(workspace);
		workspace.AddPreviousBundle();
		string directory = Path.Combine(workspace.Root, "a-directory");
		Directory.CreateDirectory(directory);
		TreeSnapshot before = workspace.SnapshotOutput();

		// Act
		ProbeResult result = workspace.Run("--platforms", directory);

		// Assert
		BundleAssert.UsageError(result);
		Assert.Contains("'" + directory + "' is a directory", result.StandardError, StringComparison.Ordinal);
		before.AssertSameAs(workspace.SnapshotOutput(), "The output directory");
	}

	/// <summary>A platform file that the process is not allowed to read is a usage error that says the file cannot be read.</summary>
	[Fact]
	public void Run_PlatformFileThatCannotBeRead_ExitsTwoSayingSo()
	{
		// Arrange
		using BundleWorkspace workspace = new();
		PlatformSamples.Populate(workspace);
		workspace.AddPreviousBundle();
		string file = PlatformSamples.WritePlatforms(workspace, "linux");
		if (!OperatingSystem.IsWindows())
		{
			File.SetUnixFileMode(file, UnixFileMode.None);
			Assert.SkipWhen(CanRead(file), "The file can be read although its mode forbids it, as when the tests run as the super-user.");
		}

		TreeSnapshot before = workspace.SnapshotOutput();

		// Windows has no file modes: the file is held without being shared, after the snapshot, which may read it
		using FileStream? holder = OperatingSystem.IsWindows() ? new FileStream(file, FileMode.Open, FileAccess.Read, FileShare.None) : null;

		// Act
		ProbeResult result = workspace.Run("--platforms", file);

		// Assert
		BundleAssert.UsageError(result);
		Assert.Contains("cannot read '" + file + "'", result.StandardError, StringComparison.Ordinal);
		before.AssertSameAs(workspace.SnapshotOutput(), "The output directory");
	}

	/// <summary>A platform file that is not valid UTF-8 is a usage error, like every file the converter reads.</summary>
	[Fact]
	public void Run_PlatformFileThatIsNotValidUtf8_ExitsTwo()
	{
		// Arrange
		using BundleWorkspace workspace = new();
		PlatformSamples.Populate(workspace);
		workspace.AddPreviousBundle();
		string file = PlatformSamples.WritePlatformsBytes(workspace, [.. Texts.Utf8().GetBytes("# note "), 0xFF, .. Texts.Utf8().GetBytes("\nlinux\n")]);
		TreeSnapshot before = workspace.SnapshotOutput();

		// Act
		ProbeResult result = workspace.Run("--platforms", file);

		// Assert
		BundleAssert.UsageError(result);
		Assert.Contains("is not valid UTF-8", result.StandardError, StringComparison.Ordinal);
		before.AssertSameAs(workspace.SnapshotOutput(), "The output directory");
	}

	/// <summary>
	/// The name of the file goes into the notice of the catalog, so a name with a control character (possible on Linux) is refused instead of
	/// breaking the notice into two lines.
	/// </summary>
	[Fact]
	public void Run_PlatformFileNameWithAControlCharacter_ExitsTwo()
	{
		// Arrange
		Assert.SkipWhen(OperatingSystem.IsWindows(), "Windows does not allow a control character in a file name.");
		using BundleWorkspace workspace = new();
		PlatformSamples.Populate(workspace);
		workspace.AddPreviousBundle();
		string file = Path.Combine(workspace.Root, "plat\tforms.txt");
		File.WriteAllText(file, "linux\n");
		TreeSnapshot before = workspace.SnapshotOutput();

		// Act
		ProbeResult result = workspace.Run("--platforms", file);

		// Assert
		BundleAssert.UsageError(result);
		Assert.Contains("control character", result.StandardError, StringComparison.Ordinal);
		before.AssertSameAs(workspace.SnapshotOutput(), "The output directory");
	}

	/// <summary>The file is read once and only read: the source directory and the platform file are as they were.</summary>
	[Fact]
	public void Run_PlatformsOption_ChangesNeitherTheSourceNorThePlatformFile()
	{
		// Arrange
		using BundleWorkspace workspace = new();
		PlatformSamples.Populate(workspace);
		string platforms = PlatformSamples.WritePlatforms(workspace, "# c", "linux");
		byte[] platformBytes = File.ReadAllBytes(platforms);
		TreeSnapshot sourceBefore = workspace.SnapshotSource();

		// Act
		ProbeResult result = workspace.Run("--platforms", platforms);

		// Assert
		result.AssertExitCode(0);
		sourceBefore.AssertSameAs(workspace.SnapshotSource(), "The source directory");
		Assert.Equal(platformBytes, File.ReadAllBytes(platforms));
	}

	/// <summary>The synopsis in the message of a command-line error shows the option.</summary>
	[Fact]
	public void Run_MissingArgument_ShowsThePlatformsOptionInTheSynopsis()
	{
		// Arrange
		using BundleWorkspace workspace = new();

		// Act
		ProbeResult result = workspace.RunWith(["convert"]);

		// Assert
		BundleAssert.UsageError(result);
		Assert.Contains(
			"usage: convert <source-directory> <output-directory> [--tag <tag>] [--source-prefix <prefix>] [--platforms <file>]",
			result.StandardError,
			StringComparison.Ordinal);
	}

	private static bool CanRead(string path)
	{
		try
		{
			_ = File.ReadAllBytes(path);
			return true;
		}
		catch (UnauthorizedAccessException)
		{
			return false;
		}
	}

	private static string[] ArgumentsFor(string label, BundleWorkspace workspace, string platforms)
	{
		string source = workspace.Source;
		string output = workspace.Output;
		return label switch
		{
			"after-the-directories" => ["convert", source, output, "--platforms", platforms],
			"before-the-directories" => ["convert", "--platforms", platforms, source, output],
			"between-the-directories" => ["convert", source, "--platforms", platforms, output],
			"before-the-tag" => ["convert", source, output, "--platforms", platforms, "--tag", "v7"],
			"between-the-tag-and-the-prefix" => ["convert", source, output, "--tag", "v7", "--platforms", platforms, "--source-prefix", "up/"],
			"after-the-tag-and-the-prefix" => ["convert", source, output, "--source-prefix", "up/", "--tag", "v7", "--platforms", platforms],
			"first-of-three-options" => ["convert", "--platforms", platforms, "--tag", "v7", "--source-prefix", "up/", source, output],
			_ => throw new ArgumentOutOfRangeException(nameof(label), label, "Unknown case."),
		};
	}

	private static string[] WrongArgumentsFor(string label, BundleWorkspace workspace, string platforms)
	{
		string source = workspace.Source;
		string output = workspace.Output;
		return label switch
		{
			"repeated" => ["convert", source, output, "--platforms", platforms, "--platforms", Path.Combine(workspace.Root, "other.txt")],
			"repeated-with-the-same-value" => ["convert", source, output, "--platforms", platforms, "--platforms", platforms],
			"without-value" => ["convert", source, output, "--platforms"],
			"without-value-before-another-option" => ["convert", source, output, "--platforms", "--tag", "v1"],
			"empty-value" => ["convert", source, output, "--platforms", string.Empty],
			_ => throw new ArgumentOutOfRangeException(nameof(label), label, "Unknown case."),
		};
	}
}
