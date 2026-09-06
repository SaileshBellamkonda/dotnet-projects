// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Core.Files;

/// <summary>
/// Runs a file transfer: the commands on the shell of the device, and the bytes on the file channel.
/// </summary>
/// <remarks>
/// <para>
/// The service is the orchestration of <see cref="INetTillerClient.TransferFileAsync(DeviceTarget, FileTransferRequest, CancellationToken)"/> after the connection exists. The request was already
/// turned into a <see cref="FileTransferPlan"/> (the pre-flight), so everything that can be refused without a device was refused. What is left needs the device, and it is done in this order.
/// </para>
/// <para>
/// <b>Upload.</b> Does the destination exist? When it does and the hash is verified, the hash of the source is computed (one pass over the source, nothing is buffered) and compared with the hash of
/// the destination: equal means nothing is sent and the result is <see cref="FileTransferResult.Skipped"/>. Otherwise an existing destination is refused unless <see cref="FileTransferRequest.Overwrite"/>
/// is set. Then the free space is compared with the size, the upload is staged when the platform stages (a private directory next to the destination), the bytes are sent through the
/// provider while they are hashed, the hash of the staged file on the device is compared with the hash of what was sent, and the staged file is moved over the destination. A failure, a
/// cancellation or an elapsed time limit removes what the transfer created.
/// </para>
/// <para>
/// <b>Download.</b> The file must exist; its size and, when verified, its hash are read on the device. A local file that is already there is hashed and compared the same way as an upload's
/// destination. The bytes go to a temporary file next to the destination (owner only), are hashed while they are written, compared with the hash of the device, and renamed into place, so a
/// failed download never leaves a partial file under the final name and never damages the file it would have replaced. The device cannot make the local file larger than the size it reported.
/// </para>
/// <para>
/// <b>Time and failures.</b> The whole transfer is bounded by <see cref="FileTransferEnvironment.TransferTimeout"/> on the clock of the environment; when it elapses the transfer fails with a
/// <see cref="DeviceFileTransferException"/>, not a cancellation. A cancellation by the caller stays a cancellation. A provider that bounds the start of the exchange
/// (<see cref="IStartBoundedFileTransferProvider"/>) is also given <see cref="FileTransferEnvironment.StartTimeout"/>, so a device that never answers the command that starts the transfer fails long before the
/// limit of the whole transfer. Messages are fixed text: no path, no device output.
/// </para>
/// </remarks>
internal static partial class FileTransferService
{
	/// <summary>The permissions the staged file of an upload is created with: owner only, because it sits in a private directory until it is complete.</summary>
	private const UnixFileMode STAGED_FILE_MODE = UnixFileMode.UserRead | UnixFileMode.UserWrite;

	private const int FILE_BUFFER_SIZE = 81920;

	/// <summary>The outcome of the data part of a transfer.</summary>
	/// <param name="Bytes">The bytes that moved.</param>
	/// <param name="Digests">The digests of the content.</param>
	/// <param name="Verified">Whether the hash on the device matched.</param>
	/// <param name="Skipped">Whether nothing moved because the destination already matched.</param>
	private readonly record struct TransferOutcome(long Bytes, ContentDigests Digests, bool Verified, bool Skipped);

	/// <summary>The remote file of a transfer, resolved against the device.</summary>
	/// <param name="FileSystem">The file system of the device the file is on.</param>
	/// <param name="FullPath">The full remote path.</param>
	private readonly record struct RemoteFile(string FileSystem, string FullPath);

	/// <summary>Moves the bytes of the file through the provider, with the start bound of the environment when the provider takes one.</summary>
	/// <param name="provider">Moves the bytes of the file.</param>
	/// <param name="direction">Whether the file is sent to the device or fetched from it.</param>
	/// <param name="remotePath">The path of the file on the device.</param>
	/// <param name="local">The stream the content is read from or written to.</param>
	/// <param name="createMode">The permissions of the file a put creates, or <see langword="null"/>.</param>
	/// <param name="environment">The limits of the transfer.</param>
	/// <param name="cancellationToken">A <see cref="CancellationToken"/> to observe while waiting for the task to complete.</param>
	/// <returns>A <see cref="Task{TResult}"/> that returns the number of bytes moved.</returns>
	/// <remarks>
	/// <para>This method is asynchronous and supports cancellation via the <paramref name="cancellationToken"/> parameter.</para>
	/// </remarks>
	private static Task<FileTransferResult> MoveBytesAsync(
		IFileTransferProvider provider,
		FileTransferDirection direction,
		string remotePath,
		Stream local,
		UnixFileMode? createMode,
		FileTransferEnvironment environment,
		CancellationToken cancellationToken) =>
		provider is IStartBoundedFileTransferProvider bounded
			? bounded.TransferAsync(direction, remotePath, local, createMode, environment.StartTimeout, cancellationToken)
			: provider.TransferAsync(direction, remotePath, local, createMode, cancellationToken);

