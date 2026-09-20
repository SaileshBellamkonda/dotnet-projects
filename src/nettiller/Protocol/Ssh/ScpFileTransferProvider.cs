// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using GoldBull.NetTiller.Core.Files;

namespace GoldBull.NetTiller.Protocol.Ssh;

/// <summary>
/// The SCP codec: moves one file between a stream and a path on the device over an exec channel of the connection that carries the shell of the lease.
/// </summary>
/// <remarks>
/// <para>
/// The provider is the <see cref="IFileTransferProvider"/> named <c>scp</c>. It runs <c>scp -t</c> (the device receives) or <c>scp -f</c> (the device sends) as an exec channel opened through the
/// <see cref="ISshChannelProvider"/> of the connection, so a transfer needs no connection of its own and charges the slot of the lease. It speaks the SCP protocol itself (see <see cref="ScpWire"/>), so no
/// SSH library type appears in this class or in what it returns, and it never buffers a file: the content moves in blocks between the channel and the stream of the caller.
/// </para>
/// <para>
/// Everything about a transfer except the bytes belongs to the caller: existence checks, free space, staging, hashing and the decision to replace a file. The provider fails with a
/// <see cref="DeviceFileTransferException"/> whose message is one fixed sentence; a failure to open the channel keeps its own type (<see cref="DeviceBusyException"/> when the
/// connection or the device allows no further channel, <see cref="DeviceConnectionException"/> when the connection is gone). A cancelled token ends the transfer at once and the channel is closed before
/// the cancellation reaches the caller, so no channel stays open on the device.
/// </para>
/// <para>
/// The device must start the exchange within a limit of its own (<see cref="IStartBoundedFileTransferProvider"/>): the first byte it sends after the command is awaited for the start timeout the caller passes, or
/// the default of <see cref="NetTillerOptions.FileTransferStartTimeout"/> when the transfer is requested through <see cref="IFileTransferProvider.TransferAsync"/>. A device that refuses the command and keeps the channel open
/// ends the transfer with a <see cref="DeviceFileTransferException"/> after that time, not after the limit of the whole transfer.
/// </para>
/// </remarks>
internal sealed class ScpFileTransferProvider : IStartBoundedFileTransferProvider
{
	// A device that sends faster than the disk of the caller writes would overflow the default bound of 16 MiB for received data, which closes the channel.
	private static readonly SshChannelOptions _channelOptions = new() { MaxBufferedBytes = 64 * 1024 * 1024 };

	// The start timeout of a transfer that is requested through the interface method, which carries none: the default of the public option, so the two never drift apart.
	private static readonly TimeSpan _defaultStartTimeout = new NetTillerOptions().FileTransferStartTimeout;

	private readonly ISshChannelProvider _channels;

	private readonly TimeProvider _time;

	/// <summary>Initializes a new instance of the <see cref="ScpFileTransferProvider"/> class.</summary>
	/// <param name="channels">Opens the exec channel on the connection of the lease.</param>
	/// <param name="time">The clock of the grace period after the last acknowledgement.</param>
	internal ScpFileTransferProvider(ISshChannelProvider channels, TimeProvider time)
	{
		ArgumentNullException.ThrowIfNull(channels);
		ArgumentNullException.ThrowIfNull(time);

		_channels = channels;
		_time = time;
	}

	/// <inheritdoc/>
	public string Protocol => "scp";

	/// <inheritdoc/>
	/// <remarks>The device gets the default of <see cref="NetTillerOptions.FileTransferStartTimeout"/> (30 seconds) to start the exchange.</remarks>
	public Task<FileTransferResult> TransferAsync(
		FileTransferDirection direction,
		string remotePath,
		Stream local,
		UnixFileMode? createMode = null,
		CancellationToken cancellationToken = default) =>
		TransferAsync(direction, remotePath, local, createMode, _defaultStartTimeout, cancellationToken);

	/// <inheritdoc/>
	/// <exception cref="ArgumentException"><paramref name="remotePath"/> is blank, or <paramref name="local"/> cannot be read (put) or written (get), or does not report its length (put).</exception>
	/// <exception cref="ArgumentOutOfRangeException"><paramref name="direction"/> is not defined, or <paramref name="startTimeout"/> is not positive.</exception>
	/// <exception cref="DeviceFileTransferException">The path cannot be used in the command, the device did not start the transfer in time, the device refused or cut off the transfer, or the local stream failed.</exception>
	/// <exception cref="DeviceUnsupportedException">The connection cannot open an exec channel.</exception>
	/// <exception cref="DeviceBusyException">The connection or the device allows no further channel.</exception>
	/// <exception cref="DeviceConnectionException">The connection is closed or was lost.</exception>
	/// <exception cref="OperationCanceledException"><paramref name="cancellationToken"/> was cancelled.</exception>
	public async Task<FileTransferResult> TransferAsync(
		FileTransferDirection direction,
		string remotePath,
		Stream local,
		UnixFileMode? createMode,
		TimeSpan startTimeout,
		CancellationToken cancellationToken)
	{
		ArgumentOutOfRangeException.ThrowIfLessThanOrEqual(startTimeout, TimeSpan.Zero);
		ArgumentException.ThrowIfNullOrWhiteSpace(remotePath);
		ArgumentNullException.ThrowIfNull(local);
		if (!Enum.IsDefined(direction))
		{
			throw new ArgumentOutOfRangeException(nameof(direction));
		}

		bool upload = direction == FileTransferDirection.Put;
		if (upload ? !local.CanRead : !local.CanWrite)
		{
			throw new ArgumentException(upload ? "The stream of an upload must be readable." : "The stream of a download must be writable.", nameof(local));
		}

		// The command is built (and the path checked) before anything is opened.
		string command = upload ? ScpWire.ReceiveCommand(remotePath) : ScpWire.SendCommand(remotePath);
		long size = upload ? GetSizeToSend(local) : 0;
		if (!_channels.Capabilities.SupportsExec)
		{
			throw new DeviceUnsupportedException("This SSH connection cannot run a command, which SCP needs.");
		}

		cancellationToken.ThrowIfCancellationRequested();
		ISshChannel channel = await _channels.OpenExecAsync(command, _channelOptions, cancellationToken).ConfigureAwait(false);
		await using (channel.ConfigureAwait(false))
		{
			ScpTransfer transfer = new(channel, upload, startTimeout, _time);
			long bytes = upload
				? await transfer.UploadAsync(local, size, createMode ?? ScpWire.DEFAULT_MODE, remotePath, cancellationToken).ConfigureAwait(false)
				: await transfer.DownloadAsync(local, cancellationToken).ConfigureAwait(false);
			return new FileTransferResult { BytesTransferred = bytes };
		}
	}

	private static long GetSizeToSend(Stream local)
	{
		long length;
		long position;
		try
		{
			length = local.Length;
			position = local.Position;
		}
		catch (NotSupportedException)
		{
			throw new ArgumentException("The stream of an upload must report its length and position: SCP announces the size before the first byte.", nameof(local));
		}

		return position <= length ? length - position : throw new ArgumentException("The stream of an upload is positioned beyond its end.", nameof(local));
	}
}
