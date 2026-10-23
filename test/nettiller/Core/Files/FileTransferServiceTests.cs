// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Security.Cryptography;

using static GoldBull.NetTiller.Core.Files.FileTransferRig;

namespace GoldBull.NetTiller.Core.Files;

/// <summary>
/// End-to-end tests of <see cref="FileTransferService"/> over scripted device transcripts and a scripted file transfer provider.
/// </summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
[SuppressMessage("Security", "CA5394:Do not use insecure randomness", Justification = "Seeded pseudo-random data makes the property tests reproducible; nothing here is security related.")]
public sealed class FileTransferServiceTests
{
	private const string WRONG_MD5 = "00000000000000000000000000000000";

	private static readonly byte[] _image = Encoding.ASCII.GetBytes("IOS image bytes");

	private static readonly byte[] _other = Encoding.ASCII.GetBytes("a different image");

	private readonly ManualTimeProvider _time = new();

	private static CancellationToken Ct => TestSessions.Token;

	private static string Sha256Of(byte[] content) => Convert.ToHexString(SHA256.HashData(content));

	private static FileTransferRequest Put(string remotePath, byte[]? content = null, string? localPath = null, bool overwrite = false, bool verify = true, string? fileSystem = null) =>
		new()
		{
			Direction = FileTransferDirection.Put,
			RemotePath = remotePath,
			Content = content is null ? null : (ReadOnlyMemory<byte>?)content,
			LocalPath = localPath,
			Overwrite = overwrite,
			VerifyHash = verify,
			FileSystem = fileSystem,
		};

	private static FileTransferRequest Get(string remotePath, string localPath, bool overwrite = false, bool verify = true) =>
		new()
		{
			Direction = FileTransferDirection.Get,
			RemotePath = remotePath,
			LocalPath = localPath,
			Overwrite = overwrite,
			VerifyHash = verify,
		};

	private static void ConnectIosDeviceToProvider(IosFileDevice device, ScriptedFileTransferProvider provider) =>
		provider.OnUploaded = (remotePath, content) => device.Files[remotePath["flash:/".Length..]] = content;

	private static void PlaceOnIosDevice(IosFileDevice device, ScriptedFileTransferProvider provider, string name, byte[] content)
	{
		device.Files[name] = content;
		provider.Remote[$"flash:/{name}"] = content;
	}

	private async Task<DeviceSession> OpenIosAsync(IosFileDevice device)
	{
		ScriptedDeviceTransport transport = device.Attach(_time);
		return await TestSessions.OpenAsync("cisco_ios", transport, _time);
	}

	private async Task<DeviceSession> OpenLinuxAsync(LinuxFileDevice device)
	{
		ScriptedDeviceTransport transport = device.Attach(_time);
		return await TestSessions.OpenAsync("linux", transport, _time);
	}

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

	#region Download from IOS

	/// <summary>
	/// Verifies a download: the file is hashed while written, compared with the device MD5, and only then moved into place.
	/// </summary>
	[Fact]
	public async Task TransferAsync_GetNewFile_DownloadsVerifiesAndMovesIntoPlace()
	{
		// Arrange
		using TempDirectory root = new();
		IosFileDevice device = new();
		ScriptedFileTransferProvider provider = new();
		PlaceOnIosDevice(device, provider, "image.bin", _image);
		await using DeviceSession session = await OpenIosAsync(device);

		// Act
		FileTransferResult result = await RunAsync(session, provider, Get("flash:/image.bin", "image.bin"), root.Path, Ct);

		// Assert
		Assert.True(result.Verified);
		Assert.False(result.Skipped);
		Assert.Equal(_image.Length, result.BytesTransferred);
		Assert.Equal(Sha256Of(_image), result.Sha256);
		Assert.Equal(_image, await File.ReadAllBytesAsync(root.Combine("image.bin"), Ct));
		Assert.Equal([root.Combine("image.bin")], Directory.GetFileSystemEntries(root.Path));
		Assert.Equal(["flash:/image.bin"], provider.Downloads);
	}

