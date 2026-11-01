// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Drivers.Linux;

/// <summary>
/// Runs the command lines of the Linux platform in a real POSIX shell, on a temporary directory: the fake device of the other tests plays what the scripts do,
/// these tests prove that the scripts do it (the markers, the quoting of hostile names, the permission step).
/// </summary>
/// <remarks>
/// <para>
/// The command line the platform sends to the login shell is run as <c>/bin/sh -c '&lt;command line&gt;'</c>, which is what an account whose login shell is a POSIX shell does with it.
/// No SSH, no device, and no network is involved; the tests skip themselves where there is no <c>/bin/sh</c> (Windows) or where <c>stat</c> is not the GNU or BusyBox one that
/// understands <c>-L -c %a</c> (BSD, macOS: the platform then restricts the file to its owner, which is the fallback the tests below also cover with a stand-in <c>stat</c>).
/// fish and csh are not available to the tests.
/// </para>
/// <para>
/// A stand-in for <c>stat</c> or <c>chmod</c> is a script placed first on <c>PATH</c> that exits with an error, to reach the paths a real system rarely takes.
/// </para>
/// </remarks>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
[SuppressMessage("Interoperability", "CA1416:Validate platform compatibility",
	Justification = "Every test skips itself on Windows before reaching a Unix-only call.")]
public sealed class LinuxFileScriptShellTests : IDisposable
{
	private const string SHELL = "/bin/sh";

	private static readonly byte[] _content = Encoding.ASCII.GetBytes("archive bytes");

	private readonly ScriptTempDirectory _directory = new();

	private static CancellationToken Ct => TestContext.Current.CancellationToken;

	/// <summary>Gets the mode SCP gives a new file (0644, before the umask).</summary>
	private static UnixFileMode DefaultMode => UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.GroupRead | UnixFileMode.OtherRead;

	/// <summary>File names that a shell would mangle if it interpreted them: spaces, quotes, backslashes in every position, substitutions, globs, history and comment characters.</summary>
	public static TheoryData<string> HostileNames =>
	[
		"plain.bin",
		"my file.bin",
		"it's a file",
		"'quoted'",
		"'",
		"back\\slash",
		"two\\\\slashes",
		"trailing\\",
		"\\",
		"\\'",
		"'\\",
		"\\'\\\\'",
		"$(touch injected);x",
		"`touch injected`",
		"${HOME}",
		"a;b&c|d",
		"*?[!x]",
		"!history",
		"#hash",
		"\"double\"",
		"tab\there",
		"NETTILLER_EXISTS",
		"NETTILLER_ABSENT",
	];

	/// <inheritdoc/>
	public void Dispose() => _directory.Dispose();

	/// <summary>
	/// Verifies that giving up on a shell that does not end kills it, so that the guard of the other tests leaves no child process behind.
	/// </summary>
	[Fact]
	public async Task ReadToExit_WhenItGivesUp_KillsTheShell()
	{
		Assert.SkipUnless(File.Exists(SHELL), "There is no POSIX shell here.");

		// Arrange
		ProcessStartInfo start = new(SHELL) { RedirectStandardOutput = true, RedirectStandardError = true };
		start.ArgumentList.Add("-c");
		start.ArgumentList.Add("sleep 600");
		using Process process = Process.Start(start) ?? throw new InvalidOperationException("The shell did not start.");
		using CancellationTokenSource givenUp = new();
		await givenUp.CancelAsync();

		try
		{
			// Act
			_ = await Assert.ThrowsAnyAsync<OperationCanceledException>(() => ReadToExitAsync(process, givenUp.Token));

			// Assert: the wait only lets the system report a kill that already happened; it fails the test when the shell is still running.
			await process.WaitForExitAsync(Ct).WaitAsync(TimeSpan.FromSeconds(30), Ct);
		}
		finally
		{
			process.Kill(entireProcessTree: true);
		}
	}

