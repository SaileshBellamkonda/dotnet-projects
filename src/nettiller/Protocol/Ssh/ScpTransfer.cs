// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Buffers;

namespace GoldBull.NetTiller.Protocol.Ssh;

/// <summary>
/// One SCP exchange over an open exec channel: the acknowledgements, the header line and the bytes of one file, in either direction.
/// </summary>
/// <remarks>
/// <para>
/// The class holds no state beyond the channel and is used once. It never reads text from the device into a message: a refusal byte, a header that does not parse and an early end of the channel all
/// become a <see cref="DeviceFileTransferException"/> with a fixed sentence, so a path, a user name or a banner the device prints cannot reach a log or a caller.
/// </para>
/// <para>
/// Every wait observes the token, so cancelling ends the exchange at once; the caller disposes the channel, which is what closes the exec on the device. After the last acknowledgement
/// the exchange waits briefly for the device to end the command, so that the file is closed on the device before the caller asks anything about it; a device that does not end it is not an error, because
/// the acknowledgement already said the file is complete.
/// </para>
/// <para>
/// The start of the exchange has a limit of its own. The device answers the command that starts the transfer with a first byte (the acknowledgement of a sink, the header of a source). The library that
/// carries the channel does not report a command that the device refused, so a device that refuses it and keeps the channel open is silent for good; without a limit the caller would wait for the time limit of the
/// whole transfer. The first byte is therefore awaited for at most the start timeout, on the injected clock, and a device that has not answered by then fails the transfer with a fixed sentence. Only the first byte
/// is bounded: once the device has answered, the exchange is as slow as the device and the link are, within the limit of the whole transfer.
/// </para>
/// </remarks>
internal sealed class ScpTransfer
{
	/// <summary>The size of the blocks the file moves in.</summary>
	internal const int BLOCK_SIZE = 32 * 1024;

	/// <summary>The time the device gets to end the command after the last acknowledgement.</summary>
	internal static readonly TimeSpan EndGrace = TimeSpan.FromSeconds(2);

	private static readonly byte[] _okByte = [ScpWire.ACK_OK];

	private readonly ISshChannel _channel;

	private readonly string _verb;

	private readonly TimeProvider _time;

	private readonly TimeSpan _startTimeout;

	private readonly byte[] _one = new byte[1];

	/// <summary>Initializes a new instance of the <see cref="ScpTransfer"/> class.</summary>
	/// <param name="channel">The open exec channel that runs <c>scp -t</c> or <c>scp -f</c>.</param>
	/// <param name="upload"><see langword="true"/> for a file sent to the device.</param>
	/// <param name="startTimeout">The longest time the device gets to send its first byte.</param>
	/// <param name="time">The clock of the start timeout and of the grace period.</param>
	/// <exception cref="ArgumentNullException"><paramref name="channel"/> or <paramref name="time"/> is <see langword="null"/>.</exception>
	/// <exception cref="ArgumentOutOfRangeException"><paramref name="startTimeout"/> is not positive.</exception>
	internal ScpTransfer(ISshChannel channel, bool upload, TimeSpan startTimeout, TimeProvider time)
	{
		ArgumentNullException.ThrowIfNull(channel);
		ArgumentNullException.ThrowIfNull(time);
		ArgumentOutOfRangeException.ThrowIfLessThanOrEqual(startTimeout, TimeSpan.Zero);

		_channel = channel;
		_verb = upload ? "upload" : "download";
		_startTimeout = startTimeout;
		_time = time;
	}