	/// <summary>
	/// Verifies that a corrupt download never appears at the destination and leaves no temporary file.
	/// </summary>
	[Fact]
	public async Task TransferAsync_GetWithMismatchingHash_LeavesNothingBehind()
	{
		// Arrange
		using TempDirectory root = new();
		IosFileDevice device = new();
		ScriptedFileTransferProvider provider = new();
		PlaceOnIosDevice(device, provider, "image.bin", _image);
		device.HashOverrides["image.bin"] = WRONG_MD5;
		await using DeviceSession session = await OpenIosAsync(device);

		// Act
		DeviceFileTransferException exception = await Assert.ThrowsAsync<DeviceFileTransferException>(
			() => RunAsync(session, provider, Get("flash:/image.bin", "image.bin"), root.Path, Ct));

		// Assert
		Assert.Contains("does not match", exception.Message, StringComparison.Ordinal);
		Assert.DoesNotContain(WRONG_MD5, exception.Message, StringComparison.Ordinal);
		Assert.Empty(Directory.GetFileSystemEntries(root.Path));
	}

	/// <summary>
	/// Verifies that a failed mismatching download leaves an existing destination untouched.
	/// </summary>
	[Fact]
	public async Task TransferAsync_GetWithMismatchingHashOverAnExistingFile_KeepsTheOldFile()
	{
		// Arrange
		using TempDirectory root = new();
		root.WriteFile("image.bin", _other);
		IosFileDevice device = new();
		ScriptedFileTransferProvider provider = new();
		PlaceOnIosDevice(device, provider, "image.bin", _image);
		device.HashOverrides["image.bin"] = WRONG_MD5;
		await using DeviceSession session = await OpenIosAsync(device);

		// Act
		await Assert.ThrowsAsync<DeviceFileTransferException>(
			() => RunAsync(session, provider, Get("flash:/image.bin", "image.bin", overwrite: true), root.Path, Ct));

		// Assert
		Assert.Equal(_other, await File.ReadAllBytesAsync(root.Combine("image.bin"), Ct));
		Assert.Single(Directory.GetFileSystemEntries(root.Path));
	}

	/// <summary>
	/// Verifies that an identical local file is skipped without a download.
	/// </summary>
	[Fact]
	public async Task TransferAsync_GetExistingIdenticalFile_SkipsWithoutDownloading()
	{
		// Arrange
		using TempDirectory root = new();
		root.WriteFile("image.bin", _image);
		IosFileDevice device = new();
		ScriptedFileTransferProvider provider = new();
		PlaceOnIosDevice(device, provider, "image.bin", _image);
		await using DeviceSession session = await OpenIosAsync(device);

		// Act
		FileTransferResult result = await RunAsync(session, provider, Get("flash:/image.bin", "image.bin"), root.Path, Ct);

		// Assert
		Assert.True(result.Skipped);
		Assert.True(result.Verified);
		Assert.Equal(0, result.BytesTransferred);
		Assert.Equal(Sha256Of(_image), result.Sha256);
		Assert.Empty(provider.Calls);
	}

	/// <summary>
	/// Verifies that a different local file is refused without overwrite and replaced with it.
	/// </summary>
	[Theory]
	[InlineData(false)]
	[InlineData(true)]
	public async Task TransferAsync_GetOverExistingDifferentFile_HonoursOverwrite(bool overwrite)
	{
		// Arrange
		using TempDirectory root = new();
		root.WriteFile("image.bin", _other);
		IosFileDevice device = new();
		ScriptedFileTransferProvider provider = new();
		PlaceOnIosDevice(device, provider, "image.bin", _image);
		await using DeviceSession session = await OpenIosAsync(device);

		// Act
		Task<FileTransferResult> transfer = RunAsync(session, provider, Get("flash:/image.bin", "image.bin", overwrite), root.Path, Ct);

		// Assert
		if (overwrite)
		{
			FileTransferResult result = await transfer;
			Assert.True(result.Verified);
			Assert.Equal(_image, await File.ReadAllBytesAsync(root.Combine("image.bin"), Ct));
		}
		else
		{
			await Assert.ThrowsAsync<DeviceFileTransferException>(() => transfer);
			Assert.Equal(_other, await File.ReadAllBytesAsync(root.Combine("image.bin"), Ct));
		}

		Assert.Single(Directory.GetFileSystemEntries(root.Path));
	}