	/// <summary>
	/// Verifies that a name that exists reports the EXISTS marker and a name that does not reports the ABSENT marker, for every hostile name: the shell hands the name over as it is.
	/// </summary>
	[Theory]
	[MemberData(nameof(HostileNames))]
	public async Task ExistsCommand_WithAHostileName_ReportsExistsOrAbsentAndRunsNothingElse(string name)
	{
		// Arrange
		RequireShell();
		string present = _directory.WriteFile(name, _content);
		string absent = _directory.Combine(name + ".absent");

		// Act
		ShellResult existing = await RunAsync(LinuxFileTransferCommandSet.ExistsCommand(present));
		ShellResult missing = await RunAsync(LinuxFileTransferCommandSet.ExistsCommand(absent));

		// Assert
		Assert.Equal(["NETTILLER_EXISTS"], existing.Lines);
		Assert.Equal(["NETTILLER_ABSENT"], missing.Lines);
		Assert.Empty(Directory.GetFileSystemEntries(_directory.Path, "injected"));
	}

	/// <summary>
	/// Verifies the other kinds of path: a directory exists, a dangling symbolic link exists (the move would replace it), a name that starts with a dash is not read as an option,
	/// and an empty string is not a file.
	/// </summary>
	[Fact]
	public async Task ExistsCommand_WithADirectoryADanglingLinkADashNameAndNothing_AnswersEach()
	{
		// Arrange
		RequireShell();
		string directory = _directory.Combine("dir");
		Directory.CreateDirectory(directory);
		string dangling = _directory.Combine("dangling");
		ScriptTempDirectory.CreateLinkOrSkip(dangling, _directory.Combine("nowhere"), directory: false);
		_ = _directory.WriteFile("-rf", _content);

		// Act
		ShellResult forDirectory = await RunAsync(LinuxFileTransferCommandSet.ExistsCommand(directory));
		ShellResult forLink = await RunAsync(LinuxFileTransferCommandSet.ExistsCommand(dangling));
		ShellResult forDash = await RunAsync(LinuxFileTransferCommandSet.ExistsCommand("-rf"), workingDirectory: _directory.Path);
		ShellResult forNothing = await RunAsync(LinuxFileTransferCommandSet.ExistsCommand(string.Empty));

		// Assert
		Assert.Equal(["NETTILLER_EXISTS"], forDirectory.Lines);
		Assert.Equal(["NETTILLER_EXISTS"], forLink.Lines);
		Assert.Equal(["NETTILLER_EXISTS"], forDash.Lines);
		Assert.Equal(["NETTILLER_ABSENT"], forNothing.Lines);
	}

	/// <summary>
	/// Verifies that the move replaces the destination with the staged file for every hostile name, prints the MOVED marker, and leaves nothing behind.
	/// </summary>
	[Theory]
	[MemberData(nameof(HostileNames))]
	public async Task MoveCommand_WithAHostileDestination_ReplacesItAndPrintsTheMarker(string name)
	{
		// Arrange
		RequireShell();
		string destination = _directory.WriteFile(name, Encoding.ASCII.GetBytes("old"));
		string staged = _directory.WriteFile(".nettiller-t0k.part/upload", _content);

		// Act
		ShellResult result = await RunAsync(LinuxFileTransferCommandSet.MoveCommand(staged, destination));

		// Assert
		Assert.Equal(["NETTILLER_MOVED"], result.Lines);
		Assert.Equal(_content, await File.ReadAllBytesAsync(destination, Ct));
		Assert.False(File.Exists(staged));
		Assert.False(Directory.Exists(_directory.Combine(".nettiller-t0k.part")));
		Assert.Empty(Directory.GetFileSystemEntries(_directory.Path, "injected"));
	}

	/// <summary>
	/// Verifies that a staging directory that cannot be removed after the move (something else is in it) never fails the move: the file is in place, the marker is printed, and the
	/// directory is left as it is (<c>rmdir</c> removes only an empty directory).
	/// </summary>
	[Fact]
	public async Task MoveCommand_WhenTheStagingDirectoryIsNotEmpty_StillMovesAndLeavesTheDirectory()
	{
		// Arrange
		RequireShell();
		string destination = _directory.WriteFile("dest.bin", Encoding.ASCII.GetBytes("old"));
		string staged = _directory.WriteFile(".nettiller-t0k.part/upload", _content);
		string other = _directory.WriteFile(".nettiller-t0k.part/other", Encoding.ASCII.GetBytes("other"));

		// Act
		ShellResult result = await RunAsync(LinuxFileTransferCommandSet.MoveCommand(staged, destination));

		// Assert
		Assert.Equal(["NETTILLER_MOVED"], result.Lines);
		Assert.Equal(_content, await File.ReadAllBytesAsync(destination, Ct));
		Assert.True(File.Exists(other));
	}