	/// <summary>Runs a transfer on an open session.</summary>
	/// <param name="session">The open, prepared session whose shell runs the commands.</param>
	/// <param name="provider">Moves the bytes of the file.</param>
	/// <param name="plan">What the request means, from <see cref="FileTransferPlan.Create"/>.</param>
	/// <param name="environment">The clock, the limits and the logger of the transfer.</param>
	/// <param name="cancellationToken">A <see cref="CancellationToken"/> to observe while waiting for the task to complete.</param>
	/// <returns>A <see cref="Task{TResult}"/> that returns the result of the transfer.</returns>
	/// <exception cref="DeviceFileTransferException">The transfer failed: the destination exists and may not be replaced, the file is missing, there is no room, the hash does not match, the device or the channel failed, or the time limit elapsed.</exception>
	/// <exception cref="OperationCanceledException"><paramref name="cancellationToken"/> was cancelled.</exception>
	/// <remarks>
	/// <para>This method is asynchronous and supports cancellation via the <paramref name="cancellationToken"/> parameter.</para>
	/// </remarks>
	internal static async Task<FileTransferResult> TransferAsync(
		DeviceSession session,
		IFileTransferProvider provider,
		FileTransferPlan plan,
		FileTransferEnvironment environment,
		CancellationToken cancellationToken = default)
	{
		ArgumentNullException.ThrowIfNull(session);
		ArgumentNullException.ThrowIfNull(provider);
		ArgumentNullException.ThrowIfNull(plan);
		ArgumentNullException.ThrowIfNull(environment);

		long started = environment.Time.GetTimestamp();

		// The deadline runs on the injected clock (as the duration does), so tests need no real waiting.
		using CancellationTokenSource deadline = new(environment.TransferTimeout, environment.Time);
		using CancellationTokenSource timeout = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken, deadline.Token);
		try
		{
			RemoteFile remote = await ResolveRemoteAsync(session, plan, timeout.Token).ConfigureAwait(false);
			TransferOutcome outcome = plan.Request.Direction == FileTransferDirection.Put
				? await PutAsync(session, provider, plan, remote, environment, timeout.Token).ConfigureAwait(false)
				: await GetAsync(session, provider, plan, remote, environment, timeout.Token).ConfigureAwait(false);

			return new FileTransferResult
			{
				BytesTransferred = outcome.Bytes,
				Sha256 = outcome.Digests.Sha256,
				Verified = outcome.Verified,
				Skipped = outcome.Skipped,
				Duration = environment.Time.GetElapsedTime(started),
			};
		}
		catch (OperationCanceledException) when (!cancellationToken.IsCancellationRequested)
		{
			throw new DeviceFileTransferException("The file transfer exceeded its time limit.");
		}
	}

	/// <summary>Compares a local digest with the one printed by the device.</summary>
	/// <param name="localHash">The local hexadecimal digest.</param>
	/// <param name="remoteHash">The digest the device printed; devices print lower case.</param>
	/// <returns><see langword="true"/> when both are non-empty and equal, ignoring letter case.</returns>
	internal static bool CompareHash(string? localHash, string? remoteHash) =>
		!string.IsNullOrEmpty(localHash) && string.Equals(localHash, remoteHash, StringComparison.OrdinalIgnoreCase);

	/// <summary>Applies the space rule: the free space must exceed the size of the file.</summary>
	/// <param name="availableBytes">The free space.</param>
	/// <param name="requiredBytes">The size of the file.</param>
	/// <returns><see langword="true"/> when <paramref name="availableBytes"/> is greater than <paramref name="requiredBytes"/>.</returns>
	internal static bool IsSpaceSufficient(long availableBytes, long requiredBytes) => availableBytes > requiredBytes;

	/// <summary>Finds the file system of the device when the plan has none, and builds the checked full path.</summary>
	private static async Task<RemoteFile> ResolveRemoteAsync(DeviceSession session, FileTransferPlan plan, CancellationToken cancellationToken)
	{
		FileTransferCommandSet commandSet = plan.CommandSet;
		string fileSystem = plan.FileSystem
			?? commandSet.DefaultFileSystem
			?? await commandSet.DetectFileSystemAsync(session, cancellationToken).ConfigureAwait(false);

		return new RemoteFile(fileSystem, FileTransferPlan.ValidateFullPath(commandSet, fileSystem, plan.Path));
	}

	/// <summary>Deletes what a failed transfer created on the device, bounded by a limit of its own and never throwing, so it cannot replace the failure that is being reported.</summary>
	// While the scope is open, the commands that the command set sends change the device: a failure after one of them was sent is not retriable, and the command counts as sent.
	private static ChangingScope ChangingDevice(DeviceSession session)
	{
		session.EngineCommandsChangeDevice = true;
		return new ChangingScope(session);
	}

	private readonly struct ChangingScope(DeviceSession session) : IDisposable
	{
		public void Dispose() => session.EngineCommandsChangeDevice = false;
	}

	[SuppressMessage("Design", "CA1031:Do not catch general exception types",
		Justification = "Cleanup is best effort: whatever fails here (a timeout, a closed session, a device error) must not replace the failure of the transfer that is being reported.")]
	private static async Task DeleteQuietlyOnDeviceAsync(DeviceSession session, FileTransferCommandSet commandSet, string path, bool staged, FileTransferEnvironment environment)
	{
		// The token of the transfer is already cancelled or expired when the copy failed that way, so the cleanup runs under its own limit.
		using CancellationTokenSource limit = new(environment.CleanupTimeout, environment.Time);
		try
		{
			using ChangingScope changing = ChangingDevice(session);
			await (staged ? commandSet.DeleteStagedFileAsync(session, path, limit.Token) : commandSet.DeleteFileAsync(session, path, limit.Token)).ConfigureAwait(false);
		}
		catch (Exception ex) when (ex is not OutOfMemoryException)
		{
			_ = ex;
		}
	}
}