	/// <summary>
	/// Verifies that a download of a file that is not on the device fails clearly, without a temporary file.
	/// </summary>
	[Fact]
	public async Task TransferAsync_GetMissingRemoteFile_Throws()
	{
		// Arrange
		using TempDirectory root = new();
		IosFileDevice device = new();
		ScriptedFileTransferProvider provider = new();
		await using DeviceSession session = await OpenIosAsync(device);

		// Act
		DeviceFileTransferException exception = await Assert.ThrowsAsync<DeviceFileTransferException>(
			() => RunAsync(session, provider, Get("flash:/missing.bin", "image.bin"), root.Path, Ct));

		// Assert
		Assert.Contains("not found on the device", exception.Message, StringComparison.Ordinal);
		Assert.Empty(Directory.GetFileSystemEntries(root.Path));
	}

	/// <summary>
	/// Verifies that too little local free space stops the download before the file channel is used.
	/// </summary>
	[Fact]
	public async Task TransferAsync_GetWithInsufficientLocalSpace_ThrowsBeforeDownloading()
	{
		// Arrange
		using TempDirectory root = new();
		IosFileDevice device = new();
		ScriptedFileTransferProvider provider = new();
		PlaceOnIosDevice(device, provider, "image.bin", _image);
		await using DeviceSession session = await OpenIosAsync(device);
		FileTransferEnvironment environment = new() { LocalFreeSpace = static _ => 1 };

		// Act
		DeviceFileTransferException exception = await Assert.ThrowsAsync<DeviceFileTransferException>(
			() => RunAsync(session, provider, Get("flash:/image.bin", "image.bin"), root.Path, environment, Ct));

		// Assert
		Assert.Contains("free space", exception.Message, StringComparison.Ordinal);
		Assert.Empty(provider.Calls);
	}

	/// <summary>
	/// Verifies that turning verification off skips the hash commands and reports the download as not verified.
	/// </summary>
	[Fact]
	public async Task TransferAsync_GetWithoutVerification_SendsNoHashCommand()
	{
		// Arrange
		using TempDirectory root = new();
		IosFileDevice device = new();
		ScriptedFileTransferProvider provider = new();
		PlaceOnIosDevice(device, provider, "image.bin", _image);
		await using DeviceSession session = await OpenIosAsync(device);

		// Act
		FileTransferResult result = await RunAsync(session, provider, Get("flash:/image.bin", "image.bin", verify: false), root.Path, Ct);

		// Assert
		Assert.False(result.Verified);
		Assert.Equal(_image, await File.ReadAllBytesAsync(root.Combine("image.bin"), Ct));
		Assert.DoesNotContain(device.Commands, static command => command.StartsWith("verify", StringComparison.Ordinal));
	}

	/// <summary>
	/// Verifies that downloads are confined to the transfer root and refused without one.
	/// </summary>
	[Theory]
	[InlineData("../image.bin", true)]
	[InlineData("/tmp/image.bin", true)]
	[InlineData("missing-dir/image.bin", true)]
	[InlineData("image.bin", false)]
	public async Task TransferAsync_GetToAnUnsafeDestination_IsRefused(string localPath, bool refused)
	{
		// Arrange
		using TempDirectory root = new();
		IosFileDevice device = new();
		ScriptedFileTransferProvider provider = new();
		PlaceOnIosDevice(device, provider, "image.bin", _image);
		await using DeviceSession session = await OpenIosAsync(device);

		// Act
		Exception? exception = await Record.ExceptionAsync(() => RunAsync(session, provider, Get("flash:/image.bin", localPath), root.Path, Ct));
		Exception? withoutRoot = await Record.ExceptionAsync(() => RunAsync(session, provider, Get("flash:/image.bin", localPath), null, Ct));

		// Assert
		Assert.Equal(refused, exception is DeviceFileTransferException);
		Assert.IsType<DeviceFileTransferException>(withoutRoot);
	}

	/// <summary>
	/// Verifies that a download cannot be written through a link that leaves the root.
	/// </summary>
	[Fact]
	public async Task TransferAsync_GetThroughASymlinkOutOfTheRoot_IsRefused()
	{
		// Arrange
		using TempDirectory outside = new();
		using TempDirectory root = new();
		TempDirectory.CreateLinkOrSkip(root.Combine("escape"), outside.Path, directory: true);
		IosFileDevice device = new();
		ScriptedFileTransferProvider provider = new();
		PlaceOnIosDevice(device, provider, "image.bin", _image);
		await using DeviceSession session = await OpenIosAsync(device);

		// Act & Assert
		await Assert.ThrowsAsync<DeviceFileTransferException>(
			() => RunAsync(session, provider, Get("flash:/image.bin", "escape/image.bin"), root.Path, Ct));
		Assert.Empty(Directory.GetFileSystemEntries(outside.Path));
		Assert.Empty(provider.Calls);
	}

