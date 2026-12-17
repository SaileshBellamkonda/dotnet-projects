// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Security.Cryptography;

using static GoldBull.NetTiller.Core.Files.FileTransferRig;

namespace GoldBull.NetTiller.Core.Files;

public sealed partial class FileTransferServiceTests
{
	#region Upload to IOS

	/// <summary>
	/// Verifies the whole upload flow: exists check, space check, the copy on the file channel, then the device MD5 check.
	/// </summary>
	[Fact]
	public async Task TransferAsync_PutNewFile_UploadsThenVerifiesTheDeviceHash()
	{
		// Arrange
		IosFileDevice device = new();
		ScriptedFileTransferProvider provider = new();
		ConnectIosDeviceToProvider(device, provider);
		await using DeviceSession session = await OpenIosAsync(device);

		// Act
		FileTransferResult result = await RunAsync(session, provider, Put("flash:/image.bin", _image), null, Ct);

		// Assert
		Assert.Equal(_image.Length, result.BytesTransferred);
		Assert.True(result.Verified);
		Assert.False(result.Skipped);
		Assert.Equal(Sha256Of(_image), result.Sha256);
		Assert.Equal(("flash:/image.bin", _image), Assert.Single(provider.Uploads), new UploadComparer());
		Assert.Equal(["dir flash:/image.bin", "dir flash:", "verify /md5 flash:/image.bin"], device.Commands);
		Assert.Equal((FileTransferDirection.Put, "flash:/image.bin", (UnixFileMode?)null), Assert.Single(provider.Calls));
	}

	/// <summary>
	/// Verifies that a path with no file system prefix and no explicit file system makes the service detect the file system.
	/// </summary>
	[Fact]
	public async Task TransferAsync_PutWithoutFileSystem_DetectsItFirst()
	{
		// Arrange
		IosFileDevice device = new();
		ScriptedFileTransferProvider provider = new();
		ConnectIosDeviceToProvider(device, provider);
		await using DeviceSession session = await OpenIosAsync(device);

		// Act
		FileTransferResult result = await RunAsync(session, provider, Put("image.bin", _image), null, Ct);

		// Assert
		Assert.True(result.Verified);
		Assert.Equal(["dir", "dir flash:/image.bin", "dir flash:", "verify /md5 flash:/image.bin"], device.Commands);
		Assert.Equal("flash:/image.bin", Assert.Single(provider.Uploads).RemotePath);
	}

	/// <summary>
	/// Verifies that an explicit file system in the request is used instead of detection.
	/// </summary>
	[Fact]
	public async Task TransferAsync_PutWithExplicitFileSystem_SkipsDetection()
	{
		// Arrange
		IosFileDevice device = new();
		ScriptedFileTransferProvider provider = new();
		ConnectIosDeviceToProvider(device, provider);
		await using DeviceSession session = await OpenIosAsync(device);

		// Act
		FileTransferResult result = await RunAsync(session, provider, Put("image.bin", _image, fileSystem: "flash:"), null, Ct);

		// Assert
		Assert.True(result.Verified);
		Assert.DoesNotContain("dir", device.Commands);
		Assert.Equal("flash:/image.bin", Assert.Single(provider.Uploads).RemotePath);
	}

	/// <summary>
	/// Verifies that a hash mismatch after the copy is an error whose message carries no device output or digest.
	/// </summary>
	[Fact]
	public async Task TransferAsync_PutWithMismatchingDeviceHash_ThrowsWithoutDeviceOutput()
	{
		// Arrange
		IosFileDevice device = new();
		ScriptedFileTransferProvider provider = new();
		ConnectIosDeviceToProvider(device, provider);
		device.HashOverrides["image.bin"] = WRONG_MD5;
		await using DeviceSession session = await OpenIosAsync(device);

		// Act
		DeviceFileTransferException exception = await Assert.ThrowsAsync<DeviceFileTransferException>(
			() => RunAsync(session, provider, Put("flash:/image.bin", _image), null, Ct));

		// Assert
		Assert.DoesNotContain(WRONG_MD5, exception.Message, StringComparison.Ordinal);
		Assert.DoesNotContain(IosFileDevice.Md5Of(_image), exception.Message, StringComparison.OrdinalIgnoreCase);
		Assert.Contains("does not match", exception.Message, StringComparison.Ordinal);
	}

