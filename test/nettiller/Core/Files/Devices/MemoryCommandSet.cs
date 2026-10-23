// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Security.Cryptography;

namespace GoldBull.NetTiller.Core.Files;

/// <summary>
/// A command set that belongs to no vendor: the files of its device are the entries of <see cref="Files"/>, and what the file operations answer is computed from them. It sends no command to a device.
/// </summary>
/// <remarks>
/// The path form is <c>file-system&gt;path</c> (for example <c>disk&gt;image.bin</c>). Pair it with <see cref="ScriptedFileTransferProvider"/>: the provider serves a download from its own <c>Remote</c> entries and
/// reports an upload to <c>OnUploaded</c>, where a test stores the bytes in <see cref="Files"/>. A staging platform is made with <c>staged: true</c>; its staging path is the full path with the token and a <c>.part</c> suffix.
/// Every operation that answers asynchronously yields before it answers, as an operation does that waits for a device.
/// </remarks>
/// <param name="staged">Whether the platform stages uploads in a private place and moves the file into place when it is complete.</param>
/// <param name="md5">Whether the platform verifies by MD5 (the digest the device prints is an MD5 digest) instead of SHA-256.</param>
/// <param name="defaultFileSystem">The default file system of the platform, or <see langword="null"/> for a platform whose file system the service has to ask the device for.</param>
[SuppressMessage("Security", "CA5351:Do not use broken cryptographic algorithms", Justification = "A device prints an MD5 digest; the double answers the way such a device does.")]
internal sealed class MemoryCommandSet(bool staged = false, bool md5 = false, string? defaultFileSystem = "disk") : FileTransferCommandSet
{
	private const string FILE_SYSTEM = "disk";

	/// <summary>Gets the files of the device by full path.</summary>
	public Dictionary<string, byte[]> Files { get; } = new(StringComparer.Ordinal);

	/// <summary>Gets the operations that changed or prepared something on the device, in order, as <c>operation:full path</c>.</summary>
	public List<string> Calls { get; } = [];

	/// <summary>Gets how many times the service asked the device for its file system.</summary>
	public int FileSystemDetections { get; private set; }

	/// <summary>Gets or sets the exception that preparing the staging place throws, or <see langword="null"/> for none.</summary>
	public DeviceFileTransferException? PrepareFailure { get; set; }

	/// <inheritdoc/>
	public override string Name => "memory";

	/// <inheritdoc/>
	public override FileHashAlgorithm HashAlgorithm => md5 ? FileHashAlgorithm.Md5 : FileHashAlgorithm.Sha256;

	/// <inheritdoc/>
	public override string? DefaultFileSystem => defaultFileSystem;

	/// <inheritdoc/>
	public override bool StagesUploads => staged;

	/// <inheritdoc/>
	public override void ValidateFileSystem(string fileSystem) => RejectControlCharacters(fileSystem, "file system");

	/// <inheritdoc/>
	public override void ValidateRemotePath(string remotePath) => RejectControlCharacters(remotePath, "remote path");

	/// <inheritdoc/>
	public override RemoteLocation Split(string remotePath)
	{
		int separator = remotePath.IndexOf('>', StringComparison.Ordinal);
		return separator < 0 ? new RemoteLocation(null, remotePath) : new RemoteLocation(remotePath[..separator], remotePath[(separator + 1)..]);
	}

	/// <inheritdoc/>
	public override string Join(string fileSystem, string path) => $"{fileSystem}>{path}";

	/// <inheritdoc/>
	public override async Task<string> DetectFileSystemAsync(DeviceSession session, CancellationToken cancellationToken)
	{
		FileSystemDetections++;
		await Task.Yield();
		return FILE_SYSTEM;
	}

	/// <inheritdoc/>
	public override async Task<bool> FileExistsAsync(DeviceSession session, string fullPath, CancellationToken cancellationToken)
	{
		await Task.Yield();
		return Files.ContainsKey(fullPath);
	}

	/// <inheritdoc/>
	public override async Task<long> GetFileSizeAsync(DeviceSession session, string fullPath, CancellationToken cancellationToken)
	{
		await Task.Yield();
		return Files[fullPath].Length;
	}

	/// <inheritdoc/>
	public override async Task<long> GetFreeSpaceAsync(DeviceSession session, string fileSystem, string fullPath, CancellationToken cancellationToken)
	{
		await Task.Yield();
		return long.MaxValue;
	}

	/// <inheritdoc/>
	public override async Task<string> GetRemoteHashAsync(DeviceSession session, string fullPath, CancellationToken cancellationToken)
	{
		await Task.Yield();
		return Files.TryGetValue(fullPath, out byte[]? content) ? Convert.ToHexString(md5 ? MD5.HashData(content) : SHA256.HashData(content)) : string.Empty;
	}

	/// <inheritdoc/>
	public override string GetStagingPath(string path, string token) => $"{path}.{token}.part";

	/// <inheritdoc/>
	public override async Task PrepareStagingAsync(DeviceSession session, string stagedFullPath, CancellationToken cancellationToken)
	{
		Calls.Add($"prepare:{stagedFullPath}");
		await Task.Yield();
		if (PrepareFailure is not null)
		{
			throw PrepareFailure;
		}
	}

	/// <inheritdoc/>
	public override async Task<StagedFilePermissions> CommitStagedFileAsync(DeviceSession session, string stagedFullPath, string fullPath, CancellationToken cancellationToken)
	{
		Calls.Add($"commit:{stagedFullPath}");
		await Task.Yield();
		Files[fullPath] = Files[stagedFullPath];
		_ = Files.Remove(stagedFullPath);
		return StagedFilePermissions.Default;
	}

	/// <inheritdoc/>
	public override async Task DeleteStagedFileAsync(DeviceSession session, string stagedFullPath, CancellationToken cancellationToken)
	{
		Calls.Add($"delete-staged:{stagedFullPath}");
		await Task.Yield();
		_ = Files.Remove(stagedFullPath);
	}

	/// <inheritdoc/>
	public override async Task DeleteFileAsync(DeviceSession session, string fullPath, CancellationToken cancellationToken)
	{
		Calls.Add($"delete:{fullPath}");
		await Task.Yield();
		_ = Files.Remove(fullPath);
	}
}