	/// <summary>
	/// Verifies that a downloaded device file, and the temporary file it is written to, are readable by their owner only on Unix from the moment they exist
	/// (a device file can hold configuration or keys), whatever the umask.
	/// </summary>
	[Fact]
	[SuppressMessage("Interoperability", "CA1416:Validate platform compatibility",
		Justification = "The test skips itself on Windows before reaching the Unix-only calls.")]
	public async Task TransferAsync_GetOnUnix_CreatesOwnerOnlyFiles()
	{
		// Arrange
		Assert.SkipWhen(OperatingSystem.IsWindows(), "Unix file modes do not apply on Windows.");
		using TempDirectory root = new();
		IosFileDevice device = new();
		ScriptedFileTransferProvider provider = new();
		PlaceOnIosDevice(device, provider, "image.bin", _image);
		List<UnixFileMode> temporaryModes = [];
		provider.BeforeTransfer = _ =>
		{
			temporaryModes.AddRange(Directory.GetFiles(root.Path, "*.part").Select(static path => File.GetUnixFileMode(path)));
			return Task.CompletedTask;
		};
		await using DeviceSession session = await OpenIosAsync(device);

		// Act
		_ = await RunAsync(session, provider, Get("flash:/image.bin", "image.bin"), root.Path, Ct);

		// Assert
		Assert.Equal(UnixFileMode.UserRead | UnixFileMode.UserWrite, Assert.Single(temporaryModes));
		Assert.Equal(UnixFileMode.UserRead | UnixFileMode.UserWrite, File.GetUnixFileMode(root.Combine("image.bin")));
	}

	/// <summary>
	/// Verifies that overwriting a world-readable local file with a download leaves an owner-only file: the destination does not keep the wider mode of the file it replaces.
	/// </summary>
	[Fact]
	[SuppressMessage("Interoperability", "CA1416:Validate platform compatibility",
		Justification = "The test skips itself on Windows before reaching the Unix-only calls.")]
	public async Task TransferAsync_GetOverAWorldReadableFile_ReplacesItWithAnOwnerOnlyFile()
	{
		// Arrange
		Assert.SkipWhen(OperatingSystem.IsWindows(), "Unix file modes do not apply on Windows.");
		using TempDirectory root = new();
		string destination = root.WriteFile("image.bin", _other);
		File.SetUnixFileMode(destination, UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.GroupRead | UnixFileMode.OtherRead | UnixFileMode.OtherWrite);
		IosFileDevice device = new();
		ScriptedFileTransferProvider provider = new();
		PlaceOnIosDevice(device, provider, "image.bin", _image);
		await using DeviceSession session = await OpenIosAsync(device);

		// Act
		_ = await RunAsync(session, provider, Get("flash:/image.bin", "image.bin", overwrite: true), root.Path, Ct);

		// Assert
		Assert.Equal(_image, await File.ReadAllBytesAsync(destination, Ct));
		Assert.Equal(UnixFileMode.UserRead | UnixFileMode.UserWrite, File.GetUnixFileMode(destination));
	}

	#endregion

	#region Linux

