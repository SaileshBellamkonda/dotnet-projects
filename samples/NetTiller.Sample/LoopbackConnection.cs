// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Threading.Channels;

namespace GoldBull.NetTiller.Sample;

/// <summary>
/// One connection between the sample transport and a <see cref="LoopbackDevice"/>: two in-memory queues that stand where the two directions of a socket stand, and the device's side of the line.
/// </summary>
/// <remarks>
/// <para>
/// <b>Client to device.</b> The queue is bounded by <see cref="LoopbackDevice.WINDOW_WRITES"/> unread writes, so a device that stops reading (<see cref="StopReading"/>) makes the writes of the transport wait, the way the
/// window of a TCP connection does. The transport observes the end of the connection by the failure of that wait and by <see cref="Closed"/>.
/// </para>
/// <para>
/// <b>Device to client.</b> The queue is unbounded and is drained by the receive loop of the transport, which pushes every chunk into its <see cref="TransportInbox"/>; that inbox is where the bound on the
/// output the transport holds is enforced. Ending the queue (<see cref="Close"/>, <see cref="Drop"/>) ends the receive loop after the data queued before it.
/// </para>
/// <para>
/// <b>The device side.</b> One task takes what the transport wrote, records it on the device and, for a device with a shell, answers each complete line. It is not stopped by <see cref="Dispose"/>: it finishes
/// what the transport wrote before it let go, then ends.
/// </para>
/// </remarks>
[SuppressMessage("Usage", "CA2213:Disposable fields should be disposed",
	Justification = "The cancellation source is never disposed: the tokens it hands out are read by loops that outlive the release, and a token of a disposed source throws when it is read.")]
internal sealed class LoopbackConnection : IDisposable
{
	private readonly LoopbackDevice _device;

	private readonly Encoding _encoding;

	private readonly Channel<byte[]> _toClient = Channel.CreateUnbounded<byte[]>(new UnboundedChannelOptions { SingleReader = true });

	private readonly Channel<byte[]> _toDevice = Channel.CreateBounded<byte[]>(new BoundedChannelOptions(LoopbackDevice.WINDOW_WRITES) { FullMode = BoundedChannelFullMode.Wait, SingleReader = true });

	private readonly CancellationTokenSource _closing = new();

	private readonly StringBuilder _line = new();

	private TaskCompletionSource? _pause;

	private int _released;

	/// <summary>Initializes a new instance of the <see cref="LoopbackConnection"/> class and starts the device side.</summary>
	/// <param name="device">The device the connection belongs to.</param>
	/// <param name="encoding">The encoding of the request, which the device speaks.</param>
	internal LoopbackConnection(LoopbackDevice device, Encoding encoding)
	{
		_device = device;
		_encoding = encoding;
		_ = Task.Run(PumpAsync, CancellationToken.None);
	}

	/// <summary>Gets a token that is canceled when the client side lets go of the connection.</summary>
	/// <value>The token; it frees every wait that is blocked on the connection.</value>
	internal CancellationToken Closed => _closing.Token;

	/// <summary>Gets the reader of what the device sent.</summary>
	/// <value>The reader of the queue from the device; it completes after the data queued before the device ended the connection.</value>
	internal ChannelReader<byte[]> Incoming => _toClient.Reader;

	/// <summary>Writes bytes to the device, waiting while the device holds the whole window unread.</summary>
	/// <param name="bytes">The bytes of one write; they are delivered as one chunk.</param>
	/// <param name="cancellationToken">A <see cref="CancellationToken"/> to observe while waiting for the task to complete.</param>
	/// <returns>A <see cref="ValueTask"/> that completes when the device has room for the write.</returns>
	/// <exception cref="ChannelClosedException">The client side already let go of the connection.</exception>
	internal ValueTask WriteAsync(byte[] bytes, CancellationToken cancellationToken) => _toDevice.Writer.WriteAsync(bytes, cancellationToken);

