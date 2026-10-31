// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Drivers.Cisco;

/// <summary>
/// Tests of <see cref="CiscoIosFileTransferCommandSet"/> against IOS transcripts.
/// </summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class IosFileCommandSetTests
{
	private static readonly byte[] _image = Encoding.ASCII.GetBytes("IOS image bytes");

	private static readonly string[] _missingPhrases = ["Error opening", "No such file or directory", "Path does not exist"];

	private readonly ManualTimeProvider _time = new();

	private readonly CiscoIosFileTransferCommandSet _platform = new();

	private static CancellationToken Ct => TestSessions.Token;

	private async Task<DeviceSession> OpenAsync(CiscoIosFileDevice device)
	{
		ScriptedDeviceTransport transport = device.Attach(_time);
		return await TestSessions.OpenAsync("cisco_ios", transport, _time);
	}

	#region File system detection

	/// <summary>
	/// Verifies that the file system is read from the <c>Directory of</c> line of one <c>dir</c>, with no second listing.
	/// </summary>
	[Fact]
	public async Task DetectFileSystemAsync_InEnableMode_ReturnsTheFileSystemOfDir()
	{
		// Arrange
		CiscoIosFileDevice device = new();
		await using DeviceSession session = await OpenAsync(device);

		// Act
		string fileSystem = await _platform.DetectFileSystemAsync(session, Ct);

		// Assert
		Assert.Equal("flash:", fileSystem);
		Assert.Equal(["dir"], device.Commands);
	}

	/// <summary>
	/// Verifies that a device that prints no <c>Directory of</c> line makes detection fail instead of guessing.
	/// </summary>
	[Fact]
	public async Task DetectFileSystemAsync_WithUnrecognizedOutput_Throws()
	{
		// Arrange
		CiscoIosFileDevice device = new();
		ScriptedDeviceTransport transport = device.Attach(_time);
		Func<string, IReadOnlyList<ScriptChunk>?> inner = transport.Responder!;
		transport.Responder = data => data.StartsWith("dir\n", StringComparison.Ordinal) ? [new ScriptChunk("dir\r\n% Unrecognised listing\r\n" + device.Script.Prompt)] : inner(data);
		await using DeviceSession session = await TestSessions.OpenAsync("cisco_ios", transport, _time);

		// Act & Assert
		await Assert.ThrowsAsync<DeviceFileTransferException>(() => _platform.DetectFileSystemAsync(session, Ct));
	}

	#endregion

	#region Exists and size

	/// <summary>
	/// Verifies that a file the listing shows is reported present and a file it does not show is reported missing.
	/// </summary>
	[Theory]
	[InlineData("image.bin", true)]
	[InlineData("other.bin", false)]
	public async Task FileExistsAsync_WithAFileName_ReportsWhetherItIsListed(string name, bool expected)
	{
		// Arrange
		CiscoIosFileDevice device = new();
		device.Files["image.bin"] = _image;
		await using DeviceSession session = await OpenAsync(device);

		// Act
		bool exists = await _platform.FileExistsAsync(session, $"flash:/{name}", Ct);

		// Assert
		Assert.Equal(expected, exists);
	}

	/// <summary>
	/// Verifies that the size is the third column of the listing line.
	/// </summary>
	[Fact]
	public async Task GetFileSizeAsync_WithAListedFile_ReturnsTheThirdColumn()
	{
		// Arrange
		CiscoIosFileDevice device = new();
		device.Files["image.bin"] = new byte[123_456];
		await using DeviceSession session = await OpenAsync(device);

		// Act
		long size = await _platform.GetFileSizeAsync(session, "flash:/image.bin", Ct);

		// Assert
		Assert.Equal(123_456, size);
	}

	/// <summary>
	/// Verifies that a missing file is reported as a file transfer failure with a fixed message that contains neither the file name, nor the path, nor any of the words the device uses to say that a file is missing.
	/// </summary>
	[Fact]
	public async Task GetFileSizeAsync_WithAMissingFile_ThrowsWithoutDeviceOutput()
	{
		// Arrange
		CiscoIosFileDevice device = new();
		await using DeviceSession session = await OpenAsync(device);

		// Act
		DeviceFileTransferException exception = await Assert.ThrowsAsync<DeviceFileTransferException>(() => _platform.GetFileSizeAsync(session, "flash:/missing.bin", Ct));

		// Assert
		Assert.Equal(NetTillerFailureKind.FileTransferFailed, exception.FailureKind);
		Assert.DoesNotContain("missing.bin", exception.Message, StringComparison.Ordinal);
		Assert.DoesNotContain("flash:", exception.Message, StringComparison.Ordinal);
		Assert.All(_missingPhrases, phrase => Assert.DoesNotContain(phrase, exception.Message, StringComparison.OrdinalIgnoreCase));
	}

	#endregion

	#region Free space

	/// <summary>
	/// Verifies that the free space of the summary line, in bytes, is used as printed.
	/// </summary>
	[Theory]
	[InlineData("1200000000 bytes free", 1_200_000_000L)]
	[InlineData("0 bytes free", 0L)]
	public async Task GetFreeSpaceAsync_WithTheDirFooter_ReturnsBytes(string footer, long expected)
	{
		// Arrange
		CiscoIosFileDevice device = new() { FreeSpaceText = footer };
		await using DeviceSession session = await OpenAsync(device);

		// Act
		long free = await _platform.GetFreeSpaceAsync(session, "flash:", "flash:/image.bin", Ct);

		// Assert
		Assert.Equal(expected, free);
	}

	/// <summary>
	/// Verifies that a footer without a free-space figure is an error rather than zero.
	/// </summary>
	[Fact]
	public async Task GetFreeSpaceAsync_WithoutAFreeSpaceFigure_Throws()
	{
		// Arrange
		CiscoIosFileDevice device = new() { FreeSpaceText = "unknown" };
		await using DeviceSession session = await OpenAsync(device);

		// Act & Assert
		await Assert.ThrowsAsync<DeviceFileTransferException>(() => _platform.GetFreeSpaceAsync(session, "flash:", "flash:/image.bin", Ct));
	}

	#endregion

	#region Hash

	/// <summary>
	/// Verifies that the digest is read from <c>verify /md5 (path) = digest</c>.
	/// </summary>
	[Fact]
	public async Task GetRemoteHashAsync_WithVerifyOutput_ReturnsTheDigest()
	{
		// Arrange
		CiscoIosFileDevice device = new();
		device.Files["image.bin"] = _image;
		await using DeviceSession session = await OpenAsync(device);

		// Act
		string hash = await _platform.GetRemoteHashAsync(session, "flash:/image.bin", Ct);

		// Assert
		Assert.Equal(CiscoIosFileDevice.Md5Of(_image), hash);
		Assert.Equal(["verify /md5 flash:/image.bin"], device.Commands);
	}

	/// <summary>
	/// Verifies that the progress preamble printed by older IOS releases is ignored.
	/// </summary>
	[Fact]
	public async Task GetRemoteHashAsync_WithOlderIosPreamble_StillReturnsTheDigest()
	{
		// Arrange
		CiscoIosFileDevice device = new() { HashPreamble = "..........................................Done!\r\n.MD5 of flash:/image.bin Done!\r\n" };
		device.Files["image.bin"] = _image;
		await using DeviceSession session = await OpenAsync(device);

		// Act
		string hash = await _platform.GetRemoteHashAsync(session, "flash:/image.bin", Ct);

		// Assert
		Assert.Equal(CiscoIosFileDevice.Md5Of(_image), hash);
	}

	/// <summary>
	/// Verifies that output that is not a 32 digit hexadecimal digest is rejected, and the message does not echo it.
	/// </summary>
	[Theory]
	[InlineData("not-a-digest")]
	[InlineData("0123456789abcdef0123456789abcde")]
	[InlineData("0123456789abcdef0123456789abcdef0")]
	[InlineData("")]
	public async Task GetRemoteHashAsync_WithGarbageDigest_Throws(string digest)
	{
		// Arrange
		CiscoIosFileDevice device = new();
		device.Files["image.bin"] = _image;
		device.HashOverrides["image.bin"] = digest;
		await using DeviceSession session = await OpenAsync(device);

		// Act
		DeviceFileTransferException exception = await Assert.ThrowsAsync<DeviceFileTransferException>(() => _platform.GetRemoteHashAsync(session, "flash:/image.bin", Ct));

		// Assert
		Assert.DoesNotContain("image.bin", exception.Message, StringComparison.Ordinal);
	}

	/// <summary>
	/// Verifies that a missing file yields no digest and therefore an error.
	/// </summary>
	[Fact]
	public async Task GetRemoteHashAsync_WithAMissingFile_Throws()
	{
		// Arrange
		CiscoIosFileDevice device = new();
		await using DeviceSession session = await OpenAsync(device);

		// Act & Assert
		await Assert.ThrowsAsync<DeviceFileTransferException>(() => _platform.GetRemoteHashAsync(session, "flash:/missing.bin", Ct));
	}

	#endregion

	#region Cleanup and staging

	/// <summary>
	/// Verifies that a file is deleted with <c>delete /force</c> (no confirmation prompt), that a missing file is not an error, and that the platform does not
	/// stage uploads (<c>rename</c> is interactive and its behaviour over an existing file is not verified, so IOS uploads go straight to the destination).
	/// </summary>
	[Fact]
	public async Task DeleteFileAsync_SendsDeleteForceAndTheUploadIsNotStaged()
	{
		// Arrange
		CiscoIosFileDevice device = new();
		device.Files["image.bin"] = _image;
		await using DeviceSession session = await OpenAsync(device);

		// Act
		await _platform.DeleteFileAsync(session, "flash:/image.bin", Ct);
		await _platform.DeleteFileAsync(session, "flash:/image.bin", Ct);

		// Assert
		Assert.Empty(device.Files);
		Assert.Equal(["delete /force flash:/image.bin", "delete /force flash:/image.bin"], device.Commands);
		Assert.False(_platform.StagesUploads);
		Assert.Throws<DeviceUnsupportedException>(() => _platform.GetStagingPath("image.bin", "t0k"));
		await Assert.ThrowsAsync<DeviceUnsupportedException>(() => _platform.CommitStagedFileAsync(session, "flash:/a.part", "flash:/a", Ct));
		await Assert.ThrowsAsync<DeviceUnsupportedException>(() => _platform.PrepareStagingAsync(session, "flash:/a.part", Ct));
		await Assert.ThrowsAsync<DeviceUnsupportedException>(() => _platform.DeleteStagedFileAsync(session, "flash:/a.part", Ct));
		Assert.Empty(device.Commands.Skip(2));
	}

	#endregion
}