	/// <summary>
	/// Verifies a Linux upload: a relative path lands in the default directory, the file is staged next to it, verified there with its SHA-256, moved into place,
	/// and the copy goes to the staged path with an owner-only mode.
	/// </summary>
	[Fact]
	public async Task TransferAsync_LinuxPut_UploadsAndVerifiesTheSha256()
	{
		// Arrange
		byte[] archive = Encoding.ASCII.GetBytes("archive bytes");
		LinuxFileDevice device = new();
		ScriptedFileTransferProvider provider = new()
		{
			OnUploaded = device.Receive
		};
		await using DeviceSession session = await OpenLinuxAsync(device);
		FileTransferEnvironment environment = new() { NewStagingToken = static () => "t0k" };

		// Act
		FileTransferResult result = await RunAsync(session, provider, Put("backup.tgz", archive), null, environment, Ct);

		// Assert
		Assert.True(result.Verified);
		Assert.Equal(Sha256Of(archive), result.Sha256);
		Assert.Equal("/var/tmp/.nettiller-t0k.part/upload", Assert.Single(provider.Uploads).RemotePath);
		Assert.Equal(
			[
				"""sh -c 'if test -e "$1" || test -h "$1"; then echo NETTILLER_""EXISTS; else echo NETTILLER_""ABSENT; fi' nettiller '/var/tmp/backup.tgz'""",
				"df -Pk -- '/var/tmp'",
				"""sh -c 'umask 077 && mkdir -m 700 -- "$1" && echo NETTILLER_""STAGED' nettiller '/var/tmp/.nettiller-t0k.part'""",
				"sha256sum < '/var/tmp/.nettiller-t0k.part/upload'",
				"""sh -c 'm=$(stat -L -c %a -- "$2" 2>/dev/null); r=COPIED; case $m in ""|*[!0-7]*) m=600; r=RESTRICTED; test -e "$2" || { m=; r=DEFAULT; };; *) m=$(printf %o $((0$m&0777)));; esac; test -z "$m" || chmod -- "$m" "$1" 2>/dev/null || r=FAILED; echo NETTILLER_""MODE_$r' nettiller '/var/tmp/.nettiller-t0k.part/upload' '/var/tmp/backup.tgz'""",
				"""sh -c 'test ! -d "$2" && mv -f -- "$1" "$2" && { rmdir -- "$3" 2>/dev/null; echo NETTILLER_""MOVED; }' nettiller '/var/tmp/.nettiller-t0k.part/upload' '/var/tmp/backup.tgz' '/var/tmp/.nettiller-t0k.part'""",
			],
			device.Commands);
		Assert.Equal([("/var/tmp/.nettiller-t0k.part/upload", "/var/tmp/backup.tgz")], device.Moves);
		Assert.Equal(["/var/tmp/backup.tgz"], device.Files.Keys);
		Assert.Empty(device.Directories);
		Assert.Equal((FileTransferDirection.Put, "/var/tmp/.nettiller-t0k.part/upload", (UnixFileMode?)(UnixFileMode.UserRead | UnixFileMode.UserWrite)), Assert.Single(provider.Calls));
	}

	/// <summary>
	/// Verifies a Linux download of an absolute path.
	/// </summary>
	[Fact]
	public async Task TransferAsync_LinuxGet_DownloadsAndVerifies()
	{
		// Arrange
		byte[] archive = Encoding.ASCII.GetBytes("archive bytes");
		using TempDirectory root = new();
		LinuxFileDevice device = new();
		device.Files["/srv/backup.tgz"] = archive;
		ScriptedFileTransferProvider provider = new();
		provider.Remote["/srv/backup.tgz"] = archive;
		await using DeviceSession session = await OpenLinuxAsync(device);

		// Act
		FileTransferResult result = await RunAsync(session, provider, Get("/srv/backup.tgz", "backup.tgz"), root.Path, Ct);

		// Assert
		Assert.True(result.Verified);
		Assert.Equal(archive, await File.ReadAllBytesAsync(root.Combine("backup.tgz"), Ct));
	}

	/// <summary>
	/// Verifies that a Linux path with shell metacharacters reaches the device only quoted, and the file is still transferred.
	/// </summary>
	[Fact]
	public async Task TransferAsync_LinuxPutWithShellMetacharacters_QuotesEveryCommand()
	{
		// Arrange
		LinuxFileDevice device = new();
		ScriptedFileTransferProvider provider = new()
		{
			OnUploaded = device.Receive
		};
		await using DeviceSession session = await OpenLinuxAsync(device);

		// Act
		FileTransferResult result = await RunAsync(session, provider, Put("/var/tmp/it's $(reboot);x", _image), null, Ct);

		// Assert
		Assert.True(result.Verified);
		Assert.All(device.Commands, static command => Assert.DoesNotContain("$(reboot)", command.Replace("'/var/tmp/it'\\''s $(reboot);x'", string.Empty, StringComparison.Ordinal), StringComparison.Ordinal));
	}

	#endregion

	#region Request validation and failures

	/// <summary>
	/// Verifies the request shape rules: an upload needs exactly one source, a download needs a local path and no inline content.
	/// </summary>
	[Fact]
	public async Task TransferAsync_WithAnInvalidRequestShape_ThrowsArgumentException()
	{
		// Arrange
		IosFileDevice device = new();
		ScriptedFileTransferProvider provider = new();
		await using DeviceSession session = await OpenIosAsync(device);
		FileTransferRequest[] invalid =
		[
			Put("flash:/image.bin"),
			Put("flash:/image.bin", _image, "image.bin"),
			Get("flash:/image.bin", "image.bin") with { Content = _image },
			Get("flash:/image.bin", "image.bin") with { LocalPath = null },
			Put("flash:/image.bin", _image) with { Direction = (FileTransferDirection)99 },
		];

		// Act & Assert
		foreach (FileTransferRequest request in invalid)
		{
			await Assert.ThrowsAsync<ArgumentException>(() => RunAsync(session, provider, request, null, Ct));
		}

		Assert.Empty(provider.Calls);
		Assert.Empty(device.Commands);
	}