	/// <summary>Sends a file to the device.</summary>
	/// <param name="local">The content; its length minus its position is the size that is announced and sent.</param>
	/// <param name="size">The number of bytes to send.</param>
	/// <param name="mode">The permissions of the new file.</param>
	/// <param name="remotePath">The path of the file on the device, of which only the name is announced.</param>
	/// <param name="cancellationToken">A <see cref="CancellationToken"/> to observe while waiting for the task to complete.</param>
	/// <returns>A <see cref="Task{TResult}"/> that returns the number of bytes the device acknowledged.</returns>
	/// <exception cref="DeviceFileTransferException">The device refused the file or ended the channel early, the content is shorter or longer than <paramref name="size"/>, or the content could not be read.</exception>
	/// <remarks>
	/// <para>This method is asynchronous and supports cancellation via the <paramref name="cancellationToken"/> parameter.</para>
	/// </remarks>
	internal async Task<long> UploadAsync(Stream local, long size, UnixFileMode mode, string remotePath, CancellationToken cancellationToken)
	{
		Stream wire = _channel.Stream;

		// The server says it is ready with a first acknowledgement, before anything is sent.
		await ExpectAckAsync(early: true, cancellationToken).ConfigureAwait(false);

		await wire.WriteAsync(ScpWire.FormatFileHeader(mode, size, remotePath), cancellationToken).ConfigureAwait(false);
		await ExpectAckAsync(early: false, cancellationToken).ConfigureAwait(false);

		byte[] block = ArrayPool<byte>.Shared.Rent(BLOCK_SIZE);
		try
		{
			long sent = 0;
			while (sent < size)
			{
				int read = await ReadLocalAsync(local, block.AsMemory(0, (int)Math.Min(BLOCK_SIZE, size - sent)), cancellationToken).ConfigureAwait(false);
				if (read == 0)
				{
					throw Fail("The local content is shorter than it was announced.");
				}

				await wire.WriteAsync(block.AsMemory(0, read), cancellationToken).ConfigureAwait(false);
				sent += read;
			}

			// Content that grew since the size was taken would be cut off at the announced size; saying so is better than sending a file that is not the one the caller meant.
			if (await ReadLocalAsync(local, block.AsMemory(0, 1), cancellationToken).ConfigureAwait(false) > 0)
			{
				throw Fail("The local content is longer than it was announced.");
			}
		}
		finally
		{
			ArrayPool<byte>.Shared.Return(block, clearArray: true);
		}

		// The sender ends the file with a single zero byte; the acknowledgement after it is the sink saying the file is closed.
		await wire.WriteAsync(_okByte, cancellationToken).ConfigureAwait(false);
		await ExpectAckAsync(early: false, cancellationToken).ConfigureAwait(false);

		await _channel.CompleteWritingAsync(cancellationToken).ConfigureAwait(false);
		await WaitForEndAsync(cancellationToken).ConfigureAwait(false);
		return size;
	}

	/// <summary>Receives a file from the device.</summary>
	/// <param name="local">The stream the content is written to.</param>
	/// <param name="cancellationToken">A <see cref="CancellationToken"/> to observe while waiting for the task to complete.</param>
	/// <returns>A <see cref="Task{TResult}"/> that returns the number of bytes written to <paramref name="local"/>.</returns>
	/// <exception cref="DeviceFileTransferException">The device refused the file, announced something other than one file, ended the channel before the announced size arrived, or the content could not be written.</exception>
	/// <remarks>
	/// <para>This method is asynchronous and supports cancellation via the <paramref name="cancellationToken"/> parameter.</para>
	/// </remarks>
	internal async Task<long> DownloadAsync(Stream local, CancellationToken cancellationToken)
	{
		Stream wire = _channel.Stream;

		// The source waits for this first byte before it sends the header. A command that has ended already (no such program, a refusal before it read anything) cannot take it; what the command
		// said before it ended is read next, and is the better account of what happened.
		try
		{
			await wire.WriteAsync(_okByte, cancellationToken).ConfigureAwait(false);
		}
		catch (DeviceConnectionException ex)
		{
			_ = ex;
		}

		long size = await ReadFileHeaderAsync(cancellationToken).ConfigureAwait(false);
		await wire.WriteAsync(_okByte, cancellationToken).ConfigureAwait(false);

		byte[] block = ArrayPool<byte>.Shared.Rent(BLOCK_SIZE);
		try
		{
			long remaining = size;
			while (remaining > 0)
			{
				int read = await wire.ReadAsync(block.AsMemory(0, (int)Math.Min(BLOCK_SIZE, remaining)), cancellationToken).ConfigureAwait(false);
				if (read == 0)
				{
					throw Fail("The device ended the channel before the whole file arrived.");
				}

				await WriteLocalAsync(local, block.AsMemory(0, read), cancellationToken).ConfigureAwait(false);
				remaining -= read;
			}
		}
		finally
		{
			ArrayPool<byte>.Shared.Return(block, clearArray: true);
		}

		// The status byte after the data is the source saying whether it could read the whole file.
		await ExpectAckAsync(early: false, cancellationToken).ConfigureAwait(false);
		await wire.WriteAsync(_okByte, cancellationToken).ConfigureAwait(false);

		await ExpectNoMoreFilesAsync(cancellationToken).ConfigureAwait(false);
		return size;
	}