	/// <summary>
	/// Verifies that a directory at the destination is refused (no marker, nothing moved into it) and that a staged file that is missing prints no marker either.
	/// </summary>
	[Fact]
	public async Task MoveCommand_OverADirectoryOrWithoutAStagedFile_PrintsNoMarker()
	{
		// Arrange
		RequireShell();
		string directory = _directory.Combine("dir");
		Directory.CreateDirectory(directory);
		string staged = _directory.WriteFile(".nettiller-t0k.part/upload", _content);

		// Act
		ShellResult overDirectory = await RunAsync(LinuxFileTransferCommandSet.MoveCommand(staged, directory));
		ShellResult withoutStaged = await RunAsync(LinuxFileTransferCommandSet.MoveCommand(_directory.Combine(".nettiller-t9.part", "upload"), _directory.Combine("target.bin")));

		// Assert
		Assert.DoesNotContain("NETTILLER_MOVED", overDirectory.Lines);
		Assert.Empty(Directory.GetFileSystemEntries(directory));
		Assert.True(File.Exists(staged));
		Assert.True(Directory.Exists(_directory.Combine(".nettiller-t0k.part")));
		Assert.DoesNotContain("NETTILLER_MOVED", withoutStaged.Lines);
		Assert.False(File.Exists(_directory.Combine("target.bin")));
	}

	/// <summary>
	/// Verifies that a symbolic link at the destination is replaced by the file, not written through: the file the link pointed to keeps its content.
	/// </summary>
	[Fact]
	public async Task MoveCommand_OverASymbolicLink_ReplacesTheLinkAndLeavesItsTarget()
	{
		// Arrange
		RequireShell();
		string target = _directory.WriteFile("target.bin", Encoding.ASCII.GetBytes("target"));
		string link = _directory.Combine("link.bin");
		ScriptTempDirectory.CreateLinkOrSkip(link, target, directory: false);
		string staged = _directory.WriteFile(".nettiller-t0k.part/upload", _content);

		// Act
		ShellResult result = await RunAsync(LinuxFileTransferCommandSet.MoveCommand(staged, link));

		// Assert
		Assert.Equal(["NETTILLER_MOVED"], result.Lines);
		Assert.Null(new FileInfo(link).LinkTarget);
		Assert.Equal(_content, await File.ReadAllBytesAsync(link, Ct));
		Assert.Equal(Encoding.ASCII.GetBytes("target"), await File.ReadAllBytesAsync(target, Ct));
	}

	/// <summary>
	/// Verifies the permission step against real files: the permission bits of the destination reach the staged file, a private file stays private, an executable stays
	/// executable, a symbolic link is followed (its own mode is 0777), and the special bits (setuid, setgid, sticky) are never copied.
	/// </summary>
	[Theory]
	[InlineData(UnixFileMode.UserRead | UnixFileMode.UserWrite, UnixFileMode.UserRead | UnixFileMode.UserWrite)]
	[InlineData(UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.UserExecute | UnixFileMode.GroupRead | UnixFileMode.GroupExecute | UnixFileMode.OtherRead | UnixFileMode.OtherExecute, UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.UserExecute | UnixFileMode.GroupRead | UnixFileMode.GroupExecute | UnixFileMode.OtherRead | UnixFileMode.OtherExecute)]
	[InlineData(UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.GroupRead, UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.GroupRead)]
	[InlineData(UnixFileMode.UserRead, UnixFileMode.UserRead)]
	[InlineData(UnixFileMode.None, UnixFileMode.None)]
	[InlineData(UnixFileMode.SetUser | UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.UserExecute, UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.UserExecute)]
	[InlineData(UnixFileMode.SetGroup | UnixFileMode.StickyBit | UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.GroupRead | UnixFileMode.GroupWrite, UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.GroupRead | UnixFileMode.GroupWrite)]
	public async Task ModeCommand_OverAnExistingFile_CopiesTheModeAndDropsTheSpecialBits(UnixFileMode destinationMode, UnixFileMode expected)
	{
		// Arrange
		await RequireShellAndStatAsync();
		string destination = _directory.WriteFile("dest.bin", Encoding.ASCII.GetBytes("old"));
		File.SetUnixFileMode(destination, destinationMode);
		string staged = _directory.WriteFile(".nettiller-t0k.part/upload", _content);
		File.SetUnixFileMode(staged, DefaultMode);

		// Act
		ShellResult result = await RunAsync(LinuxFileTransferCommandSet.ModeCommand(staged, destination));

		// Assert
		Assert.Equal(["NETTILLER_MODE_COPIED"], result.Lines);
		Assert.Equal(expected, File.GetUnixFileMode(staged));
	}