	/// <summary>
	/// Verifies that an IOS request whose remote path ends in a line break is refused before anything reaches the device, for both directions.
	/// This is the public route to the path validator of the platform (the service validates the request before it sends a command): a path that slips
	/// through it (<c>$</c> matches before a final <c>\n</c>) is interpolated into a <c>dir</c>, <c>verify</c> or <c>delete</c> command.
	/// A file system name cannot reach the device this way (it is joined to the path, which puts the line break in the middle of
	/// the full path); its own check is covered on the platform.
	/// </summary>
	[Theory]
	[InlineData(FileTransferDirection.Put, "flash:/image.bin\n", null)]
	[InlineData(FileTransferDirection.Put, "image.bin\n", "flash:")]
	[InlineData(FileTransferDirection.Get, "flash:/image.bin\n", null)]
	[InlineData(FileTransferDirection.Get, "image.bin\n", "flash:")]
	public async Task TransferAsync_IosPathWithATrailingLineBreak_IsRefusedBeforeAnythingIsSent(FileTransferDirection direction, string remotePath, string? fileSystem)
	{
		// Arrange
		// A real root: without one a download is refused for that reason before it reaches the device, which would hide the check under test.
		using TempDirectory root = new();
		IosFileDevice device = new();
		ScriptedFileTransferProvider provider = new();
		FileTransferRequest request = direction == FileTransferDirection.Put
			? Put(remotePath, _image, fileSystem: fileSystem)
			: Get(remotePath, "image.bin") with { FileSystem = fileSystem };
		await using DeviceSession session = await OpenIosAsync(device);

		// Act
		DeviceFileTransferException exception = await Assert.ThrowsAsync<DeviceFileTransferException>(() => RunAsync(session, provider, request, root.Path, Ct));

		// Assert
		Assert.Empty(device.Commands);
		Assert.Empty(provider.Calls);
		Assert.DoesNotContain("image.bin", exception.Message, StringComparison.Ordinal);
	}

	/// <summary>
	/// Verifies null argument handling of the service and the shape rules of the plan.
	/// </summary>
	[Fact]
	public async Task TransferAsync_WithNullArguments_Throws()
	{
		// Arrange
		IosFileDevice device = new();
		ScriptedFileTransferProvider provider = new();
		await using DeviceSession session = await OpenIosAsync(device);
		FileTransferPlan plan = PlanFor(Put("flash:/image.bin", _image), "cisco_ios", null);

		// Act & Assert
		await Assert.ThrowsAsync<ArgumentNullException>(() => FileTransferService.TransferAsync(null!, provider, plan, FileTransferEnvironment.Default, Ct));
		await Assert.ThrowsAsync<ArgumentNullException>(() => FileTransferService.TransferAsync(session, null!, plan, FileTransferEnvironment.Default, Ct));
		await Assert.ThrowsAsync<ArgumentNullException>(() => FileTransferService.TransferAsync(session, provider, null!, FileTransferEnvironment.Default, Ct));
		await Assert.ThrowsAsync<ArgumentNullException>(() => FileTransferService.TransferAsync(session, provider, plan, null!, Ct));
		Assert.Empty(device.Commands);
	}

	/// <summary>
	/// Verifies that remote paths that could inject CLI text are refused before any command is sent.
	/// </summary>
	[Theory]
	[InlineData("flash:/image.bin\nreload")]
	[InlineData("flash:/image.bin | include x")]
	[InlineData("flash:/imag e.bin")]
	public async Task TransferAsync_WithAnUnsafeRemotePath_IsRefusedBeforeAnyCommand(string remotePath)
	{
		// Arrange
		IosFileDevice device = new();
		ScriptedFileTransferProvider provider = new();
		await using DeviceSession session = await OpenIosAsync(device);

		// Act & Assert
		await Assert.ThrowsAsync<DeviceFileTransferException>(() => RunAsync(session, provider, Put(remotePath, _image), null, Ct));
		Assert.Empty(device.Commands);
		Assert.Empty(provider.Calls);
	}

