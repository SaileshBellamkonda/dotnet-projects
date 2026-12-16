// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Security.Cryptography;

using static GoldBull.NetTiller.Core.Files.FileTransferRig;

namespace GoldBull.NetTiller.Core.Files;

public sealed partial class FileTransferServiceTests
{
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
}
