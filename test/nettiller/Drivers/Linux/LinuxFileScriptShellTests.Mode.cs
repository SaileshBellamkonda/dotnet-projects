// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Drivers.Linux;

public sealed partial class LinuxFileScriptShellTests
{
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
}
