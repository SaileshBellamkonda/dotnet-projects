// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Core.Files;

/// <summary>
/// A command set written the way a plug-in writes one: it overrides the abstract members only, so the virtual members keep their documented defaults, and it sends no command to a device.
/// </summary>
/// <remarks>
/// The path form is <c>file-system&gt;path</c> (for example <c>disk&gt;image.bin</c>), which no shipped command set uses, so a test can tell from a path which command set built it. A path with an exclamation
/// mark is refused with <see cref="FileTransferCommandSet.Fail"/>-style text, and the calls the file operations got are listed in <see cref="Calls"/>.
/// </remarks>
internal sealed class PlainCommandSet(string name = "plain", string? defaultFileSystem = "disk") : FileTransferCommandSet
{
	/// <summary>Gets the calls the file operations got, in order, as <c>operation:full path</c>.</summary>
	public List<string> Calls { get; } = [];

	/// <inheritdoc/>
	public override string Name => name;

	/// <inheritdoc/>
	public override FileHashAlgorithm HashAlgorithm => FileHashAlgorithm.Sha256;

	/// <inheritdoc/>
	public override string? DefaultFileSystem => defaultFileSystem;

	/// <summary>Exposes <see cref="FileTransferCommandSet.BaseName"/>.</summary>
	/// <param name="path">The path.</param>
	/// <returns>The last segment of the path.</returns>
	public static string LastSegment(string path) => BaseName(path);

	/// <summary>Exposes <see cref="FileTransferCommandSet.Fail"/>.</summary>
	/// <param name="message">The fixed message.</param>
	/// <returns>The exception.</returns>
	public static DeviceFileTransferException Failure(string message) => Fail(message);

	/// <summary>Exposes <see cref="FileTransferCommandSet.RejectControlCharacters"/>.</summary>
	/// <param name="value">The value.</param>
	/// <param name="description">The description used in the message.</param>
	public static void Reject(string value, string description) => RejectControlCharacters(value, description);

	/// <summary>Exposes <see cref="FileTransferCommandSet.RunAsync"/>.</summary>
	/// <param name="session">The open session.</param>
	/// <param name="command">The command.</param>
	/// <param name="readTimeout">The read timeout, or <see langword="null"/> for the session default.</param>
	/// <param name="cancellationToken">A <see cref="CancellationToken"/> to observe while waiting for the task to complete.</param>
	/// <returns>A <see cref="Task{TResult}"/> that returns the output of the command.</returns>
	public static Task<string> Run(DeviceSession session, string command, TimeSpan? readTimeout, CancellationToken cancellationToken) => RunAsync(session, command, readTimeout, cancellationToken);

	/// <inheritdoc/>
	public override void ValidateFileSystem(string fileSystem) => RejectControlCharacters(fileSystem, "file system");

	/// <inheritdoc/>
	public override void ValidateRemotePath(string remotePath)
	{
		RejectControlCharacters(remotePath, "remote path");
		if (remotePath.Contains('!', StringComparison.Ordinal))
		{
			throw Fail("The remote path contains an exclamation mark.");
		}
	}

	/// <inheritdoc/>
	public override RemoteLocation Split(string remotePath)
	{
		int separator = remotePath.IndexOf('>', StringComparison.Ordinal);
		return separator < 0 ? new RemoteLocation(null, remotePath) : new RemoteLocation(remotePath[..separator], remotePath[(separator + 1)..]);
	}

	/// <inheritdoc/>
	public override string Join(string fileSystem, string path) => $"{fileSystem}>{path}";

	/// <inheritdoc/>
	public override Task<string> DetectFileSystemAsync(DeviceSession session, CancellationToken cancellationToken) => Task.FromResult("detected");

	/// <inheritdoc/>
	public override Task<bool> FileExistsAsync(DeviceSession session, string fullPath, CancellationToken cancellationToken)
	{
		Calls.Add($"exists:{fullPath}");
		return Task.FromResult(false);
	}

	/// <inheritdoc/>
	public override Task<long> GetFileSizeAsync(DeviceSession session, string fullPath, CancellationToken cancellationToken)
	{
		Calls.Add($"size:{fullPath}");
		return Task.FromResult(0L);
	}

	/// <inheritdoc/>
	public override Task<long> GetFreeSpaceAsync(DeviceSession session, string fileSystem, string fullPath, CancellationToken cancellationToken)
	{
		Calls.Add($"space:{fullPath}");
		return Task.FromResult(long.MaxValue);
	}

	/// <inheritdoc/>
	public override Task<string> GetRemoteHashAsync(DeviceSession session, string fullPath, CancellationToken cancellationToken)
	{
		Calls.Add($"hash:{fullPath}");
		return Task.FromResult(string.Empty);
	}
}
