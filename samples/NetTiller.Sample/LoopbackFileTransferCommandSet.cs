// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Sample;

/// <summary>
/// The file-transfer command set of the sample platform: the rules of its one file system and the device commands a transfer needs, in the smallest form that satisfies <see cref="FileTransferCommandSet"/>.
/// </summary>
/// <remarks>
/// <para>
/// A platform descriptor names a command set (<see cref="PlatformDescriptor.FileTransferPlatform"/>) and the registry holds the instance under that name; the sample adds it next to the driver with
/// <see cref="DriversBuilderExtensions.AddFileTransferCommandSet"/>. A transfer asks the command set to judge the remote path and the file system before it opens a connection, so a request that the command set refuses
/// costs the device nothing: the loopback device has one file system, <see cref="FILE_SYSTEM"/>, and no path may climb out of it with a parent segment.
/// </para>
/// <para>
/// The command set does not move bytes: that is the job of the file channel, a capability the transport provides (<c>IFileTransferProvider</c>), and the loopback transport provides none, so a transfer to the sample ends at
/// the missing channel after it passed the plan. The operations that ask the device about a file answer for an empty file system; they are never reached without a channel and show the full shape of the contract.
/// </para>
/// </remarks>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores come from the repository's UPPER_SNAKE_CASE rule for constant fields.")]
internal sealed class LoopbackFileTransferCommandSet : FileTransferCommandSet
{
	/// <summary>The name of the command set, which the descriptor of the platform gives as its file-transfer platform.</summary>
	internal const string NAME = "loopback";

	/// <summary>The one file system of the loopback device, with the colon the paths carry.</summary>
	internal const string FILE_SYSTEM = "mem:";

	private const string PARENT_SEGMENT = "..";

	/// <inheritdoc/>
	public override string Name => NAME;

	/// <inheritdoc/>
	public override FileHashAlgorithm HashAlgorithm => FileHashAlgorithm.Sha256;

	/// <inheritdoc/>
	public override string? DefaultFileSystem => FILE_SYSTEM;

	/// <inheritdoc/>
	public override void ValidateFileSystem(string fileSystem)
	{
		ArgumentNullException.ThrowIfNull(fileSystem);

		if (!string.Equals(fileSystem, FILE_SYSTEM, StringComparison.Ordinal))
		{
			throw Fail($"The loopback device has one file system, {FILE_SYSTEM}.");
		}
	}

	/// <inheritdoc/>
	public override void ValidateRemotePath(string remotePath)
	{
		ArgumentNullException.ThrowIfNull(remotePath);

		RejectControlCharacters(remotePath, "remote path");
		if (remotePath.Contains(PARENT_SEGMENT, StringComparison.Ordinal))
		{
			throw Fail("The remote path must not contain a parent segment.");
		}
	}

	/// <inheritdoc/>
	public override RemoteLocation Split(string remotePath)
	{
		ArgumentNullException.ThrowIfNull(remotePath);

		return remotePath.StartsWith(FILE_SYSTEM, StringComparison.Ordinal)
			? new RemoteLocation(FILE_SYSTEM, remotePath[FILE_SYSTEM.Length..])
			: new RemoteLocation(null, remotePath);
	}

	/// <inheritdoc/>
	public override string Join(string fileSystem, string path)
	{
		ArgumentNullException.ThrowIfNull(fileSystem);
		ArgumentNullException.ThrowIfNull(path);

		return fileSystem + path;
	}

	/// <inheritdoc/>
	public override Task<string> DetectFileSystemAsync(DeviceSession session, CancellationToken cancellationToken) => Task.FromResult(FILE_SYSTEM);

	/// <inheritdoc/>
	public override Task<bool> FileExistsAsync(DeviceSession session, string fullPath, CancellationToken cancellationToken) => Task.FromResult(false);

	/// <inheritdoc/>
	public override Task<long> GetFileSizeAsync(DeviceSession session, string fullPath, CancellationToken cancellationToken) => Task.FromResult(0L);

	/// <inheritdoc/>
	public override Task<long> GetFreeSpaceAsync(DeviceSession session, string fileSystem, string fullPath, CancellationToken cancellationToken) => Task.FromResult(long.MaxValue);

	/// <inheritdoc/>
	public override Task<string> GetRemoteHashAsync(DeviceSession session, string fullPath, CancellationToken cancellationToken) => Task.FromResult(string.Empty);
}
