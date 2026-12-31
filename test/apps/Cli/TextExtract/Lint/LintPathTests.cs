// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Security.AccessControl;

using GoldBull.Apps.Cli.TextExtract.Harness;

namespace GoldBull.Apps.Cli.TextExtract.Lint;

/// <summary>
/// Tests of the paths the <c>lint</c> command takes (section 5 of docs/guide/textextract/cli.md): a file is linted whatever its name; a
/// directory is searched recursively for the files whose name ends with <c>.textextract</c>, in the ordinal order of the relative path
/// with <c>/</c> as separator; any number of paths are linted in the order given; a file reached twice is linted once; a path is
/// printed as it is given.
/// </summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class LintPathTests
{
	/// <summary>A directory is searched recursively, the files are taken in the ordinal order of the relative path, and the files of the bundle that are not templates are skipped.</summary>
	[Fact]
	public void Run_Directory_LintsTemplatesRecursivelyInOrdinalOrderAndSkipsOtherFiles()
	{
		// Arrange
		using BundleWorkspace workspace = new();
		workspace.AddSource("z.textextract", LintSamples.DUPLICATE_RULE);
		workspace.AddSource("a/x.textextract", LintSamples.DUPLICATE_RULE);
		workspace.AddSource("a.textextract", LintSamples.DUPLICATE_RULE);
		workspace.AddSource("a-b.textextract", LintSamples.DUPLICATE_RULE);
		workspace.AddSource("sub/deeper/c.textextract", LintSamples.DUPLICATE_RULE);
		workspace.AddSource("B.textextract", LintSamples.DUPLICATE_RULE);
		workspace.AddSource("index.textextract-catalog", "this would be an error if it were read as a template\n");
		workspace.AddSource("LICENSE", "this would be an error if it were read as a template\n");
		workspace.AddSource("TEMPLATES_VERSION", "v1\n");
		workspace.AddSource("notes.txt", "this would be an error if it were read as a template\n");
		workspace.AddSource("old.textfsm", "this would be an error if it were read as a template\n");
		workspace.AddSource("sub/Upper.TEXTEXTRACT", "this would be an error if it were read as a template\n");

		// Act
		ProbeResult result = workspace.RunWith(["lint", workspace.Source]);

		// Assert
		result.AssertExitCode(0);
		string[] printed = [.. result.ReportLines.Where(static line => line.Contains(".textextract:", StringComparison.Ordinal)).Select(line => PathOf(line, workspace.Source))];
		Assert.Equal(["B.textextract", "a-b.textextract", "a.textextract", "a/x.textextract", "sub/deeper/c.textextract", "z.textextract"], printed);
		Assert.Equal(LintSamples.Summary(6, 0, 6, 0), result.ReportLines[^1]);
		Assert.Empty(result.StandardErrorBytes);
	}

	/// <summary>A file named on the command line is linted whatever its name.</summary>
	[Fact]
	public void Run_FileWithAnyName_IsLinted()
	{
		// Arrange
		using BundleWorkspace workspace = new();
		workspace.AddSource("template.txt", LintSamples.DUPLICATE_RULE);
		string path = Path.Combine(workspace.Source, "template.txt");

		// Act
		ProbeResult result = workspace.RunWith(["lint", path]);

		// Assert
		result.AssertExitCode(0);
		Assert.Equal(LintSamples.Finding(path, 5, 0, "Warning", "TX0603", LintSamples.DUPLICATE_RULE_MESSAGE), result.ReportLines[0]);
		Assert.Equal(LintSamples.Summary(1, 0, 1, 0), result.ReportLines[^1]);
	}

	/// <summary>Any number of paths, files and directories mixed, are linted in the order given.</summary>
	[Fact]
	public void Run_SeveralPaths_AreLintedInTheOrderGiven()
	{
		// Arrange
		using BundleWorkspace workspace = new();
		workspace.AddSource("one/a.textextract", LintSamples.DUPLICATE_RULE);
		workspace.AddSource("two/b.textextract", LintSamples.UNUSED_FIELD);
		workspace.AddSource("three.textextract", LintSamples.KEYWORD_NAME);

		// Act
		ProbeResult result = workspace.RunWith(["lint", Path.Combine(workspace.Source, "three.textextract"), Path.Combine(workspace.Source, "two"), Path.Combine(workspace.Source, "one")]);

		// Assert
		result.AssertExitCode(0);
		string[] printed = [.. result.ReportLines.Where(static line => line.Contains(".textextract:", StringComparison.Ordinal)).Select(line => PathOf(line, workspace.Source))];
		Assert.Equal(["three.textextract", "two/b.textextract", "one/a.textextract"], printed);
		Assert.Equal(LintSamples.Summary(3, 0, 2, 1), result.ReportLines[^1]);
	}

	/// <summary>A file reached more than once, by its own name and through its directory, is linted once, so a ceiling does not count it twice.</summary>
	[Fact]
	public void Run_FileReachedTwice_IsLintedOnce()
	{
		// Arrange
		using BundleWorkspace workspace = new();
		workspace.AddSource("one/a.textextract", LintSamples.DUPLICATE_RULE);
		string file = Path.Combine(workspace.Source, "one", "a.textextract");

		// Act
		ProbeResult result = workspace.RunWith(["lint", Path.Combine(workspace.Source, "one"), file, workspace.Source, file]);

		// Assert
		result.AssertExitCode(0);
		Assert.Equal(LintSamples.Summary(1, 0, 1, 0), result.ReportLines[^1]);
		Assert.Single(result.ReportLines, static line => line.Contains(" Warning TX0603: ", StringComparison.Ordinal));
	}

	/// <summary>A relative path is printed as given, joined to the relative path of the file inside a directory.</summary>
	[Fact]
	public void Run_RelativeDirectory_PrintsThePathAsGiven()
	{
		// Arrange
		using BundleWorkspace workspace = new();
		workspace.AddSource("sub/a.textextract", LintSamples.DUPLICATE_RULE);

		// Act
		ProbeResult result = workspace.RunWith(["lint", "src"], workingDirectory: workspace.Root);

		// Assert
		result.AssertExitCode(0);
		Assert.Equal(LintSamples.Finding(Path.Combine("src", "sub", "a.textextract"), 5, 0, "Warning", "TX0603", LintSamples.DUPLICATE_RULE_MESSAGE), result.ReportLines[0]);
	}

	/// <summary>A directory path with a trailing separator is accepted.</summary>
	[Fact]
	public void Run_DirectoryWithTrailingSeparator_IsLinted()
	{
		// Arrange
		using BundleWorkspace workspace = new();
		workspace.AddSource("a.textextract", LintSamples.CLEAN);

		// Act
		ProbeResult result = workspace.RunWith(["lint", workspace.Source + Path.DirectorySeparatorChar]);

		// Assert
		result.AssertExitCode(0);
		Assert.Equal([LintSamples.Summary(1, 0, 0, 0)], result.ReportLines);
	}

	/// <summary>A lone dash is an ordinary argument, as for the <c>convert</c> command: it names no file, so it is a usage error, not an unknown option.</summary>
	[Fact]
	public void Run_LoneDash_IsAPathThatDoesNotExist()
	{
		// Arrange
		using BundleWorkspace workspace = new();
		workspace.AddSource("a.textextract", LintSamples.CLEAN);

		// Act
		ProbeResult result = workspace.RunWith(["lint", workspace.Source, "-"]);

		// Assert
		BundleAssert.UsageError(result);
		Assert.Contains("'-'", result.StandardError, StringComparison.Ordinal);
	}

	/// <summary>A link to a file inside a searched directory is the same template as its target: it is linted once, so a ceiling does not count it twice.</summary>
	[Fact]
	public void Run_LinkToAFileInsideTheDirectory_IsLintedOnce()
	{
		// Arrange
		using BundleWorkspace workspace = new();
		workspace.AddSource("a.textextract", LintSamples.DUPLICATE_RULE);
		CreateFileLinkOrSkip(Path.Combine(workspace.Source, "link.textextract"), Path.Combine(workspace.Source, "a.textextract"));

		// Act
		ProbeResult result = workspace.RunWith(["lint", workspace.Source]);

		// Assert
		result.AssertExitCode(0);
		Assert.Equal(LintSamples.Summary(1, 0, 1, 0), result.ReportLines[^1]);
		Assert.Single(result.ReportLines, static line => line.Contains(" Warning TX0603: ", StringComparison.Ordinal));
	}

	/// <summary>A file named on the command line and a link to it, named too, are one template.</summary>
	[Fact]
	public void Run_FileAndALinkToItNamedTogether_AreLintedOnce()
	{
		// Arrange
		using BundleWorkspace workspace = new();
		workspace.AddSource("a.textextract", LintSamples.DUPLICATE_RULE);
		string file = Path.Combine(workspace.Source, "a.textextract");
		string link = Path.Combine(workspace.Source, "link.textextract");
		CreateFileLinkOrSkip(link, file);

		// Act
		ProbeResult result = workspace.RunWith(["lint", link, file]);

		// Assert
		result.AssertExitCode(0);
		Assert.Equal(LintSamples.Summary(1, 0, 1, 0), result.ReportLines[^1]);
		Assert.StartsWith(link + ":", result.ReportLines[0], StringComparison.Ordinal);
	}

	/// <summary>A link to a directory inside a searched directory is not followed, so a link back to a parent cannot make the search loop.</summary>
	[Fact]
	public void Run_DirectoryLinkBackToAParent_IsNotFollowed()
	{
		// Arrange
		using BundleWorkspace workspace = new();
		workspace.AddSource("a.textextract", LintSamples.DUPLICATE_RULE);
		workspace.AddSourceDirectory("sub");
		CreateDirectoryLinkOrSkip(Path.Combine(workspace.Source, "sub", "loop"), workspace.Source);

		// Act
		ProbeResult result = workspace.RunWith(["lint", workspace.Source]);

		// Assert
		result.AssertExitCode(0);
		Assert.Equal(LintSamples.Summary(1, 0, 1, 0), result.ReportLines[^1]);
	}

	/// <summary>A link to a directory that the command line names is searched like the directory: only a link met inside a search is left alone.</summary>
	[Fact]
	public void Run_DirectoryLinkNamedOnTheCommandLine_IsSearched()
	{
		// Arrange
		using BundleWorkspace workspace = new();
		workspace.AddSource("real/a.textextract", LintSamples.DUPLICATE_RULE);
		string link = Path.Combine(workspace.Source, "linked");
		CreateDirectoryLinkOrSkip(link, Path.Combine(workspace.Source, "real"));

		// Act
		ProbeResult result = workspace.RunWith(["lint", link]);

		// Assert
		result.AssertExitCode(0);
		Assert.Equal(LintSamples.Summary(1, 0, 1, 0), result.ReportLines[^1]);
		Assert.StartsWith(Path.Combine(link, "a.textextract") + ":", result.ReportLines[0], StringComparison.Ordinal);
	}

	/// <summary>A file that cannot be read is an error that names it and does not stop the run: the exit code is 1 and the other files are linted.</summary>
	[Fact]
	public void Run_FileThatCannotBeRead_IsAnErrorAndTheRunGoesOn()
	{
		// Arrange
		using BundleWorkspace workspace = new();
		workspace.AddSource("a.textextract", LintSamples.CLEAN);
		workspace.AddSource("b.textextract", LintSamples.CLEAN);
		string locked = Path.Combine(workspace.Source, "a.textextract");

		// Windows has no file modes: the file is held without being shared
		using FileStream? holder = OperatingSystem.IsWindows() ? new FileStream(locked, FileMode.Open, FileAccess.Read, FileShare.None) : null;
		Chmod(locked, UnixFileMode.None);
		Assert.SkipWhen(holder is null && CanRead(locked), "The file can be read although its mode forbids it, as when the tests run as the super-user.");

		// Act
		ProbeResult result = workspace.RunWith(["lint", workspace.Source]);

		// Assert
		result.AssertExitCode(1);
		Assert.Single(result.ErrorLines);
		Assert.StartsWith("error: cannot read '" + locked + "'", result.ErrorLines[0], StringComparison.Ordinal);
		Assert.Equal(LintSamples.Summary(1, 1, 0, 0), result.ReportLines[^1]);
	}

	/// <summary>A directory below a given directory that cannot be listed is a usage error that names it, and nothing is linted.</summary>
	[Fact]
	public void Run_SubdirectoryThatCannotBeListed_IsAUsageErrorThatNamesIt()
	{
		// Arrange
		using BundleWorkspace workspace = new();
		workspace.AddSource("a.textextract", LintSamples.CLEAN);
		workspace.AddSource("sub/b.textextract", LintSamples.CLEAN);
		string locked = Path.Combine(workspace.Source, "sub");
		using IDisposable? denied = DenyListing(locked);
		Chmod(locked, UnixFileMode.None);

		try
		{
			Assert.SkipWhen(CanList(locked), "The directory can be listed although its mode forbids it, as when the tests run as the super-user.");

			// Act
			ProbeResult result = workspace.RunWith(["lint", workspace.Source]);

			// Assert
			BundleAssert.UsageError(result);
			Assert.Contains("cannot list the directory '" + locked + "'", result.StandardError, StringComparison.Ordinal);
			Assert.Empty(result.ReportLines);
		}
		finally
		{
			Chmod(locked, UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.UserExecute);
		}
	}

	/// <summary>A given directory that cannot be listed is a usage error that names it.</summary>
	[Fact]
	public void Run_DirectoryThatCannotBeListed_IsAUsageErrorThatNamesIt()
	{
		// Arrange
		using BundleWorkspace workspace = new();
		workspace.AddSource("locked/a.textextract", LintSamples.CLEAN);
		string locked = Path.Combine(workspace.Source, "locked");
		using IDisposable? denied = DenyListing(locked);
		Chmod(locked, UnixFileMode.None);

		try
		{
			Assert.SkipWhen(CanList(locked), "The directory can be listed although its mode forbids it, as when the tests run as the super-user.");

			// Act
			ProbeResult result = workspace.RunWith(["lint", locked]);

			// Assert
			BundleAssert.UsageError(result);
			Assert.Contains("cannot list the directory '" + locked + "'", result.StandardError, StringComparison.Ordinal);
		}
		finally
		{
			Chmod(locked, UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.UserExecute);
		}
	}

	// Windows has no file modes: a deny entry takes the right to list
	private static DeniedAccess? DenyListing(string directory)
		=> OperatingSystem.IsWindows() ? DeniedAccess.ToDirectory(directory, FileSystemRights.ListDirectory) : null;

	private static void Chmod(string path, UnixFileMode mode)
	{
		if (!OperatingSystem.IsWindows())
		{
			File.SetUnixFileMode(path, mode);
		}
	}

	private static void CreateFileLinkOrSkip(string link, string target)
	{
		try
		{
			_ = File.CreateSymbolicLink(link, target);
		}
		catch (Exception ex) when (ex is UnauthorizedAccessException or IOException or PlatformNotSupportedException)
		{
			Assert.Skip($"Symbolic links cannot be created here: {ex.GetType().Name}.");
		}
	}

	private static void CreateDirectoryLinkOrSkip(string link, string target)
	{
		try
		{
			_ = Directory.CreateSymbolicLink(link, target);
		}
		catch (Exception ex) when (ex is UnauthorizedAccessException or IOException or PlatformNotSupportedException)
		{
			Assert.Skip($"Symbolic links cannot be created here: {ex.GetType().Name}.");
		}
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

	private static bool CanList(string directory)
	{
		try
		{
			_ = Directory.EnumerateFileSystemEntries(directory).FirstOrDefault();
			return true;
		}
		catch (UnauthorizedAccessException)
		{
			return false;
		}
	}

	private static string PathOf(string findingLine, string root)
	{
		int end = findingLine.IndexOf(".textextract:", StringComparison.Ordinal);
		string path = findingLine[..(end + ".textextract".Length)];
		return Path.GetRelativePath(root, path).Replace(Path.DirectorySeparatorChar, '/');
	}
}