	/// <summary>
	/// Verifies that a symbolic link at the destination gives the mode of the file it points to, not its own (0777, which would be world-writable).
	/// </summary>
	[Fact]
	public async Task ModeCommand_OverASymbolicLink_CopiesTheModeOfTheTarget()
	{
		// Arrange
		await RequireShellAndStatAsync();
		string target = _directory.WriteFile("target.bin", Encoding.ASCII.GetBytes("target"));
		File.SetUnixFileMode(target, UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.GroupRead);
		string link = _directory.Combine("link.bin");
		ScriptTempDirectory.CreateLinkOrSkip(link, target, directory: false);
		string staged = _directory.WriteFile(".nettiller-t0k.part/upload", _content);
		File.SetUnixFileMode(staged, DefaultMode);

		// Act
		ShellResult result = await RunAsync(LinuxFileTransferCommandSet.ModeCommand(staged, link));

		// Assert
		Assert.Equal(["NETTILLER_MODE_COPIED"], result.Lines);
		Assert.Equal(UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.GroupRead, File.GetUnixFileMode(staged));
	}

	/// <summary>
	/// Verifies that a destination that does not exist (or a link that dangles) has nothing to preserve: the staged file keeps the mode it has.
	/// </summary>
	[Fact]
	public async Task ModeCommand_WithoutAnExistingDestination_LeavesTheModeAlone()
	{
		// Arrange
		await RequireShellAndStatAsync();
		string staged = _directory.WriteFile(".nettiller-t0k.part/upload", _content);
		File.SetUnixFileMode(staged, DefaultMode);
		string dangling = _directory.Combine("dangling");
		ScriptTempDirectory.CreateLinkOrSkip(dangling, _directory.Combine("nowhere"), directory: false);

		// Act
		ShellResult missing = await RunAsync(LinuxFileTransferCommandSet.ModeCommand(staged, _directory.Combine("absent.bin")));
		ShellResult forLink = await RunAsync(LinuxFileTransferCommandSet.ModeCommand(staged, dangling));

		// Assert
		Assert.Equal(["NETTILLER_MODE_DEFAULT"], missing.Lines);
		Assert.Equal(["NETTILLER_MODE_DEFAULT"], forLink.Lines);
		Assert.Equal(DefaultMode, File.GetUnixFileMode(staged));
	}

	/// <summary>
	/// Verifies that a system whose <c>stat</c> cannot report the mode restricts the staged file to its owner (never the wider default) when there is a file to replace.
	/// </summary>
	[Fact]
	public async Task ModeCommand_WhenStatFails_RestrictsTheStagedFileToItsOwner()
	{
		// Arrange
		RequireShell();
		string destination = _directory.WriteFile("dest.bin", Encoding.ASCII.GetBytes("old"));
		string staged = _directory.WriteFile(".nettiller-t0k.part/upload", _content);
		File.SetUnixFileMode(staged, DefaultMode);
		string standIns = WriteFailingTool("stat");

		// Act
		ShellResult result = await RunAsync(LinuxFileTransferCommandSet.ModeCommand(staged, destination), standIns: standIns);

		// Assert
		Assert.Equal(["NETTILLER_MODE_RESTRICTED"], result.Lines);
		Assert.Equal(UnixFileMode.UserRead | UnixFileMode.UserWrite, File.GetUnixFileMode(staged));
	}

	/// <summary>
	/// Verifies that a chmod that fails is reported (and changes nothing), and that the move that follows still works.
	/// </summary>
	[Fact]
	public async Task ModeCommand_WhenChmodFails_ReportsFailedAndTheMoveStillWorks()
	{
		// Arrange
		await RequireShellAndStatAsync();
		string destination = _directory.WriteFile("dest.bin", Encoding.ASCII.GetBytes("old"));
		File.SetUnixFileMode(destination, UnixFileMode.UserRead | UnixFileMode.UserWrite);
		string staged = _directory.WriteFile(".nettiller-t0k.part/upload", _content);
		File.SetUnixFileMode(staged, DefaultMode);
		string standIns = WriteFailingTool("chmod");

		// Act
		ShellResult mode = await RunAsync(LinuxFileTransferCommandSet.ModeCommand(staged, destination), standIns: standIns);
		UnixFileMode stagedMode = File.GetUnixFileMode(staged);
		ShellResult move = await RunAsync(LinuxFileTransferCommandSet.MoveCommand(staged, destination), standIns: standIns);

		// Assert: nothing changed the staged file's mode, and the move went ahead with the file as it was.
		Assert.Equal(["NETTILLER_MODE_FAILED"], mode.Lines);
		Assert.Equal(DefaultMode, stagedMode);
		Assert.Equal(["NETTILLER_MOVED"], move.Lines);
		Assert.Equal(_content, await File.ReadAllBytesAsync(destination, Ct));
		Assert.Equal(DefaultMode, File.GetUnixFileMode(destination));
	}