	/// <summary>
	/// Verifies that an existing identical file is skipped (the transfer is not needed) without using the file channel.
	/// </summary>
	[Theory]
	[InlineData(false)]
	[InlineData(true)]
	public async Task TransferAsync_PutExistingIdenticalFile_SkipsWithoutUploading(bool overwrite)
	{
		// Arrange
		IosFileDevice device = new();
		ScriptedFileTransferProvider provider = new();
		device.Files["image.bin"] = _image;
		await using DeviceSession session = await OpenIosAsync(device);

		// Act
		FileTransferResult result = await RunAsync(session, provider, Put("flash:/image.bin", _image, overwrite: overwrite), null, Ct);

		// Assert
		Assert.True(result.Skipped);
		Assert.True(result.Verified);
		Assert.Equal(0, result.BytesTransferred);
		Assert.Equal(Sha256Of(_image), result.Sha256);
		Assert.Empty(provider.Calls);
	}

	/// <summary>
	/// Verifies that a different existing file is refused unless overwriting is allowed.
	/// </summary>
	[Fact]
	public async Task TransferAsync_PutExistingDifferentFileWithoutOverwrite_Refuses()
	{
		// Arrange
		IosFileDevice device = new();
		ScriptedFileTransferProvider provider = new();
		device.Files["image.bin"] = _other;
		await using DeviceSession session = await OpenIosAsync(device);

		// Act
		DeviceFileTransferException exception = await Assert.ThrowsAsync<DeviceFileTransferException>(
			() => RunAsync(session, provider, Put("flash:/image.bin", _image), null, Ct));

		// Assert
		Assert.Equal(NetTillerFailureKind.FileTransferFailed, exception.FailureKind);
		Assert.Empty(provider.Calls);
	}

	/// <summary>
	/// Verifies that overwriting replaces a different existing file, hashing on the device before and after.
	/// </summary>
	[Fact]
	public async Task TransferAsync_PutExistingDifferentFileWithOverwrite_ReplacesIt()
	{
		// Arrange
		IosFileDevice device = new();
		ScriptedFileTransferProvider provider = new();
		ConnectIosDeviceToProvider(device, provider);
		device.Files["image.bin"] = _other;
		await using DeviceSession session = await OpenIosAsync(device);

		// Act
		FileTransferResult result = await RunAsync(session, provider, Put("flash:/image.bin", _image, overwrite: true), null, Ct);

		// Assert
		Assert.True(result.Verified);
		Assert.False(result.Skipped);
		Assert.Equal(2, device.Commands.Count(static command => command.StartsWith("verify /md5", StringComparison.Ordinal)));
		Assert.Equal(_image, device.Files["image.bin"]);
	}

	/// <summary>
	/// Verifies that turning verification off skips every hash command and reports the transfer as not verified.
	/// </summary>
	[Fact]
	public async Task TransferAsync_PutWithoutVerification_SendsNoHashCommand()
	{
		// Arrange
		IosFileDevice device = new();
		ScriptedFileTransferProvider provider = new();
		ConnectIosDeviceToProvider(device, provider);
		await using DeviceSession session = await OpenIosAsync(device);

		// Act
		FileTransferResult result = await RunAsync(session, provider, Put("flash:/image.bin", _image, verify: false), null, Ct);

		// Assert
		Assert.False(result.Verified);
		Assert.Equal(_image.Length, result.BytesTransferred);
		Assert.DoesNotContain(device.Commands, static command => command.StartsWith("verify", StringComparison.Ordinal));
	}