	private async Task<long> ReadFileHeaderAsync(CancellationToken cancellationToken)
	{
		bool answered = false;
		while (true)
		{
			// Only the first byte of the device is bounded by the start timeout: a time line that came first is an answer.
			int first = answered
				? await ReadByteAsync(cancellationToken).ConfigureAwait(false)
				: await ReadFirstByteAsync(cancellationToken).ConfigureAwait(false);
			answered = true;
			switch (first)
			{
				case -1:
					throw await EarlyEndAsync(cancellationToken).ConfigureAwait(false);
				case ScpWire.ACK_WARNING or ScpWire.ACK_FATAL:
					await SkipLineAsync(cancellationToken).ConfigureAwait(false);
					throw Fail("The device refused the transfer.");
				case 'C':
					byte[] line = await ReadLineAsync(cancellationToken).ConfigureAwait(false);
					return ScpWire.TryParseFileHeader(line, out long size) ? size : throw Fail("The device sent a file header that was not understood.");
				case 'T':
					// Times of the file; the client does not set them, but the device may send them whether or not they were asked for.
					if (!ScpWire.IsTimeLine(await ReadLineAsync(cancellationToken).ConfigureAwait(false)))
					{
						throw Fail("The device sent a time line that was not understood.");
					}

					await _channel.Stream.WriteAsync(_okByte, cancellationToken).ConfigureAwait(false);
					continue;
				case 'D' or 'E':
					throw Fail("The remote path is a directory.");
				default:
					throw Fail("The device did not answer in the SCP protocol.");
			}
		}
	}

	private async Task ExpectAckAsync(bool early, CancellationToken cancellationToken)
	{
		// The early acknowledgement is the first byte of the device: the start timeout bounds it.
		int ack = early
			? await ReadFirstByteAsync(cancellationToken).ConfigureAwait(false)
			: await ReadByteAsync(cancellationToken).ConfigureAwait(false);
		switch (ack)
		{
			case ScpWire.ACK_OK:
				return;
			case -1:
				throw early
					? await EarlyEndAsync(cancellationToken).ConfigureAwait(false)
					: Fail("The device ended the channel in the middle of the transfer.");
			case ScpWire.ACK_WARNING or ScpWire.ACK_FATAL:
				await SkipLineAsync(cancellationToken).ConfigureAwait(false);
				throw Fail("The device refused the transfer.");
			default:
				throw Fail("The device did not answer in the SCP protocol.");
		}
	}