	/// <summary>
	/// Verifies a whole commit as the platform runs it, in a real shell: a private file that is replaced stays private.
	/// </summary>
	[Fact]
	public async Task ModeThenMove_OverAPrivateFile_LeavesAPrivateFileWithTheNewContent()
	{
		// Arrange
		await RequireShellAndStatAsync();
		string destination = _directory.WriteFile("dest.bin", Encoding.ASCII.GetBytes("old secrets"));
		File.SetUnixFileMode(destination, UnixFileMode.UserRead | UnixFileMode.UserWrite);
		string staged = _directory.WriteFile(".nettiller-t0k.part/upload", _content);
		File.SetUnixFileMode(staged, DefaultMode);

		// Act
		ShellResult mode = await RunAsync(LinuxFileTransferCommandSet.ModeCommand(staged, destination));
		ShellResult move = await RunAsync(LinuxFileTransferCommandSet.MoveCommand(staged, destination));

		// Assert
		Assert.Equal(["NETTILLER_MODE_COPIED"], mode.Lines);
		Assert.Equal(["NETTILLER_MOVED"], move.Lines);
		Assert.Equal(UnixFileMode.UserRead | UnixFileMode.UserWrite, File.GetUnixFileMode(destination));
		Assert.Equal(_content, await File.ReadAllBytesAsync(destination, Ct));
	}

	/// <summary>
	/// Verifies that the delete removes the file for every hostile name, is silent for a file that is already gone, and never removes a directory.
	/// </summary>
	[Theory]
	[MemberData(nameof(HostileNames))]
	public async Task DeleteCommand_WithAHostileName_RemovesTheFileSilently(string name)
	{
		// Arrange
		RequireShell();
		string path = _directory.WriteFile(name, _content);

		// Act
		ShellResult removed = await RunAsync(LinuxFileTransferCommandSet.DeleteCommand(path));
		ShellResult again = await RunAsync(LinuxFileTransferCommandSet.DeleteCommand(path));

		// Assert
		Assert.False(File.Exists(path));
		Assert.Empty(removed.Lines);
		Assert.Empty(again.Lines);
		Assert.Empty(Directory.GetFileSystemEntries(_directory.Path, "injected"));
	}

	/// <summary>
	/// Verifies that the delete leaves a directory alone and says nothing about it.
	/// </summary>
	[Fact]
	public async Task DeleteCommand_OnADirectory_LeavesItAndPrintsNothing()
	{
		// Arrange
		RequireShell();
		string directory = _directory.Combine("dir");
		Directory.CreateDirectory(directory);

		// Act
		ShellResult result = await RunAsync(LinuxFileTransferCommandSet.DeleteCommand(directory));

		// Assert
		Assert.True(Directory.Exists(directory));
		Assert.Empty(result.Lines);
	}

	/// <summary>
	/// Verifies that the staging directory is created with exactly mode 700 whatever umask the account has (a permissive <c>umask 000</c> included): nobody but its owner can enter it, so
	/// the file SCP creates in it with the server's default mode (typically 0644) cannot be read by another account. The name of the parent directory is hostile on purpose: the shell hands it over as it is.
	/// </summary>
	[Theory]
	[MemberData(nameof(HostileNames))]
	public async Task StageCommand_WithAnyUmaskAndAHostileParent_CreatesADirectoryOnlyItsOwnerCanEnter(string parentName)
	{
		// Arrange
		RequireShell();
		string parent = _directory.Combine(parentName);
		Directory.CreateDirectory(parent);
		string staging = System.IO.Path.Combine(parent, ".nettiller-t0k.part");

		// Act
		ShellResult result = await RunAsync("umask 000; " + LinuxFileTransferCommandSet.StageCommand(staging));

		// Assert
		Assert.Equal(["NETTILLER_STAGED"], result.Lines);
		Assert.Equal(UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.UserExecute, File.GetUnixFileMode(staging));
		Assert.Empty(Directory.GetFileSystemEntries(_directory.Path, "injected"));
	}