	/// <summary>
	/// Verifies that an existing file with verification off and no overwrite is refused, since it cannot be shown identical.
	/// </summary>
	[Fact]
	public async Task TransferAsync_PutExistingFileWithoutVerificationOrOverwrite_Refuses()
	{
		// Arrange
		IosFileDevice device = new();
		ScriptedFileTransferProvider provider = new();
		device.Files["image.bin"] = _image;
		await using DeviceSession session = await OpenIosAsync(device);

		// Act & Assert
		await Assert.ThrowsAsync<DeviceFileTransferException>(
			() => RunAsync(session, provider, Put("flash:/image.bin", _image, verify: false), null, Ct));
		Assert.Empty(provider.Calls);
	}

	/// <summary>
	/// Verifies that insufficient free space stops the upload before the file channel is used.
	/// </summary>
	[Fact]
	public async Task TransferAsync_PutWithInsufficientSpace_ThrowsBeforeUploading()
	{
		// Arrange
		IosFileDevice device = new() { FreeSpaceText = "10 bytes free" };
		ScriptedFileTransferProvider provider = new();
		await using DeviceSession session = await OpenIosAsync(device);

		// Act
		DeviceFileTransferException exception = await Assert.ThrowsAsync<DeviceFileTransferException>(
			() => RunAsync(session, provider, Put("flash:/image.bin", _image), null, Ct));

		// Assert
		Assert.Contains("free space", exception.Message, StringComparison.Ordinal);
		Assert.Empty(provider.Calls);
	}

	/// <summary>
	/// Verifies that content larger than the read buffers is hashed and copied whole.
	/// </summary>
	[Fact]
	public async Task TransferAsync_PutLargeContent_CopiesAllBytes()
	{
		// Arrange
		byte[] large = new byte[3 * 1024 * 1024 + 17];
		new Random(42).NextBytes(large);
		IosFileDevice device = new();
		ScriptedFileTransferProvider provider = new();
		ConnectIosDeviceToProvider(device, provider);
		await using DeviceSession session = await OpenIosAsync(device);

		// Act
		FileTransferResult result = await RunAsync(session, provider, Put("flash:/large.bin", large), null, Ct);

		// Assert
		Assert.Equal(large.Length, result.BytesTransferred);
		Assert.True(result.Verified);
		Assert.Equal(Sha256Of(large), result.Sha256);
		Assert.Equal(large, Assert.Single(provider.Uploads).Content);
	}

	/// <summary>
	/// Verifies that the duration comes from the injected time source.
	/// </summary>
	[Fact]
	public async Task TransferAsync_Put_ReportsDurationFromTheEnvironmentClock()
	{
		// Arrange
		ManualTimeProvider clock = new();
		IosFileDevice device = new();
		ScriptedFileTransferProvider provider = new()
		{
			OnUploaded = (remotePath, content) =>
			{
				device.Files[remotePath["flash:/".Length..]] = content;
				clock.Advance(TimeSpan.FromSeconds(3));
			}
		};
		await using DeviceSession session = await OpenIosAsync(device);
		FileTransferEnvironment environment = new() { Time = clock };

		// Act
		FileTransferResult result = await RunAsync(session, provider, Put("flash:/image.bin", _image), null, environment, Ct);

		// Assert
		Assert.Equal(TimeSpan.FromSeconds(3), result.Duration);
	}

	#endregion

	#region Upload from a local path

	/// <summary>
	/// Verifies an upload from a file inside the transfer root.
	/// </summary>
	[Fact]
	public async Task TransferAsync_PutFromLocalPath_UploadsTheFile()
	{
		// Arrange
		using TempDirectory root = new();
		root.WriteFile("images/image.bin", _image);
		IosFileDevice device = new();
		ScriptedFileTransferProvider provider = new();
		ConnectIosDeviceToProvider(device, provider);
		await using DeviceSession session = await OpenIosAsync(device);

		// Act
		FileTransferResult result = await RunAsync(session, provider, Put("flash:/image.bin", localPath: "images/image.bin"), root.Path, Ct);

		// Assert
		Assert.True(result.Verified);
		Assert.Equal(_image, Assert.Single(provider.Uploads).Content);
		Assert.Equal(Sha256Of(_image), result.Sha256);
	}

