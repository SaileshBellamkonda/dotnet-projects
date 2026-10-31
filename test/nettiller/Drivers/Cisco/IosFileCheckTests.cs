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
public sealed class IosFileCheckTests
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

	#region Existence

	/// <summary>
	/// Verifies that a reply which is neither a missing file nor a listing that shows the file is an error, not an answer: a listing of other files, an empty reply, a banner in lower case, an error of the command, and
	/// a banner with no row.
	/// </summary>
	/// <param name="listing">What the device prints for the file.</param>
	[Theory]
	[MemberData(nameof(UnexpectedListings))]
	public async Task FileExistsAsync_WithUnexpectedReply_Throws(string listing)
	{
		// Arrange
		(DeviceSession session, ScriptedDeviceTransport transport, CiscoIosFileDevice device) = await OpenAsync();
		await using DeviceSession scope = session;
		transport.On("dir " + IMAGE + "\n", Reply("dir " + IMAGE, listing, device.Script.Prompt));

		// Act
		DeviceFileTransferException failure = await Assert.ThrowsAsync<DeviceFileTransferException>(() => _platform.FileExistsAsync(session, IMAGE, Ct));

		// Assert
		Assert.Equal(NetTillerFailureKind.FileTransferFailed, failure.FailureKind);
		Assert.DoesNotContain("image.bin", failure.Message, StringComparison.Ordinal);
	}

	/// <summary>
	/// Verifies that the characters of a file name that mean something in a regular expression are taken literally when the listing is searched for the name.
	/// </summary>
	/// <param name="name">The file name.</param>
	[Theory]
	[InlineData("img(1).bin")]
	[InlineData("a+b.bin")]
	[InlineData("a[1].bin")]
	public async Task FileExistsAsync_WithRegexMetacharactersInTheName_FindsTheFile(string name)
	{
		// Arrange
		(DeviceSession session, _, CiscoIosFileDevice device) = await OpenAsync();
		await using DeviceSession scope = session;
		device.Files[name] = new byte[5];

		// Act
		bool exists = await _platform.FileExistsAsync(session, "flash:/" + name, Ct);

		// Assert
		Assert.True(exists);
	}

	/// <summary>
	/// Verifies that a name whose characters would match other text if they were read as a pattern does not match it: a dot does not stand for any character and a star does not stand for any run.
	/// </summary>
	/// <param name="name">The file name asked for.</param>
	/// <param name="listed">The name the listing holds.</param>
	[Theory]
	[InlineData("a.b", "axb")]
	[InlineData("a*b", "aXXb")]
	public async Task FileExistsAsync_WithANameThatWouldMatchAsAPattern_DoesNotFindAnotherName(string name, string listed)
	{
		// Arrange
		(DeviceSession session, ScriptedDeviceTransport transport, CiscoIosFileDevice device) = await OpenAsync();
		await using DeviceSession scope = session;
		transport.On("dir flash:/" + name + "\n", Reply("dir flash:/" + name, "Directory of flash:/\r\n\r\n" + LISTING_ROW + listed + FOOTER, device.Script.Prompt));

		// Act
		DeviceFileTransferException failure = await Assert.ThrowsAsync<DeviceFileTransferException>(() => _platform.FileExistsAsync(session, "flash:/" + name, Ct));

		// Assert
		Assert.Equal(NetTillerFailureKind.FileTransferFailed, failure.FailureKind);
	}

	/// <summary>
	/// Verifies that only the exact report of a missing file for the path answers that the file is missing: a text that resembles it, the report for another path or with another reason, a refused command, and the
	/// report with more output around it are errors, so none of them lets an upload write over a file.
	/// </summary>
	/// <param name="reply">What the device prints for the file.</param>
	[Theory]
	[MemberData(nameof(MissingFileTexts))]
	[InlineData("%Error opening flash:/image.bin (Permission denied)")]
	[InlineData("%Error opening flash:/other.bin (No such file or directory)")]
	[InlineData("%Error opening flash:/image.bin (No such file or directory)\r\n% Authorization failed.")]
	[InlineData("% Authorization failed.")]
	[InlineData("%Error: command refused")]
	public async Task FileExistsAsync_WithAReplyThatIsNotThePositiveMissingFileAnswer_Throws(string reply)
	{
		// Arrange
		(DeviceSession session, ScriptedDeviceTransport transport, CiscoIosFileDevice device) = await OpenAsync();
		await using DeviceSession scope = session;
		transport.On("dir " + IMAGE + "\n", Reply("dir " + IMAGE, reply + "\r\n", device.Script.Prompt));

		// Act
		DeviceFileTransferException failure = await Assert.ThrowsAsync<DeviceFileTransferException>(() => _platform.FileExistsAsync(session, IMAGE, Ct));

		// Assert
		Assert.Equal(NetTillerFailureKind.FileTransferFailed, failure.FailureKind);
		Assert.DoesNotContain("image.bin", failure.Message, StringComparison.Ordinal);
	}

	/// <summary>
	/// Verifies that the report of a missing file counts when the device names the file system by another name than the request did, with or without a slash after it, as IOS XE answers <c>bootflash:</c> for <c>flash:</c>.
	/// </summary>
	/// <param name="reported">The path the device names.</param>
	[Theory]
	[InlineData("bootflash:/image.bin")]
	[InlineData("bootflash:image.bin")]
	[InlineData("flash:image.bin")]
	public async Task FileExistsAsync_WithAMissingFileReportForAnotherNameOfTheFileSystem_IsFalse(string reported)
	{
		// Arrange
		(DeviceSession session, ScriptedDeviceTransport transport, CiscoIosFileDevice device) = await OpenAsync();
		await using DeviceSession scope = session;
		transport.On("dir " + IMAGE + "\n", Reply("dir " + IMAGE, "%Error opening " + reported + " (No such file or directory)\r\n", device.Script.Prompt));

		// Act
		bool exists = await _platform.FileExistsAsync(session, IMAGE, Ct);

		// Assert
		Assert.False(exists);
	}

	/// <summary>
	/// Verifies that another name of the file system does not make the report of another file, or a text with no file system, an answer.
	/// </summary>
	/// <param name="reported">The path the device names.</param>
	[Theory]
	[InlineData("bootflash:/other.bin")]
	[InlineData("bootflash:/sub/image.bin")]
	[InlineData("bootflash://image.bin")]
	[InlineData("image.bin")]
	[InlineData("1flash:/image.bin")]
	public async Task FileExistsAsync_WithAMissingFileReportForAnotherFile_Throws(string reported)
	{
		// Arrange
		(DeviceSession session, ScriptedDeviceTransport transport, CiscoIosFileDevice device) = await OpenAsync();
		await using DeviceSession scope = session;
		transport.On("dir " + IMAGE + "\n", Reply("dir " + IMAGE, "%Error opening " + reported + " (No such file or directory)\r\n", device.Script.Prompt));

		// Act
		DeviceFileTransferException failure = await Assert.ThrowsAsync<DeviceFileTransferException>(() => _platform.FileExistsAsync(session, IMAGE, Ct));

		// Assert
		Assert.Equal(NetTillerFailureKind.FileTransferFailed, failure.FailureKind);
	}

	/// <summary>
	/// Verifies that the digest is read when the reply of <c>verify /md5</c> names the file system by another name than the request did, with or without a slash after it.
	/// </summary>
	/// <param name="reported">The path the device names.</param>
	[Theory]
	[InlineData("bootflash:image.bin")]
	[InlineData("bootflash:/image.bin")]
	[InlineData("flash:image.bin")]
	public async Task GetRemoteHashAsync_WithAnotherNameOfTheFileSystemInTheReply_ReturnsTheDigest(string reported)
	{
		// Arrange
		(DeviceSession session, ScriptedDeviceTransport transport, CiscoIosFileDevice device) = await OpenAsync();
		await using DeviceSession scope = session;
		transport.On("verify /md5 " + IMAGE + "\n", Reply("verify /md5 " + IMAGE, ".Done!\r\nverify /md5 (" + reported + ") = " + DIGEST + "\r\n", device.Script.Prompt));

		// Act
		string hash = await _platform.GetRemoteHashAsync(session, IMAGE, Ct);

		// Assert
		Assert.Equal(DIGEST, hash);
	}

	/// <summary>
	/// Verifies that the digest of another file is not taken, whatever the name of its file system.
	/// </summary>
	/// <param name="reported">The path the device names.</param>
	[Theory]
	[InlineData("bootflash:/other.bin")]
	[InlineData("bootflash:/sub/image.bin")]
	[InlineData("image.bin")]
	public async Task GetRemoteHashAsync_WithTheDigestOfAnotherFile_Throws(string reported)
	{
		// Arrange
		(DeviceSession session, ScriptedDeviceTransport transport, CiscoIosFileDevice device) = await OpenAsync();
		await using DeviceSession scope = session;
		transport.On("verify /md5 " + IMAGE + "\n", Reply("verify /md5 " + IMAGE, "verify /md5 (" + reported + ") = " + DIGEST + "\r\n", device.Script.Prompt));

		// Act
		DeviceFileTransferException failure = await Assert.ThrowsAsync<DeviceFileTransferException>(() => _platform.GetRemoteHashAsync(session, IMAGE, Ct));

		// Assert
		Assert.Equal(NetTillerFailureKind.FileTransferFailed, failure.FailureKind);
	}

	/// <summary>
	/// Verifies that a path that names no file is refused before any command is sent.
	/// </summary>
	/// <param name="path">The path.</param>
	[Theory]
	[InlineData("flash:")]
	[InlineData("flash:/")]
	[InlineData("flash:/sub/")]
	[InlineData("flash:/..")]
	public async Task FileExistsAsync_WithAPathThatNamesNoFile_ThrowsBeforeAnyCommand(string path)
	{
		// Arrange
		(DeviceSession session, _, CiscoIosFileDevice device) = await OpenAsync();
		await using DeviceSession scope = session;

		// Act
		DeviceFileTransferException exists = await Assert.ThrowsAsync<DeviceFileTransferException>(() => _platform.FileExistsAsync(session, path, Ct));
		DeviceFileTransferException size = await Assert.ThrowsAsync<DeviceFileTransferException>(() => _platform.GetFileSizeAsync(session, path, Ct));

		// Assert
		Assert.Equal("The remote path does not name a file.", exists.Message);
		Assert.Equal("The remote path does not name a file.", size.Message);
		Assert.Empty(device.Commands);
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

	#region Digest

	/// <summary>
	/// Verifies that the digest is exactly thirty-two hexadecimal digits after the equals sign, and is returned as printed, in capitals too.
	/// </summary>
	/// <param name="printed">The digest the device prints.</param>
	[Theory]
	[InlineData(DIGEST)]
	[InlineData("0123456789ABCDEF0123456789ABCDEF")]
	public async Task GetRemoteHashAsync_WithThirtyTwoHexDigits_ReturnsThemAsPrinted(string printed)
	{
		// Arrange
		(DeviceSession session, ScriptedDeviceTransport transport, CiscoIosFileDevice device) = await OpenAsync();
		await using DeviceSession scope = session;
		transport.On("verify /md5 " + IMAGE + "\n", Reply("verify /md5 " + IMAGE, "verify /md5 (" + IMAGE + ") = " + printed + "\r\n", device.Script.Prompt));

		// Act
		string hash = await _platform.GetRemoteHashAsync(session, IMAGE, Ct);

		// Assert
		Assert.Equal(printed, hash);
	}

	/// <summary>
	/// Verifies that the first line with a digest is the one that counts when the device prints more than one.
	/// </summary>
	[Fact]
	public async Task GetRemoteHashAsync_WithTwoDigestLines_ReturnsTheFirst()
	{
		// Arrange
		(DeviceSession session, ScriptedDeviceTransport transport, CiscoIosFileDevice device) = await OpenAsync();
		await using DeviceSession scope = session;
		string body = "verify /md5 (" + IMAGE + ") = " + DIGEST + "\r\nverify /md5 (" + IMAGE + ") = fedcba9876543210fedcba9876543210\r\n";
		transport.On("verify /md5 " + IMAGE + "\n", Reply("verify /md5 " + IMAGE, body, device.Script.Prompt));

		// Act
		string hash = await _platform.GetRemoteHashAsync(session, IMAGE, Ct);

		// Assert
		Assert.Equal(DIGEST, hash);
	}

	/// <summary>
	/// Verifies that text which is not a digest after an equals sign is an error and not a digest: too short, too long, not hexadecimal, no equals sign, a bare digest line, and an error reply.
	/// </summary>
	/// <param name="body">What the device prints for the command.</param>
	[Theory]
	[InlineData("verify /md5 (flash:/image.bin) = 0123456789abcdef0123456789abcde\r\n")]
	[InlineData("verify /md5 (flash:/image.bin) = 0123456789abcdef0123456789abcdef0\r\n")]
	[InlineData("verify /md5 (flash:/image.bin) = 0123456789abcdef0123456789abcdef0123456789abcdef0123456789abcdef\r\n")]
	[InlineData("verify /md5 (flash:/image.bin) = 0123456789abcdef0123456789abcdez\r\n")]
	[InlineData("verify /md5 (flash:/image.bin) 0123456789abcdef0123456789abcdef\r\n")]
	[InlineData("0123456789abcdef0123456789abcdef\r\n")]
	[InlineData("%Error verifying flash:/image.bin\r\n")]
	public async Task GetRemoteHashAsync_WithTextThatIsNotADigest_Throws(string body)
	{
		// Arrange
		(DeviceSession session, ScriptedDeviceTransport transport, CiscoIosFileDevice device) = await OpenAsync();
		await using DeviceSession scope = session;
		transport.On("verify /md5 " + IMAGE + "\n", Reply("verify /md5 " + IMAGE, body, device.Script.Prompt));

		// Act
		DeviceFileTransferException failure = await Assert.ThrowsAsync<DeviceFileTransferException>(() => _platform.GetRemoteHashAsync(session, IMAGE, Ct));

		// Assert
		Assert.Equal(NetTillerFailureKind.FileTransferFailed, failure.FailureKind);
		Assert.DoesNotContain("0123456789", failure.Message, StringComparison.Ordinal);
		Assert.DoesNotContain("image.bin", failure.Message, StringComparison.Ordinal);
	}

	/// <summary>
	/// Verifies how long the digest may take: three hundred seconds from the write, however far apart the pieces of progress output are, and the echo of the command must come within the read timeout of the session.
	/// </summary>
	/// <param name="seconds">When the digest line arrives.</param>
	/// <param name="dotEvery">How many seconds apart the progress dots arrive, or zero for none.</param>
	/// <param name="succeeds">Whether the digest is read.</param>
	/// <param name="expectedSeconds">How many seconds after the write the call ends: the arrival of the digest when it is read, three hundred seconds when the wait runs out.</param>
	[Theory]
	[InlineData(299, 5, true, 299)]
	[InlineData(300, 5, true, 300)]
	[InlineData(301, 5, false, 300)]
	[InlineData(100, 11, true, 100)]
	public async Task GetRemoteHashAsync_WaitsUpToThreeHundredSecondsForTheResult(int seconds, int dotEvery, bool succeeds, int expectedSeconds)
	{
		// Arrange
		(DeviceSession session, ScriptedDeviceTransport transport, CiscoIosFileDevice device) = await OpenAsync();
		await using DeviceSession scope = session;
		List<ScriptChunk> chunks = [new ScriptChunk("verify /md5 " + IMAGE + "\r\n")];
		for (int at = dotEvery; dotEvery > 0 && at < seconds; at += dotEvery)
		{
			chunks.Add(new ScriptChunk(".", TimeSpan.FromSeconds(at)));
		}

		chunks.Add(new ScriptChunk("verify /md5 (" + IMAGE + ") = " + DIGEST + "\r\n" + device.Script.Prompt, TimeSpan.FromSeconds(seconds)));
		TimeSpan wroteAt = TimeSpan.Zero;
		_ = transport.OnRegex(
			"^" + Regex.Escape("verify /md5 " + IMAGE + "\n") + "$",
			_ =>
			{
				wroteAt = _time.Elapsed;
				return chunks;
			});

		// Act
		Exception? failure = await Record.ExceptionAsync(() => _platform.GetRemoteHashAsync(session, IMAGE, Ct));

		// Assert
		Assert.Equal(succeeds, failure is null);
		Assert.True(failure is null || failure is DeviceReadTimeoutException);
		Assert.Equal(TimeSpan.FromSeconds(expectedSeconds), _time.Elapsed - wroteAt);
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