	/// <summary>
	/// Verifies that a name that is taken is refused (no marker, and what is in the directory is untouched, because <c>mkdir</c> is never given <c>-p</c>), and that a parent that does not
	/// exist is refused too.
	/// </summary>
	[Fact]
	public async Task StageCommand_WhenTheNameIsTakenOrTheParentIsMissing_PrintsNoMarker()
	{
		// Arrange
		RequireShell();
		string taken = _directory.Combine(".nettiller-t0k.part");
		string kept = _directory.WriteFile(".nettiller-t0k.part/upload", _content);

		// Act
		ShellResult again = await RunAsync(LinuxFileTransferCommandSet.StageCommand(taken));
		ShellResult withoutParent = await RunAsync(LinuxFileTransferCommandSet.StageCommand(_directory.Combine("missing", ".nettiller-t0k.part")));

		// Assert
		Assert.DoesNotContain("NETTILLER_STAGED", again.Lines);
		Assert.Equal(_content, await File.ReadAllBytesAsync(kept, Ct));
		Assert.DoesNotContain("NETTILLER_STAGED", withoutParent.Lines);
		Assert.False(Directory.Exists(_directory.Combine("missing")));
	}

	/// <summary>
	/// Verifies that the cleanup of a staged file removes the file and then its staging directory for every hostile name, is silent when both are already gone, and leaves a directory that
	/// holds something else alone.
	/// </summary>
	[Theory]
	[MemberData(nameof(HostileNames))]
	public async Task DeleteStagedCommand_WithAHostileParent_RemovesTheFileAndTheDirectorySilently(string parentName)
	{
		// Arrange
		RequireShell();
		string staged = _directory.WriteFile(System.IO.Path.Combine(parentName, ".nettiller-t0k.part", "upload"), _content);
		string directory = System.IO.Path.GetDirectoryName(staged)!;

		// Act
		ShellResult removed = await RunAsync(LinuxFileTransferCommandSet.DeleteStagedCommand(staged));
		ShellResult again = await RunAsync(LinuxFileTransferCommandSet.DeleteStagedCommand(staged));

		// Assert
		Assert.False(File.Exists(staged));
		Assert.False(Directory.Exists(directory));
		Assert.True(Directory.Exists(_directory.Combine(parentName)));
		Assert.Empty(removed.Lines);
		Assert.Empty(again.Lines);
		Assert.Empty(Directory.GetFileSystemEntries(_directory.Path, "injected"));
	}

	/// <summary>
	/// Verifies that the cleanup never removes a directory that is not empty: something else in it stays, and the command says nothing.
	/// </summary>
	[Fact]
	public async Task DeleteStagedCommand_WhenTheDirectoryHoldsSomethingElse_LeavesItAndPrintsNothing()
	{
		// Arrange
		RequireShell();
		string staged = _directory.WriteFile(".nettiller-t0k.part/upload", _content);
		string other = _directory.WriteFile(".nettiller-t0k.part/other", Encoding.ASCII.GetBytes("other"));

		// Act
		ShellResult result = await RunAsync(LinuxFileTransferCommandSet.DeleteStagedCommand(staged));

		// Assert
		Assert.False(File.Exists(staged));
		Assert.True(File.Exists(other));
		Assert.Empty(result.Lines);
	}

