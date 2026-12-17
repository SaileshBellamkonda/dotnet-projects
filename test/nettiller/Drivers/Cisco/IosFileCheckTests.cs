// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Drivers.Cisco;

/// <summary>
/// Tests of how <see cref="CiscoIosFileTransferCommandSet"/> reads the replies of an IOS device to <c>dir</c>, <c>verify /md5</c> and <c>delete /force</c>: which text is a missing file, a present file, a size, a free
/// space figure, a digest, and a file system, and how long the digest may take.
/// </summary>
/// <remarks>
/// The replies are written by the tests on top of the scripted router. The expectation of each row is what the reader does with the text today, accidents included; where the reader takes a figure out of text that
/// only looks like a number, the row records that, so a later change of the reader shows up here. The listing shapes follow the vendor documents for <c>dir</c> (the banner, the columns, the footer).
/// </remarks>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed partial class IosFileCheckTests
{
	private const string IMAGE = "flash:/image.bin";

	private const string LISTING_ROW = "    1  -rw-  123456  Jan  1 2024 00:00:00 +00:00  ";

	private const string FOOTER = "\r\n1651507200 bytes total (1200000000 bytes free)\r\n";

	private const string DIGEST = "0123456789abcdef0123456789abcdef";

	private readonly ManualTimeProvider _time = new();

	private readonly CiscoIosFileTransferCommandSet _platform = new();

	private static CancellationToken Ct => TestSessions.Token;

	/// <summary>Gets the texts that a device prints for a missing file, one at a time.</summary>
	/// <returns>One row per text.</returns>
	public static TheoryData<string> MissingFileTexts() =>
	[
		"%Error opening flash:/image.bin",
		"%error opening flash:/image.bin",
		"flash:/image.bin: No such file or directory",
		"flash:/image.bin: no such file or directory",
		"Path does not exist",
		"PATH DOES NOT EXIST",
	];

	/// <summary>Gets the replies to <c>dir</c> of a file that are neither a missing file nor a listing of it.</summary>
	/// <returns>One row per reply.</returns>
	public static TheoryData<string> UnexpectedListings() =>
	[
		"Directory of flash:/\r\n\r\n" + LISTING_ROW + "other.bin" + FOOTER,
		string.Empty,
		"directory of flash:/\r\n\r\n" + LISTING_ROW + "image.bin" + FOOTER,
		"% Invalid input detected at '^' marker.\r\n",
		"Directory of flash:/\r\n" + FOOTER,
	];

	private static string Reply(string command, string body, string prompt) => command + "\r\n" + body + prompt;

	private async Task<(DeviceSession Session, ScriptedDeviceTransport Transport, CiscoIosFileDevice Device)> OpenAsync()
	{
		CiscoIosFileDevice device = new();
		ScriptedDeviceTransport transport = device.Attach(_time);
		DeviceSession session = await TestSessions.OpenAsync("cisco_ios", transport, _time);
		return (session, transport, device);
	}

	#region Fixed facts

	/// <summary>
	/// Verifies the fixed facts of the platform: its name, the digest algorithm, the three hundred seconds the digest may take, uploads that are not staged, and that there is no default file system: the property is
	/// <see langword="null"/>, not an empty text.
	/// </summary>
	[Fact]
	public void Platform_DeclaresTheDigestWaitAndNoDefaultFileSystem()
	{
		// Arrange and Act
		CiscoIosFileTransferCommandSet platform = new();

		// Assert
		Assert.Equal("cisco_ios", platform.Name);
		Assert.Equal(FileHashAlgorithm.Md5, platform.HashAlgorithm);
		Assert.Equal(TimeSpan.FromSeconds(300), platform.HashTimeout);
		Assert.False(platform.StagesUploads);
		Assert.Null(platform.DefaultFileSystem);
	}

	#endregion

	#region Size

	/// <summary>
	/// Verifies that the size is the number in the third column, whatever its magnitude: zero, and a size beyond four billion.
	/// </summary>
	/// <param name="column">The text of the size column.</param>
	/// <param name="expected">The size.</param>
	[Theory]
	[InlineData("0", 0L)]
	[InlineData("1099511627776", 1_099_511_627_776L)]
	public async Task GetFileSizeAsync_WithEdgeSizes_ReturnsThem(string column, long expected)
	{
		// Arrange
		(DeviceSession session, ScriptedDeviceTransport transport, CiscoIosFileDevice device) = await OpenAsync();
		await using DeviceSession scope = session;
		transport.On("dir " + IMAGE + "\n", Reply("dir " + IMAGE, "Directory of flash:/\r\n\r\n    1  -rw-  " + column + "  Jan  1 2024 00:00:00 +00:00  image.bin\r\n" + FOOTER, device.Script.Prompt));

		// Act
		long size = await _platform.GetFileSizeAsync(session, IMAGE, Ct);

		// Assert
		Assert.Equal(expected, size);
	}

	/// <summary>
	/// Verifies that a line whose third column is not a plain run of digits, or that has fewer than three columns, is an error and not a size: a comma, a minus sign, a letter, no index column, and two columns.
	/// </summary>
	/// <param name="row">The listing line of the file.</param>
	[Theory]
	[InlineData("    1  -rw-  123,456  Jan  1 2024 00:00:00 +00:00  image.bin")]
	[InlineData("    1  -rw-  -123456  Jan  1 2024 00:00:00 +00:00  image.bin")]
	[InlineData("    1  -rw-  12a456  Jan  1 2024 00:00:00 +00:00  image.bin")]
	[InlineData("-rw-  123456  Jan  1 2024 00:00:00 +00:00  image.bin")]
	[InlineData("-rw-  image.bin")]
	public async Task GetFileSizeAsync_WithABadSizeColumn_Throws(string row)
	{
		// Arrange
		(DeviceSession session, ScriptedDeviceTransport transport, CiscoIosFileDevice device) = await OpenAsync();
		await using DeviceSession scope = session;
		transport.On("dir " + IMAGE + "\n", Reply("dir " + IMAGE, "Directory of flash:/\r\n\r\n" + row + "\r\n" + FOOTER, device.Script.Prompt));

		// Act
		DeviceFileTransferException failure = await Assert.ThrowsAsync<DeviceFileTransferException>(() => _platform.GetFileSizeAsync(session, IMAGE, Ct));

		// Assert
		Assert.Equal(NetTillerFailureKind.FileTransferFailed, failure.FailureKind);
		Assert.DoesNotContain("123", failure.Message, StringComparison.Ordinal);
	}

	#endregion

	#region Free space

	/// <summary>
	/// Verifies that a summary line without <c>(&lt;n&gt; bytes free)</c> is an error and not a figure: another unit, grouped or signed digits, a percentage, several spaces, and the words in capitals.
	/// </summary>
	/// <param name="footer">The text in brackets after the total.</param>
	[Theory]
	[InlineData("12,345 bytes free")]
	[InlineData("-5 bytes free")]
	[InlineData("1172000 Kbytes free")]
	[InlineData("100 Mbytes free")]
	[InlineData("500 bytes free/50% free")]
	[InlineData("1786240K bytes free")]
	[InlineData("5 bytes")]
	[InlineData("100 bytes   free")]
	[InlineData("1172000 BYTES FREE")]
	[InlineData("unknown")]
	public async Task GetFreeSpaceAsync_WithAnUnreadableFooter_Throws(string footer)
	{
		// Arrange
		(DeviceSession session, _, CiscoIosFileDevice device) = await OpenAsync();
		await using DeviceSession scope = session;
		device.FreeSpaceText = footer;

		// Act
		DeviceFileTransferException failure = await Assert.ThrowsAsync<DeviceFileTransferException>(() => _platform.GetFreeSpaceAsync(session, "flash:", IMAGE, Ct));

		// Assert
		Assert.Equal(NetTillerFailureKind.FileTransferFailed, failure.FailureKind);
		Assert.DoesNotContain("bytes", failure.Message, StringComparison.Ordinal);
	}

	/// <summary>
	/// Verifies that only the summary line gives the figure: the same words on another line, before or without the summary, are not read.
	/// </summary>
	/// <param name="listing">The listing.</param>
	/// <param name="expected">The free space, or a negative number when the listing is unreadable.</param>
	[Theory]
	[InlineData("Directory of flash:/\r\n\r\n (7 bytes free)\r\n1651507200 bytes total (5 bytes free)\r\n", 5L)]
	[InlineData("Directory of flash:/\r\n\r\n5 bytes free\r\n", -1L)]
	[InlineData("Directory of flash:/\r\n\r\nThere is (5 bytes free) left\r\n", -1L)]
	[InlineData("Directory of flash:/\r\n\r\nNo space information available\r\n", -1L)]
	public async Task GetFreeSpaceAsync_WithAFigureOffTheSummaryLine_IsNotRead(string listing, long expected)
	{
		// Arrange
		(DeviceSession session, ScriptedDeviceTransport transport, CiscoIosFileDevice device) = await OpenAsync();
		await using DeviceSession scope = session;
		transport.On("dir flash:\n", Reply("dir flash:", listing, device.Script.Prompt));

		// Act
		Task<long> read = _platform.GetFreeSpaceAsync(session, "flash:", IMAGE, Ct);

		// Assert
		if (expected < 0)
		{
			_ = await Assert.ThrowsAsync<DeviceFileTransferException>(() => read);
		}
		else
		{
			Assert.Equal(expected, await read);
		}
	}

	/// <summary>
	/// Verifies that an error reply to the listing of the file system is an error and not a figure.
	/// </summary>
	[Fact]
	public async Task GetFreeSpaceAsync_WithAnErrorReply_Throws()
	{
		// Arrange
		(DeviceSession session, ScriptedDeviceTransport transport, CiscoIosFileDevice device) = await OpenAsync();
		await using DeviceSession scope = session;
		transport.On("dir flash:\n", Reply("dir flash:", "% Invalid input detected at '^' marker.\r\n", device.Script.Prompt));

		// Act
		DeviceFileTransferException failure = await Assert.ThrowsAsync<DeviceFileTransferException>(() => _platform.GetFreeSpaceAsync(session, "flash:", IMAGE, Ct));

		// Assert
		Assert.Equal(NetTillerFailureKind.FileTransferFailed, failure.FailureKind);
	}

	#endregion

	#region File system

	/// <summary>
	/// Verifies how the file system is read from the banner of <c>dir</c>: everything before the last slash on the line, so a subdirectory banner with a closing slash keeps the subdirectory and one without it does not.
	/// </summary>
	/// <param name="banner">The text after the words of the banner.</param>
	/// <param name="expected">The file system.</param>
	[Theory]
	[InlineData("flash:/", "flash:")]
	[InlineData("flash:/sub/", "flash:/sub")]
	[InlineData("flash:/sub", "flash:")]
	[InlineData("usb0:/", "usb0:")]
	public async Task DetectFileSystemAsync_WithABanner_ReturnsEverythingBeforeTheLastSlash(string banner, string expected)
	{
		// Arrange
		(DeviceSession session, ScriptedDeviceTransport transport, CiscoIosFileDevice device) = await OpenAsync();
		await using DeviceSession scope = session;
		string prompt = device.Script.Prompt;
		transport.On("dir\n", Reply("dir", "Directory of " + banner + "\r\n" + FOOTER, prompt));
		int writesBefore = transport.Writes.Count;

		// Act
		string fileSystem = await _platform.DetectFileSystemAsync(session, Ct);

		// Assert
		Assert.Equal(expected, fileSystem);
		Assert.Equal(["dir\n"], transport.Writes.Skip(writesBefore).Where(static write => write != "\n"));
	}

	/// <summary>
	/// Verifies that a banner the reader cannot use makes the detection fail instead of guessing: no slash, a name with a space, a name without a colon, a name with a dot, and a name that starts with a digit.
	/// </summary>
	/// <param name="banner">The text after the words of the banner.</param>
	[Theory]
	[InlineData("flash:")]
	[InlineData("my flash:/")]
	[InlineData("flash/")]
	[InlineData("a.b:/")]
	[InlineData("1flash:/")]
	public async Task DetectFileSystemAsync_WithAnUnusableBanner_Throws(string banner)
	{
		// Arrange
		(DeviceSession session, ScriptedDeviceTransport transport, CiscoIosFileDevice device) = await OpenAsync();
		await using DeviceSession scope = session;
		transport.On("dir\n", Reply("dir", "Directory of " + banner + "\r\n" + FOOTER, device.Script.Prompt));

		// Act
		DeviceFileTransferException failure = await Assert.ThrowsAsync<DeviceFileTransferException>(() => _platform.DetectFileSystemAsync(session, Ct));

		// Assert
		Assert.Equal(NetTillerFailureKind.FileTransferFailed, failure.FailureKind);
		Assert.DoesNotContain(banner, failure.Message, StringComparison.Ordinal);
	}

	/// <summary>
	/// Verifies that a reply to <c>dir</c> that holds a command error or the short error form anywhere fails the detection, even beside a usable banner, and that no other wording does.
	/// </summary>
	/// <param name="extra">What the device prints above the banner.</param>
	/// <param name="accepted">Whether the file system is accepted.</param>
	[Theory]
	[InlineData("% Invalid input detected at '^' marker.\r\n", false)]
	[InlineData("some text\r\n%Error: bad file system\r\n", false)]
	[InlineData("", true)]
	[InlineData("%Error opening flash: (No such file or directory)\r\n", true)]
	[InlineData("% Error: not that kind\r\n", true)]
	[InlineData("% Incomplete command.\r\n", true)]
	[InlineData("% invalid input\r\n", true)]
	public async Task DetectFileSystemAsync_WithARejectionInTheReply_Fails(string extra, bool accepted)
	{
		// Arrange
		(DeviceSession session, ScriptedDeviceTransport transport, CiscoIosFileDevice device) = await OpenAsync();
		await using DeviceSession scope = session;
		transport.On("dir\n", Reply("dir", extra + "Directory of flash:/\r\n" + FOOTER, device.Script.Prompt));

		// Act
		Exception? failure = await Record.ExceptionAsync(() => _platform.DetectFileSystemAsync(session, Ct));

		// Assert
		Assert.Equal(accepted, failure is null);
		Assert.True(failure is null || failure is DeviceFileTransferException);
	}

	/// <summary>
	/// Verifies that detection outside privileged mode says so and sends no command: the session finds out from the prompt, not from a refused <c>dir</c>.
	/// </summary>
	[Fact]
	public async Task DetectFileSystemAsync_OutsidePrivilegedMode_FailsBeforeAnyCommand()
	{
		// Arrange
		CiscoIosFileDevice device = new(privileged: false);
		await using DeviceSession session = await TestSessions.OpenAsync("cisco_ios", device.Attach(_time), _time);

		// Act
		DeviceFileTransferException failure = await Assert.ThrowsAsync<DeviceFileTransferException>(() => _platform.DetectFileSystemAsync(session, Ct));

		// Assert
		Assert.Contains("privileged mode", failure.Message, StringComparison.Ordinal);
		Assert.Empty(device.Commands);
	}

	/// <summary>
	/// Verifies the syntax of a file system name: a letter, then letters, digits, underscores and hyphens, a colon, and optionally a path of segments made of letters, digits, dots, underscores and hyphens, each after a
	/// single slash.
	/// </summary>
	/// <param name="name">The file system name.</param>
	[Theory]
	[InlineData("flash:")]
	[InlineData("flash:/")]
	[InlineData("usb0:")]
	[InlineData("disk_0-a:")]
	[InlineData("flash:/a/b/")]
	[InlineData("flash:/../x")]
	[InlineData("flash:/dir.sub_1-x")]
	public void ValidateFileSystem_WithAWellFormedName_Accepts(string name)
	{
		// Arrange and Act
		Exception? failure = Record.Exception(() => _platform.ValidateFileSystem(name));

		// Assert
		Assert.Null(failure);
	}

	/// <summary>
	/// Verifies the names that are refused: a line break or white space at the end, a character that a shell or the command line treats specially, a second colon, a double slash, a leading digit, and no colon.
	/// </summary>
	/// <param name="name">The file system name.</param>
	[Theory]
	[InlineData("flash:\n")]
	[InlineData("flash: ")]
	[InlineData("flash:;x")]
	[InlineData("flash:$x")]
	[InlineData("flash:\\x")]
	[InlineData("flash:~x")]
	[InlineData("flash:+x")]
	[InlineData("flash:@x")]
	[InlineData("flash:,x")]
	[InlineData("flash:=x")]
	[InlineData("flash:'x")]
	[InlineData("flash:\"x")]
	[InlineData("flash:|x")]
	[InlineData("flash:&x")]
	[InlineData("flash:#x")]
	[InlineData("flash:%x")]
	[InlineData("flash:*x")]
	[InlineData("flash:?x")]
	[InlineData("flash:/a:b")]
	[InlineData("flash://x")]
	[InlineData("1flash:")]
	[InlineData("flash")]
	[InlineData("")]
	public void ValidateFileSystem_WithAMalformedName_Throws(string name)
	{
		// Arrange and Act
		DeviceFileTransferException failure = Assert.Throws<DeviceFileTransferException>(() => _platform.ValidateFileSystem(name));

		// Assert
		Assert.Equal(NetTillerFailureKind.FileTransferFailed, failure.FailureKind);
	}

	#endregion

	#region Delete

	/// <summary>
	/// Verifies that a delete sends one command and ignores whatever the device prints for it: nothing, a missing-file report, a permission error and a command error all return normally.
	/// </summary>
	/// <param name="body">What the device prints for the command.</param>
	[Theory]
	[InlineData("")]
	[InlineData("%Error deleting flash:/image.bin (No such file or directory)\r\n")]
	[InlineData("%Error deleting flash:/image.bin (Permission denied)\r\n")]
	[InlineData("% Invalid input detected at '^' marker.\r\n")]
	public async Task DeleteFileAsync_IgnoresEveryReply(string body)
	{
		// Arrange
		(DeviceSession session, ScriptedDeviceTransport transport, CiscoIosFileDevice device) = await OpenAsync();
		await using DeviceSession scope = session;
		transport.On("delete /force " + IMAGE + "\n", Reply("delete /force " + IMAGE, body, device.Script.Prompt));
		int writesBefore = transport.Writes.Count;

		// Act
		Exception? failure = await Record.ExceptionAsync(() => _platform.DeleteFileAsync(session, IMAGE, Ct));

		// Assert
		Assert.Null(failure);
		Assert.Equal(["delete /force " + IMAGE + "\n"], transport.Writes.Skip(writesBefore).Where(static write => write != "\n"));
	}

	#endregion
}
