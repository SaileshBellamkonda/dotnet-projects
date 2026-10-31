// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Drivers.Cisco;

/// <summary>
/// Tests of the parts of <see cref="CiscoIosFileTransferCommandSet"/> that need no transcript of a device or that a transcript row of the other test classes does not reach: the validation of a remote path (the characters that the command line of the device treats specially,
/// white space, control characters, an empty path), the split of a remote path into its file system and its path, the join of the two, a path that names no file, a listing that holds no row for the file, the limits of the free space figure, and the null guards of the members.
/// </summary>
/// <remarks>
/// Every expectation is a fixed literal. The command set is internal to the package and reached through the internals that the package grants to this project; the replies of the device are written by the tests on top of the scripted router, as in the tests of the reply readers.
/// </remarks>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class CiscoFileTransferCommandSetTests
{
	private const string IMAGE = "flash:/image.bin";

	private const string ROW = "    1  -rw-  123456  Jan  1 2024 00:00:00 +00:00  ";

	private const string FOOTER = "\r\n1651507200 bytes total (1200000000 bytes free)\r\n";

	private const string REFUSED_CHARACTER_MESSAGE = "The remote path contains a character that the device command line does not accept in a file name.";

	private const string CONTROL_CHARACTER_MESSAGE = "The remote path contains a control character.";

	private readonly ManualTimeProvider _time = new();

	private readonly CiscoIosFileTransferCommandSet _platform = new();

	private static CancellationToken Ct => TestSessions.Token;

	/// <summary>
	/// Verifies that a remote path that holds no character the command line refuses is accepted: a path with or without a file system, characters that the command line takes as they are, a single character, and a letter outside ASCII.
	/// </summary>
	/// <param name="path">The remote path.</param>
	[Theory]
	[InlineData("flash:/image.bin")]
	[InlineData("image.bin")]
	[InlineData("x")]
	[InlineData("flash:")]
	[InlineData("/")]
	[InlineData(":")]
	[InlineData("a:b")]
	[InlineData("flash:/a/b-c_d.e+f@g,h=i~j#k%l(m)[n]{o}")]
	[InlineData("flash:/caf\u00E9.bin")]
	public void ValidateRemotePath_WithAPathOfAllowedCharacters_Accepts(string path)
	{
		// Act
		Exception? failure = Record.Exception(() => _platform.ValidateRemotePath(path));

		// Assert
		Assert.Null(failure);
	}

	/// <summary>
	/// Verifies that a remote path that holds a character that the command line treats specially (a wild card, the help key, the output modifier, a separator of commands, a quote, a redirection, an escape, the history mark, the variable mark) or white space of any kind is refused with
	/// the fixed message, wherever the character stands, and that the message does not quote the path.
	/// </summary>
	/// <param name="path">The remote path.</param>
	[Theory]
	[InlineData("flash:/a*b")]
	[InlineData("flash:/a?b")]
	[InlineData("flash:/a|b")]
	[InlineData("flash:/a;b")]
	[InlineData("flash:/a&b")]
	[InlineData("flash:/a$b")]
	[InlineData("flash:/a`b")]
	[InlineData("flash:/a'b")]
	[InlineData("flash:/a\"b")]
	[InlineData("flash:/a\\b")]
	[InlineData("flash:/a<b")]
	[InlineData("flash:/a>b")]
	[InlineData("flash:/a!b")]
	[InlineData("*")]
	[InlineData("image.bin?")]
	[InlineData("flash:/a b")]
	[InlineData(" flash:/a")]
	[InlineData("flash:/a ")]
	[InlineData("flash:/a\u00A0b")]
	[InlineData("flash:/a\u2003b")]
	public void ValidateRemotePath_WithACharacterTheCommandLineRefuses_ThrowsAFixedMessage(string path)
	{
		// Act
		DeviceFileTransferException failure = Assert.Throws<DeviceFileTransferException>(() => _platform.ValidateRemotePath(path));

		// Assert
		Assert.Equal(REFUSED_CHARACTER_MESSAGE, failure.Message);
		Assert.Equal(NetTillerFailureKind.FileTransferFailed, failure.FailureKind);
	}

	/// <summary>
	/// Verifies that a remote path that holds a control character, white space among them, is refused with the message about control characters before any other check, and that the message does not quote the path.
	/// </summary>
	/// <param name="path">The remote path.</param>
	[Theory]
	[InlineData("flash:/a\tb")]
	[InlineData("flash:/a\nb")]
	[InlineData("flash:/a\rb")]
	[InlineData("flash:/a\0b")]
	[InlineData("flash:/a\u007Fb")]
	[InlineData("flash:/a\u0085b")]
	[InlineData("flash:/a*\nb")]
	public void ValidateRemotePath_WithAControlCharacter_ThrowsTheMessageAboutControlCharacters(string path)
	{
		// Act
		DeviceFileTransferException failure = Assert.Throws<DeviceFileTransferException>(() => _platform.ValidateRemotePath(path));

		// Assert
		Assert.Equal(CONTROL_CHARACTER_MESSAGE, failure.Message);
	}

	/// <summary>
	/// Verifies that an empty remote path is refused with its own message, and that a missing one is an argument error that names the argument.
	/// </summary>
	[Fact]
	public void ValidateRemotePath_WithAnEmptyOrMissingPath_Throws()
	{
		// Act
		DeviceFileTransferException empty = Assert.Throws<DeviceFileTransferException>(() => _platform.ValidateRemotePath(string.Empty));
		ArgumentNullException missing = Assert.Throws<ArgumentNullException>(() => _platform.ValidateRemotePath(null!));

		// Assert
		Assert.Equal("The remote path is empty.", empty.Message);
		Assert.Equal("remotePath", missing.ParamName);
	}

	/// <summary>
	/// Verifies how a remote path is split into its file system and the path within it: the device name and the colon form the file system, one leading slash of the rest is dropped and no more, and a text that does not start with a device name and a colon has no file system.
	/// </summary>
	/// <param name="remotePath">The remote path.</param>
	/// <param name="fileSystem">The file system, or <see langword="null"/> for none.</param>
	/// <param name="path">The path within the file system.</param>
	[Theory]
	[InlineData("flash:/image.bin", "flash:", "image.bin")]
	[InlineData("flash:image.bin", "flash:", "image.bin")]
	[InlineData("flash://image.bin", "flash:", "/image.bin")]
	[InlineData("flash:/", "flash:", "")]
	[InlineData("flash:", "flash:", "")]
	[InlineData("usb0:/a/b.bin", "usb0:", "a/b.bin")]
	[InlineData("disk_0-a:/x", "disk_0-a:", "x")]
	[InlineData("flash:/a:b", "flash:", "a:b")]
	[InlineData("image.bin", null, "image.bin")]
	[InlineData("/image.bin", null, "/image.bin")]
	[InlineData(":/image.bin", null, ":/image.bin")]
	[InlineData("1flash:/x", null, "1flash:/x")]
	[InlineData("my flash:/x", null, "my flash:/x")]
	[InlineData("a.b:/x", null, "a.b:/x")]
	[InlineData("", null, "")]
	public void Split_WithARemotePath_ReturnsTheFileSystemAndThePathWithinIt(string remotePath, string? fileSystem, string path)
	{
		// Act
		RemoteLocation location = _platform.Split(remotePath);

		// Assert
		Assert.Equal(new RemoteLocation(fileSystem, path), location);
	}

	/// <summary>
	/// Verifies how a file system and a path are joined: exactly one slash stands between them, however many the two ends hold, and a missing file system leaves the path as it is.
	/// </summary>
	/// <param name="fileSystem">The file system.</param>
	/// <param name="path">The path within it.</param>
	/// <param name="joined">The remote path.</param>
	[Theory]
	[InlineData("flash:", "image.bin", "flash:/image.bin")]
	[InlineData("flash:/", "image.bin", "flash:/image.bin")]
	[InlineData("flash://", "image.bin", "flash:/image.bin")]
	[InlineData("flash:/sub/", "/a.bin", "flash:/sub/a.bin")]
	[InlineData("flash:", "//a/b", "flash:/a/b")]
	[InlineData("flash:", "", "flash:/")]
	[InlineData("", "image.bin", "image.bin")]
	[InlineData("", "/x", "/x")]
	[InlineData("", "", "")]
	public void Join_WithAFileSystemAndAPath_PutsExactlyOneSlashBetweenThem(string fileSystem, string path, string joined)
	{
		// Act
		string result = _platform.Join(fileSystem, path);

		// Assert
		Assert.Equal(joined, result);
	}

	/// <summary>
	/// Verifies that the members that work on text check their arguments first and name them: the validation of a file system and of a path, the split and the join.
	/// </summary>
	[Fact]
	public void TheTextMembers_WithAMissingArgument_ThrowAndNameTheArgument()
	{
		// Act
		string?[] names =
		[
			Assert.Throws<ArgumentNullException>(() => _platform.ValidateFileSystem(null!)).ParamName,
			Assert.Throws<ArgumentNullException>(() => _platform.Split(null!)).ParamName,
			Assert.Throws<ArgumentNullException>(() => _platform.Join(null!, "x")).ParamName,
			Assert.Throws<ArgumentNullException>(() => _platform.Join("flash:", null!)).ParamName,
		];

		// Assert
		Assert.Equal(["fileSystem", "remotePath", "fileSystem", "path"], names);
	}

	/// <summary>
	/// Verifies that a path that names no file (it ends in a separator, or is a file system alone) is refused with a fixed message before any command is written, by the question whether the file is there and by the question how large it is.
	/// </summary>
	/// <param name="path">The remote path.</param>
	[Theory]
	[InlineData("flash:/dir/")]
	[InlineData("flash:/")]
	[InlineData("flash:")]
	[InlineData("dir/")]
	public async Task FileExistsAsyncAndGetFileSizeAsync_WithAPathThatNamesNoFile_ThrowBeforeAnyCommand(string path)
	{
		// Arrange
		(DeviceSession session, ScriptedDeviceTransport transport, _) = await OpenAsync();
		await using DeviceSession scope = session;
		int writes = transport.Writes.Count;

		// Act
		DeviceFileTransferException exists = await Assert.ThrowsAsync<DeviceFileTransferException>(() => _platform.FileExistsAsync(session, path, Ct));
		DeviceFileTransferException size = await Assert.ThrowsAsync<DeviceFileTransferException>(() => _platform.GetFileSizeAsync(session, path, Ct));

		// Assert
		Assert.Equal("The remote path does not name a file.", exists.Message);
		Assert.Equal("The remote path does not name a file.", size.Message);
		Assert.Equal(writes, transport.Writes.Count);
	}

	/// <summary>
	/// Verifies that a listing that holds no row for the file is an error and not a size: the listing of other files only, and the banner that names the file as the directory it lists (the banner is not a row).
	/// </summary>
	/// <param name="body">The listing that the device returns.</param>
	[Theory]
	[InlineData("Directory of flash:/\r\n\r\n" + ROW + "other.bin" + FOOTER)]
	[InlineData("Directory of flash:/image.bin\r\n")]
	[InlineData("Directory of flash:/\r\n" + FOOTER)]
	public async Task GetFileSizeAsync_WithAListingThatHoldsNoRowForTheFile_ThrowsAFixedMessage(string body)
	{
		// Arrange
		(DeviceSession session, ScriptedDeviceTransport transport, string prompt) = await OpenAsync();
		await using DeviceSession scope = session;
		transport.On("dir " + IMAGE + "\n", "dir " + IMAGE + "\r\n" + body + prompt);

		// Act
		DeviceFileTransferException failure = await Assert.ThrowsAsync<DeviceFileTransferException>(() => _platform.GetFileSizeAsync(session, IMAGE, Ct));

		// Assert
		Assert.Equal("The listing of the file shows no size for it.", failure.Message);
		Assert.Equal(NetTillerFailureKind.FileTransferFailed, failure.FailureKind);
	}

	/// <summary>
	/// Verifies the limits of the free space figure: a figure in bytes is returned as printed up to the largest 64-bit integer, and a figure above the limit or in another unit is an error with the fixed
	/// message and not a wrapped number.
	/// </summary>
	/// <param name="footer">The text in brackets after the total.</param>
	/// <param name="expected">The free space that is returned, or a negative number when the reader must refuse the figure.</param>
	[Theory]
	[InlineData("9223372036854775807 bytes free", long.MaxValue)]
	[InlineData("9223372036854775 Kbytes free", -1L)]
	[InlineData("9223372036854775808 bytes free", -1L)]
	[InlineData("99999999999999999999 bytes free", -1L)]
	public async Task GetFreeSpaceAsync_WithAFigureAtTheLimitsOfALong_ReturnsItOrRefusesIt(string footer, long expected)
	{
		// Arrange
		(DeviceSession session, ScriptedDeviceTransport transport, string prompt) = await OpenAsync();
		await using DeviceSession scope = session;
		transport.On("dir flash:\n", "dir flash:\r\nDirectory of flash:/\r\n\r\n1651507200 bytes total (" + footer + ")\r\n" + prompt);

		// Act
		Task<long> read = _platform.GetFreeSpaceAsync(session, "flash:", IMAGE, Ct);

		// Assert
		if (expected < 0)
		{
			DeviceFileTransferException failure = await Assert.ThrowsAsync<DeviceFileTransferException>(() => read);
			Assert.Equal("The free space of the device file system could not be read.", failure.Message);
		}
		else
		{
			Assert.Equal(expected, await read);
		}
	}

	/// <summary>
	/// Verifies that every member that puts a path into a command line refuses a path with white space or a character that the command line treats specially, with the same message as the validation, and sends nothing to the device.
	/// </summary>
	/// <param name="path">The remote path.</param>
	[Theory]
	[InlineData("flash:/a b.bin")]
	[InlineData("flash:/a*.bin")]
	[InlineData("flash:/a|b.bin")]
	public async Task EveryMemberThatSendsAPath_WithARefusedCharacter_ThrowsBeforeAnyCommand(string path)
	{
		// Arrange
		(DeviceSession session, ScriptedDeviceTransport transport, _) = await OpenAsync();
		await using DeviceSession owned = session;
		Func<Task>[] members =
		[
			() => _platform.FileExistsAsync(session, path, Ct),
			() => _platform.GetFileSizeAsync(session, path, Ct),
			() => _platform.GetRemoteHashAsync(session, path, Ct),
			() => _platform.DeleteFileAsync(session, path, Ct),
		];
		int writes = transport.Writes.Count;

		foreach (Func<Task> member in members)
		{
			// Act
			DeviceFileTransferException failure = await Assert.ThrowsAsync<DeviceFileTransferException>(member);

			// Assert
			Assert.Equal(REFUSED_CHARACTER_MESSAGE, failure.Message);
			Assert.Equal(writes, transport.Writes.Count);
		}
	}

	private async Task<(DeviceSession Session, ScriptedDeviceTransport Transport, string Prompt)> OpenAsync()
	{
		CiscoIosScript device = new(startPrivileged: true);
		ScriptedDeviceTransport transport = device.Attach(_time);
		DeviceSession session = await TestSessions.OpenAsync("cisco_ios", transport, _time);
		return (session, transport, device.Prompt);
	}
}