	/// <summary>
	/// Verifies a whole staged upload as the platform runs it, in a real shell, for the permissions of a private file: the private directory is created, a file is put in it the way SCP
	/// does (with the default mode), the mode step and the move follow, and nothing is left but a private file with the new content.
	/// </summary>
	[Fact]
	public async Task StageThenModeThenMove_OverAPrivateFile_LeavesOnlyAPrivateFileWithTheNewContent()
	{
		// Arrange
		await RequireShellAndStatAsync();
		string destination = _directory.WriteFile("dest.bin", Encoding.ASCII.GetBytes("old secrets"));
		File.SetUnixFileMode(destination, UnixFileMode.UserRead | UnixFileMode.UserWrite);
		string staged = new LinuxFileTransferCommandSet().GetStagingPath(destination, "t0k");
		string staging = LinuxFileTransferCommandSet.StagingDirectory(staged);

		// Act
		ShellResult stage = await RunAsync("umask 022; " + LinuxFileTransferCommandSet.StageCommand(staging));
		await File.WriteAllBytesAsync(staged, _content, Ct);
		File.SetUnixFileMode(staged, DefaultMode);
		ShellResult mode = await RunAsync(LinuxFileTransferCommandSet.ModeCommand(staged, destination));
		ShellResult move = await RunAsync(LinuxFileTransferCommandSet.MoveCommand(staged, destination));

		// Assert
		Assert.Equal(["NETTILLER_STAGED"], stage.Lines);
		Assert.Equal(["NETTILLER_MODE_COPIED"], mode.Lines);
		Assert.Equal(["NETTILLER_MOVED"], move.Lines);
		Assert.Equal(UnixFileMode.UserRead | UnixFileMode.UserWrite, File.GetUnixFileMode(destination));
		Assert.Equal(_content, await File.ReadAllBytesAsync(destination, Ct));
		Assert.False(Directory.Exists(staging));
		Assert.Equal([destination], Directory.GetFileSystemEntries(_directory.Path));
	}

	private static void RequireShell()
	{
		Assert.SkipWhen(OperatingSystem.IsWindows(), "These tests run the command lines in a POSIX shell.");
		Assert.SkipUnless(File.Exists(SHELL), $"There is no {SHELL} here.");
	}

	private async Task RequireShellAndStatAsync()
	{
		RequireShell();
		ShellResult probe = await RunAsync($"stat -L -c %a -- '{_directory.Path}'");
		Assert.SkipUnless(probe.ExitCode == 0 && probe.Lines.Count == 1, "This system's stat does not understand -L -c %a (BSD, macOS); the platform restricts the file to its owner there.");
	}

	/// <summary>Writes a stand-in for a tool that fails at once, into a directory that <see cref="RunAsync"/> puts first on the path.</summary>
	private string WriteFailingTool(string name)
	{
		string directory = _directory.Combine("bin");
		Directory.CreateDirectory(directory);
		string tool = System.IO.Path.Combine(directory, name);
		File.WriteAllText(tool, "#!/bin/sh\nexit 1\n");
		File.SetUnixFileMode(tool, UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.UserExecute);
		return directory;
	}

	private async Task<ShellResult> RunAsync(string commandLine, string? workingDirectory = null, string? standIns = null)
	{
		ProcessStartInfo start = new(SHELL)
		{
			RedirectStandardOutput = true,
			RedirectStandardError = true,
			RedirectStandardInput = true,
			WorkingDirectory = workingDirectory ?? _directory.Path,
		};
		start.ArgumentList.Add("-c");
		start.ArgumentList.Add(commandLine);
		if (standIns is not null)
		{
			start.Environment["PATH"] = standIns + System.IO.Path.PathSeparator + Environment.GetEnvironmentVariable("PATH");
		}

		using Process process = Process.Start(start) ?? throw new InvalidOperationException("The shell did not start.");
		process.StandardInput.Close();

		// A guard against a hung child, not a wait: the shell answers at once, and the token stops the test run.
		using CancellationTokenSource guard = CancellationTokenSource.CreateLinkedTokenSource(Ct);
		guard.CancelAfter(TimeSpan.FromSeconds(60));
		string text = await ReadToExitAsync(process, guard.Token);
		return new ShellResult(process.ExitCode, [.. text.Split('\n', StringSplitOptions.RemoveEmptyEntries).Select(static line => line.TrimEnd('\r'))]);
	}

	// Reads what the shell printed and waits for it to exit. Disposing a Process only releases its handle, so a shell that is still running when this gives up is killed here, with its children.
	private static async Task<string> ReadToExitAsync(Process process, CancellationToken cancellationToken)
	{
		try
		{
			Task<string> output = process.StandardOutput.ReadToEndAsync(cancellationToken);
			Task<string> error = process.StandardError.ReadToEndAsync(cancellationToken);
			await process.WaitForExitAsync(cancellationToken);
			string text = await output;
			_ = await error;
			return text;
		}
		finally
		{
			if (!process.HasExited)
			{
				process.Kill(entireProcessTree: true);
			}
		}
	}

	private sealed record ShellResult(int ExitCode, IReadOnlyList<string> Lines);
}