	/// <summary>
	/// Verifies that a failure of the file channel reaches the caller unchanged and no verification runs.
	/// </summary>
	[Fact]
	public async Task TransferAsync_WhenTheFileChannelFails_PropagatesTheFailure()
	{
		// Arrange
		IosFileDevice device = new();
		ScriptedFileTransferProvider provider = new() { Failure = new DeviceConnectionException("The file channel failed.") };
		await using DeviceSession session = await OpenIosAsync(device);

		// Act
		DeviceConnectionException exception = await Assert.ThrowsAsync<DeviceConnectionException>(
			() => RunAsync(session, provider, Put("flash:/image.bin", _image), null, Ct));

		// Assert
		Assert.Equal("The file channel failed.", exception.Message);
		Assert.DoesNotContain(device.Commands, static command => command.StartsWith("verify", StringComparison.Ordinal));
	}

	/// <summary>
	/// Verifies that cancelling during the copy surfaces as an <see cref="OperationCanceledException"/>.
	/// </summary>
	[Fact]
	public async Task TransferAsync_WhenCancelledDuringTheCopy_ThrowsOperationCanceled()
	{
		// Arrange
		IosFileDevice device = new();
		ScriptedFileTransferProvider provider = new();
		using CancellationTokenSource cancellation = CancellationTokenSource.CreateLinkedTokenSource(Ct);
		provider.BeforeTransfer = async token =>
		{
			await cancellation.CancelAsync();
			token.ThrowIfCancellationRequested();
		};
		await using DeviceSession session = await OpenIosAsync(device);

		// Act & Assert
		await Assert.ThrowsAnyAsync<OperationCanceledException>(
			() => RunAsync(session, provider, Put("flash:/image.bin", _image), null, cancellation.Token));
		Assert.DoesNotContain(device.Commands, static command => command.StartsWith("verify", StringComparison.Ordinal));
	}

	/// <summary>
	/// Verifies that a token that is already cancelled stops the transfer before it starts.
	/// </summary>
	[Fact]
	public async Task TransferAsync_WithACancelledToken_ThrowsOperationCanceled()
	{
		// Arrange
		IosFileDevice device = new();
		ScriptedFileTransferProvider provider = new();
		await using DeviceSession session = await OpenIosAsync(device);
		using CancellationTokenSource cancellation = new();
		await cancellation.CancelAsync();

		// Act & Assert
		await Assert.ThrowsAnyAsync<OperationCanceledException>(
			() => RunAsync(session, provider, Put("flash:/image.bin", _image), null, cancellation.Token));
		Assert.Empty(provider.Calls);
	}

	/// <summary>
	/// Verifies that exceeding the transfer time limit is a <see cref="DeviceFileTransferException"/> (not a cancellation) and closes the client.
	/// </summary>
	[Fact]
	public async Task TransferAsync_WhenTheTimeLimitIsExceeded_ThrowsFileTransferException()
	{
		// Arrange
		IosFileDevice device = new();
		ScriptedFileTransferProvider provider = new();
		ManualTimeProvider clock = new();
		provider.BeforeTransfer = token =>
		{
			clock.Advance(TimeSpan.FromMinutes(11));
			return Task.Delay(Timeout.Infinite, token);
		};
		await using DeviceSession session = await OpenIosAsync(device);
		FileTransferEnvironment environment = new() { Time = clock, TransferTimeout = TimeSpan.FromMinutes(10) };

		// Act
		DeviceFileTransferException exception = await Assert.ThrowsAsync<DeviceFileTransferException>(
			() => RunAsync(session, provider, Put("flash:/image.bin", _image), null, environment, Ct));

		// Assert
		Assert.Contains("time limit", exception.Message, StringComparison.Ordinal);
	}

	#endregion

	private sealed class UploadComparer : IEqualityComparer<(string RemotePath, byte[] Content)>
	{
		public bool Equals((string RemotePath, byte[] Content) x, (string RemotePath, byte[] Content) y) =>
			string.Equals(x.RemotePath, y.RemotePath, StringComparison.Ordinal) && x.Content.AsSpan().SequenceEqual(y.Content);

		public int GetHashCode((string RemotePath, byte[] Content) obj) => obj.RemotePath.GetHashCode(StringComparison.Ordinal);
	}
}