	/// <summary>Sends bytes to the client as one chunk.</summary>
	/// <param name="bytes">The bytes.</param>
	/// <returns><see langword="true"/> when the chunk was queued; <see langword="false"/> when the connection has ended and the bytes were dropped, as a closed socket drops them.</returns>
	internal bool Send(byte[] bytes) => bytes.Length == 0 || _toClient.Writer.TryWrite(bytes);

	/// <summary>Sends text to the client as one chunk, encoded like the writes of the transport.</summary>
	/// <param name="text">The text.</param>
	/// <returns><see langword="true"/> when the chunk was queued; <see langword="false"/> when the connection has ended.</returns>
	internal bool Send(string text) => Send(_encoding.GetBytes(text));

	/// <summary>Ends the connection the way a device does when the user logs out: the client reads what was sent before, then the end.</summary>
	internal void Close() => _ = _toClient.Writer.TryComplete();

	/// <summary>Ends the connection the way a crashed device or a dropped network does: the end arrives as a failure of the read.</summary>
	/// <remarks>Data that was queued before the drop can still be read, as it can from a socket that was reset after the data arrived.</remarks>
	internal void Drop() => _ = _toClient.Writer.TryComplete(new IOException("The connection was reset by the device."));

	/// <summary>Makes the device stop taking what the transport writes, so that the window fills.</summary>
	internal void StopReading() => _ = Interlocked.CompareExchange(ref _pause, new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously), null);

	/// <summary>Lets the client side go of the connection: frees every blocked wait, ends both queues and tells the device that the connection is no longer open.</summary>
	/// <remarks>Idempotent and never blocks. What the transport wrote before is still answered by the device side.</remarks>
	public void Dispose()
	{
		if (Interlocked.Exchange(ref _released, 1) != 0)
		{
			return;
		}

		_closing.Cancel();
		_ = _toDevice.Writer.TryComplete();
		_ = _toClient.Writer.TryComplete();
		Interlocked.Exchange(ref _pause, null)?.TrySetResult();
		_device.Released();
	}

	[SuppressMessage("Design", "CA1031:Do not catch general exception types",
		Justification = "The device side of an in-memory line has nothing to report to: a failure of the script ends the pump, and the transport sees a device that went quiet.")]
	private async Task PumpAsync()
	{
		try
		{
			while (await _toDevice.Reader.WaitToReadAsync().ConfigureAwait(false))
			{
				if (Volatile.Read(ref _pause) is { } paused)
				{
					await paused.Task.ConfigureAwait(false);
				}

				if (_toDevice.Reader.TryRead(out byte[]? chunk))
				{
					Receive(_encoding.GetString(chunk));
				}
			}
		}
		catch (Exception ex) when (ex is not OutOfMemoryException)
		{
			_ = ex;
		}
	}

	private void Receive(string text)
	{
		_device.Record(text);
		if (_device.Prompt is null)
		{
			return;
		}

		_ = _line.Append(text);
		string pending = _line.ToString();
		int start = 0;
		for (int end = pending.IndexOf('\n', start); end >= 0; end = pending.IndexOf('\n', start))
		{
			Answer(pending[start..end].TrimEnd('\r'));
			start = end + 1;
		}

		_ = _line.Remove(0, start);
	}

	// Echoes the line like a terminal does, prints the scripted output or a refusal, and prints the prompt; "exit" logs the user out and ends the connection.
	private void Answer(string command)
	{
		_device.RecordCommand(command);
		StringBuilder reply = new StringBuilder(command).Append("\r\n");

		if (string.Equals(command, LoopbackDevice.LOGOUT_COMMAND, StringComparison.Ordinal))
		{
			_ = Send(reply.Append("logout\r\n").ToString());
			Close();
			return;
		}

		if (_device.TryGetResponse(command, out string? output))
		{
			_ = reply.Append(output);
		}
		else if (command.Length > 0)
		{
			_ = reply.Append(LoopbackDevice.UNKNOWN_COMMAND_OUTPUT).Append("\r\n");
		}

		_ = Send(reply.Append(_device.Prompt).ToString());
	}
}