	private async Task ExpectNoMoreFilesAsync(CancellationToken cancellationToken)
	{
		using CancellationTokenSource grace = new(EndGrace, _time);
		using CancellationTokenSource linked = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken, grace.Token);
		try
		{
			int next = await ReadByteAsync(linked.Token).ConfigureAwait(false);
			if (next is 'C' or 'D')
			{
				throw Fail("The remote path names more than one file.");
			}
		}
		catch (OperationCanceledException) when (!cancellationToken.IsCancellationRequested)
		{
			// The device keeps the channel open after the file: the file is complete, and the caller closes the channel.
		}
	}

	private async Task WaitForEndAsync(CancellationToken cancellationToken)
	{
		using CancellationTokenSource grace = new(EndGrace, _time);
		using CancellationTokenSource linked = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken, grace.Token);
		try
		{
			_ = await _channel.WaitForExitAsync(linked.Token).ConfigureAwait(false);
		}
		catch (OperationCanceledException) when (!cancellationToken.IsCancellationRequested)
		{
			// See ExpectNoMoreFilesAsync: the acknowledgement already said the file is closed.
		}
		catch (Exception ex) when (ex is DeviceConnectionException or ObjectDisposedException)
		{
			// The connection ended after the last acknowledgement: nothing is left to wait for.
			_ = ex;
		}
	}

	// A command that ends before it says anything did not start as a server: the exit status of a shell tells a missing program apart from a refusal.
	private async Task<DeviceFileTransferException> EarlyEndAsync(CancellationToken cancellationToken)
	{
		using CancellationTokenSource grace = new(EndGrace, _time);
		using CancellationTokenSource linked = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken, grace.Token);
		try
		{
			SshChannelExit exit = await _channel.WaitForExitAsync(linked.Token).ConfigureAwait(false);
			if (exit.ExitStatus is 126 or 127)
			{
				return Fail("The device has no SCP server.");
			}
		}
		catch (OperationCanceledException) when (!cancellationToken.IsCancellationRequested)
		{
			// No status in time: the general message below stands.
		}
		catch (Exception ex) when (ex is DeviceConnectionException or ObjectDisposedException)
		{
			_ = ex;
		}

		return Fail("The device ended the channel before the transfer started.");
	}

	// The first byte of the device, within the start timeout. The timeout and the token of the caller both end the wait; only the timeout becomes a failure, so a cancellation stays a cancellation.
	private async Task<int> ReadFirstByteAsync(CancellationToken cancellationToken)
	{
		using CancellationTokenSource start = new(_startTimeout, _time);
		using CancellationTokenSource linked = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken, start.Token);
		try
		{
			return await ReadByteAsync(linked.Token).ConfigureAwait(false);
		}
		catch (OperationCanceledException) when (start.IsCancellationRequested && !cancellationToken.IsCancellationRequested)
		{
			throw Fail("The transfer did not start in time.");
		}
	}

	private async Task<int> ReadByteAsync(CancellationToken cancellationToken)
	{
		int read = await _channel.Stream.ReadAsync(_one.AsMemory(0, 1), cancellationToken).ConfigureAwait(false);
		return read == 0 ? -1 : _one[0];
	}

	private async Task<byte[]> ReadLineAsync(CancellationToken cancellationToken)
	{
		List<byte> line = [];
		while (true)
		{
			int next = await ReadByteAsync(cancellationToken).ConfigureAwait(false);
			if (next == -1)
			{
				throw Fail("The device ended the channel in the middle of a line.");
			}

			if (next == '\n')
			{
				return [.. line];
			}

			if (line.Count >= ScpWire.MAX_LINE_LENGTH)
			{
				throw Fail("The device sent a line that is too long.");
			}

			line.Add((byte)next);
		}
	}

	// The text of a refusal is device text: it is read to the end of its line, so the next byte is in step, and dropped.
	private async Task SkipLineAsync(CancellationToken cancellationToken)
	{
		for (int count = 0; count < ScpWire.MAX_LINE_LENGTH; count++)
		{
			int next = await ReadByteAsync(cancellationToken).ConfigureAwait(false);
			if (next is -1 or '\n')
			{
				return;
			}
		}
	}

	private async Task<int> ReadLocalAsync(Stream local, Memory<byte> buffer, CancellationToken cancellationToken)
	{
		try
		{
			return await local.ReadAsync(buffer, cancellationToken).ConfigureAwait(false);
		}
		catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
		{
			// The message of the framework names the path.
			throw Fail("The local content could not be read.");
		}
	}

	private async Task WriteLocalAsync(Stream local, ReadOnlyMemory<byte> data, CancellationToken cancellationToken)
	{
		try
		{
			await local.WriteAsync(data, cancellationToken).ConfigureAwait(false);
		}
		catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
		{
			throw Fail("The local content could not be written.");
		}
	}

	private DeviceFileTransferException Fail(string reason) => new($"The SCP {_verb} failed. {reason}");
}
