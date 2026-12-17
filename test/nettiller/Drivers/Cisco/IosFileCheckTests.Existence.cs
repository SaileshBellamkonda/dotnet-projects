// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Drivers.Cisco;

public sealed partial class IosFileCheckTests
{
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
}