	/// <summary>
	/// Verifies that local paths that leave the root are refused before any device command is sent.
	/// </summary>
	[Theory]
	[InlineData("../outside.bin")]
	[InlineData("images/../../outside.bin")]
	[InlineData("/etc/passwd")]
	[InlineData("bad\0name.bin")]
	public async Task TransferAsync_PutFromPathOutsideTheRoot_IsRefusedBeforeAnyDeviceCommand(string localPath)
	{
		// Arrange
		using TempDirectory root = new();
		IosFileDevice device = new();
		ScriptedFileTransferProvider provider = new();
		await using DeviceSession session = await OpenIosAsync(device);

		// Act & Assert
		await Assert.ThrowsAsync<DeviceFileTransferException>(
			() => RunAsync(session, provider, Put("flash:/image.bin", localPath: localPath), root.Path, Ct));
		Assert.Empty(provider.Calls);
		Assert.DoesNotContain(device.Commands, static command => command.StartsWith("verify", StringComparison.Ordinal));
	}

	/// <summary>
	/// Verifies that a link inside the root that points outside it cannot be used to read an outside file.
	/// </summary>
	[Fact]
	public async Task TransferAsync_PutThroughASymlinkOutOfTheRoot_IsRefused()
	{
		// Arrange
		using TempDirectory outside = new();
		outside.WriteFile("secret.bin", _other);
		using TempDirectory root = new();
		TempDirectory.CreateLinkOrSkip(root.Combine("escape"), outside.Path, directory: true);
		IosFileDevice device = new();
		ScriptedFileTransferProvider provider = new();
		await using DeviceSession session = await OpenIosAsync(device);

		// Act & Assert
		await Assert.ThrowsAsync<DeviceFileTransferException>(
			() => RunAsync(session, provider, Put("flash:/image.bin", localPath: "escape/secret.bin"), root.Path, Ct));
		Assert.Empty(provider.Calls);
	}

	/// <summary>
	/// Verifies that a null transfer root refuses local paths with a clear message but still allows inline content.
	/// </summary>
	[Fact]
	public async Task TransferAsync_WithNoTransferRoot_RefusesLocalPathsButAllowsContent()
	{
		// Arrange
		IosFileDevice device = new();
		ScriptedFileTransferProvider provider = new();
		ConnectIosDeviceToProvider(device, provider);
		await using DeviceSession session = await OpenIosAsync(device);

		// Act
		DeviceFileTransferException exception = await Assert.ThrowsAsync<DeviceFileTransferException>(
			() => RunAsync(session, provider, Put("flash:/image.bin", localPath: "image.bin"), null, Ct));
		FileTransferResult inline = await RunAsync(session, provider, Put("flash:/image.bin", _image), null, Ct);

		// Assert
		Assert.Contains("no file transfer root", exception.Message, StringComparison.Ordinal);
		Assert.True(inline.Verified);
	}

	/// <summary>
	/// Verifies that an upload of a local file that does not exist is an error.
	/// </summary>
	[Fact]
	public async Task TransferAsync_PutFromAMissingLocalFile_Throws()
	{
		// Arrange
		using TempDirectory root = new();
		IosFileDevice device = new();
		ScriptedFileTransferProvider provider = new();
		await using DeviceSession session = await OpenIosAsync(device);

		// Act
		DeviceFileTransferException exception = await Assert.ThrowsAsync<DeviceFileTransferException>(
			() => RunAsync(session, provider, Put("flash:/image.bin", localPath: "missing.bin"), root.Path, Ct));

		// Assert
		Assert.Contains("not found", exception.Message, StringComparison.Ordinal);
	}

	#endregion
}
