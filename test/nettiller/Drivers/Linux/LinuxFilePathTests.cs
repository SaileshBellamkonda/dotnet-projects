// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Drivers.Linux;

/// <summary>
/// Tests of the checks and the arithmetic of paths in the command set of the file transfer to a Linux host, which need no device: the validation of a directory, of a remote path and of the path of an SCP channel, the split of a path into a file system and a path, the join
/// of a directory and a name, and the directory that a free-space query uses when the request names none.
/// </summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class LinuxFilePathTests
{
	private readonly ManualTimeProvider _time = new();

	private readonly LinuxFileTransferCommandSet _platform = new();

	private static CancellationToken Ct => TestSessions.Token;

	/// <summary>
	/// Verifies that the empty directory (the default one) and an absolute directory are accepted as a file system, whatever they hold besides control characters.
	/// </summary>
	/// <param name="fileSystem">The directory.</param>
	[Theory]
	[InlineData("")]
	[InlineData("/")]
	[InlineData("/var/tmp")]
	[InlineData("/srv/with space/data")]
	[InlineData("/srv/it's")]
	public void ValidateFileSystem_WithTheDefaultOrAnAbsoluteDirectory_Accepts(string fileSystem)
	{
		// Arrange
		ArgumentNullException.ThrowIfNull(fileSystem);

		// Act
		Exception? thrown = Record.Exception(() => _platform.ValidateFileSystem(fileSystem));

		// Assert
		Assert.Null(thrown);
	}

	/// <summary>
	/// Verifies that a relative directory is refused as a file system with the fixed message, and that a directory with a control character is refused with the message of the control character and never quotes the text.
	/// </summary>
	/// <param name="fileSystem">The directory.</param>
	/// <param name="message">The fixed message.</param>
	[Theory]
	[InlineData("var/tmp", "The file system of a Linux device must be an absolute directory.")]
	[InlineData("./data", "The file system of a Linux device must be an absolute directory.")]
	[InlineData("~", "The file system of a Linux device must be an absolute directory.")]
	[InlineData("/var/tmp\n", "The file system contains a control character.")]
	[InlineData("/var/\ttmp", "The file system contains a control character.")]
	[InlineData("/var/tmp\0", "The file system contains a control character.")]
	[InlineData("\u001b[2J/var", "The file system contains a control character.")]
	public void ValidateFileSystem_WithARelativeDirectoryOrAControlCharacter_Throws(string fileSystem, string message)
	{
		// Arrange
		ArgumentNullException.ThrowIfNull(fileSystem);
		ArgumentNullException.ThrowIfNull(message);

		// Act
		DeviceFileTransferException exception = Assert.Throws<DeviceFileTransferException>(() => _platform.ValidateFileSystem(fileSystem));

		// Assert
		Assert.Equal(message, exception.Message);
	}

	/// <summary>
	/// Verifies that a remote path is accepted whatever it holds besides control characters (a relative path, one with blanks, quotes or a backslash: the quoting is the job of the commands) and refused with the fixed message when it holds a control character.
	/// </summary>
	/// <param name="remotePath">The path.</param>
	/// <param name="accepted">Whether the path is accepted.</param>
	[Theory]
	[InlineData("/var/tmp/backup.tgz", true)]
	[InlineData("backup.tgz", true)]
	[InlineData("/var/tmp/with space/it's.bin", true)]
	[InlineData("/var/tmp/back\\slash.bin", true)]
	[InlineData("", true)]
	[InlineData("/var/tmp/a\nb", false)]
	[InlineData("/var/tmp/a\tb", false)]
	[InlineData("/var/tmp/a\0", false)]
	[InlineData("/var/tmp/a\u001b", false)]
	public void ValidateRemotePath_RefusesOnlyAControlCharacter(string remotePath, bool accepted)
	{
		// Arrange
		ArgumentNullException.ThrowIfNull(remotePath);

		// Act
		Exception? thrown = Record.Exception(() => _platform.ValidateRemotePath(remotePath));

		// Assert
		if (accepted)
		{
			Assert.Null(thrown);
		}
		else
		{
			Assert.Equal("The remote path contains a control character.", Assert.IsType<DeviceFileTransferException>(thrown).Message);
		}
	}

	/// <summary>
	/// Verifies that the path of an SCP channel is refused with the fixed message only when it holds a backslash, and accepted otherwise, whatever else it holds.
	/// </summary>
	/// <param name="fullPath">The path.</param>
	/// <param name="accepted">Whether the path is accepted.</param>
	[Theory]
	[InlineData("/var/tmp/backup.tgz", true)]
	[InlineData("/var/tmp/with space/it's.bin", true)]
	[InlineData("/var/tmp/\"quoted\"", true)]
	[InlineData("", true)]
	[InlineData("/var/tmp/back\\slash.bin", false)]
	[InlineData("\\", false)]
	public void ValidateChannelPath_RefusesOnlyABackslash(string fullPath, bool accepted)
	{
		// Arrange
		ArgumentNullException.ThrowIfNull(fullPath);

		// Act
		Exception? thrown = Record.Exception(() => _platform.ValidateChannelPath(fullPath));

		// Assert
		if (accepted)
		{
			Assert.Null(thrown);
		}
		else
		{
			Assert.Equal("The remote path of an SCP transfer cannot contain a backslash: shells disagree about a backslash inside quotes.", Assert.IsType<DeviceFileTransferException>(thrown).Message);
		}
	}

	/// <summary>
	/// Verifies that the split gives an absolute path the empty file system and the whole path, and any other path no file system and the whole path.
	/// </summary>
	/// <param name="remotePath">The path.</param>
	/// <param name="fileSystemIsEmpty">Whether the file system is the empty string; otherwise it is <see langword="null"/>.</param>
	[Theory]
	[InlineData("/var/tmp/backup.tgz", true)]
	[InlineData("/", true)]
	[InlineData("backup.tgz", false)]
	[InlineData("sub/backup.tgz", false)]
	[InlineData("", false)]
	public void Split_OfAPath_GivesTheEmptyFileSystemForAnAbsolutePathAndNoneOtherwise(string remotePath, bool fileSystemIsEmpty)
	{
		// Arrange
		ArgumentNullException.ThrowIfNull(remotePath);

		// Act
		RemoteLocation location = _platform.Split(remotePath);

		// Assert
		Assert.Equal(fileSystemIsEmpty ? string.Empty : null, location.FileSystem);
		Assert.Equal(remotePath, location.Path);
	}

	/// <summary>
	/// Verifies the join of a directory and a path: the empty directory or an absolute path stand for themselves, and a relative path is put after the directory with exactly one slash, whatever slashes end the directory.
	/// </summary>
	/// <param name="fileSystem">The directory.</param>
	/// <param name="path">The path.</param>
	/// <param name="expected">The joined path.</param>
	[Theory]
	[InlineData("/srv", "x.bin", "/srv/x.bin")]
	[InlineData("/srv/", "x.bin", "/srv/x.bin")]
	[InlineData("/srv//", "x.bin", "/srv/x.bin")]
	[InlineData("/", "x.bin", "/x.bin")]
	[InlineData("/srv", "sub/x.bin", "/srv/sub/x.bin")]
	[InlineData("", "x.bin", "x.bin")]
	[InlineData("", "/abs/x.bin", "/abs/x.bin")]
	[InlineData("/srv", "/abs/x.bin", "/abs/x.bin")]
	public void Join_OfADirectoryAndAPath_PutsARelativePathAfterTheDirectory(string fileSystem, string path, string expected)
	{
		// Arrange
		ArgumentNullException.ThrowIfNull(fileSystem);
		ArgumentNullException.ThrowIfNull(path);
		ArgumentNullException.ThrowIfNull(expected);

		// Act
		string joined = _platform.Join(fileSystem, path);

		// Assert
		Assert.Equal(expected, joined);
	}

	/// <summary>
	/// Verifies that every check and every piece of path arithmetic checks its arguments first and names them.
	/// </summary>
	[Fact]
	public void TheChecksAndTheArithmetic_WithANullArgument_ThrowAndNameTheArgument()
	{
		// Act
		string?[] names =
		[
			Assert.Throws<ArgumentNullException>(() => _platform.ValidateFileSystem(null!)).ParamName,
			Assert.Throws<ArgumentNullException>(() => _platform.ValidateRemotePath(null!)).ParamName,
			Assert.Throws<ArgumentNullException>(() => _platform.ValidateChannelPath(null!)).ParamName,
			Assert.Throws<ArgumentNullException>(() => _platform.Split(null!)).ParamName,
			Assert.Throws<ArgumentNullException>(() => _platform.Join(null!, "x")).ParamName,
			Assert.Throws<ArgumentNullException>(() => _platform.Join("/srv", null!)).ParamName,
		];

		// Assert
		Assert.Equal(["fileSystem", "remotePath", "fullPath", "remotePath", "fileSystem", "path"], names);
	}

	/// <summary>
	/// Verifies that a free-space query without a directory in the request asks about the directory that holds the file: the parent of the path, the root for a file in the root and for a path without a directory.
	/// </summary>
	/// <param name="fullPath">The path of the file.</param>
	/// <param name="directory">The directory that the query names.</param>
	/// <returns>A task that completes when the checks are done.</returns>
	[Theory]
	[InlineData("/var/tmp/backup.tgz", "/var/tmp")]
	[InlineData("/backup.tgz", "/")]
	[InlineData("backup.tgz", "/")]
	[InlineData("/a/b/c/d.bin", "/a/b/c")]
	public async Task GetFreeSpaceAsync_WithoutADirectory_AsksAboutTheParentOfThePath(string fullPath, string directory)
	{
		// Arrange
		ArgumentNullException.ThrowIfNull(fullPath);
		ArgumentNullException.ThrowIfNull(directory);
		ScriptedLinuxFileDevice device = new();
		ScriptedDeviceTransport transport = device.Attach(_time);
		await using DeviceSession session = await TestSessions.OpenAsync("linux", transport, _time);

		// Act
		long free = await _platform.GetFreeSpaceAsync(session, string.Empty, fullPath, Ct);

		// Assert
		Assert.Equal([$"df -Pk -- '{directory}'"], device.Commands);
		Assert.True(free > 0);
	}
}
