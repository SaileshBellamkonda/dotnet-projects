// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Security.Cryptography;
using System.Threading.Channels;

using GoldBull.Ssh.Server.Separation.Protocol;

namespace GoldBull.Ssh.Server.Separation.Remote;

/// <summary>The network process's end of one stream the monitor issued: a session or a forwarded connection.</summary>
/// <remarks>
/// <para>
/// Credit goes back for what was taken, and no more is sent than the monitor granted. What the monitor sends is bounded by
/// the credit it is given, and the monitor is trusted to keep to it.
/// </para>
/// <para>
/// Specification: none (GoldBull design).
/// </para>
/// </remarks>
/// <param name="id">The identifier the monitor issued.</param>
/// <param name="post">What sends a message to the monitor.</param>
/// <param name="acknowledged">Whether a write waits for the other end, and credit is given only for what was passed on.</param>
internal sealed class SshRemoteStream(uint id, Func<SshMonitorMessage, CancellationToken, ValueTask> post, bool acknowledged = false)
{
	private readonly Channel<(SshMonitorDataKind Kind, byte[] Data)> _received = Channel.CreateUnbounded<(SshMonitorDataKind, byte[])>();
	private readonly SshMonitorSendWindow _output = new(SshMonitorMaximum.WINDOW);
	private (SshMonitorDataKind Kind, byte[] Data) _current = (SshMonitorDataKind.Output, []);
	private int _offset;
	private int _consumed;
	private int _completed;
	private int _closed;
	private readonly TaskCompletionSource _ended = new(TaskCreationOptions.RunContinuationsAsynchronously);

	/// <summary>Gets the identifier the monitor issued.</summary>
	public uint Id => id;

	/// <summary>Gets a task that completes once the monitor sends no more and takes no more.</summary>
	public Task Ended => _ended.Task;

	/// <summary>Takes data of the monitor.</summary>
	/// <param name="data">The message, whose bytes this owns from here on.</param>
	public void Deliver(SshMonitorData data)
	{
		if (!_received.Writer.TryWrite((data.Kind, data.Data)))
		{
			data.Erase();
		}
	}

	/// <summary>Takes no more data; what arrived can still be read.</summary>
	public void CompleteInput() => _ = _received.Writer.TryComplete();

	/// <summary>Takes credit of the monitor.</summary>
	/// <param name="bytes">The bytes that may be sent again.</param>
	public void Grant(uint bytes) => _ = _output.Grant(bytes);

	/// <summary>Ends both directions, as the monitor said the stream is gone.</summary>
	public void EndByMonitor()
	{
		_ = _ended.TrySetResult();
		CompleteInput();
		_output.Close();
	}

	/// <summary>Reads what the monitor sent. One reader at a time.</summary>
	/// <param name="buffer">Where it goes.</param>
	/// <param name="cancellationToken">A <see cref="CancellationToken"/> to observe while waiting for the task to complete.</param>
	/// <returns>A <see cref="ValueTask{TResult}"/> that returns how much was read and of which kind; nothing at the end.</returns>
	public async ValueTask<(int Count, SshMonitorDataKind Kind)> ReadAsync(Memory<byte> buffer, CancellationToken cancellationToken = default)
	{
		while (_offset >= _current.Data.Length)
		{
			if (!await _received.Reader.WaitToReadAsync(cancellationToken).ConfigureAwait(false))
			{
				return (0, SshMonitorDataKind.Output);
			}

			if (_received.Reader.TryRead(out (SshMonitorDataKind Kind, byte[] Data) next))
			{
				CryptographicOperations.ZeroMemory(_current.Data);
				_current = next;
				_offset = 0;
			}
		}

		int count = Math.Min(buffer.Length, _current.Data.Length - _offset);
		_current.Data.AsSpan(_offset, count).CopyTo(buffer.Span);
		SshMonitorDataKind kind = _current.Kind;
		_offset += count;
		_consumed += count;

		if (!acknowledged && _consumed >= SshMonitorMaximum.WINDOW / 2 && Volatile.Read(ref _closed) == 0)
		{
			uint credit = (uint)_consumed;
			_consumed = 0;
			await post(new SshMonitorCredit { StreamId = id, Bytes = credit }, cancellationToken).ConfigureAwait(false);
		}

		return (count, kind);
	}

	/// <summary>Tells the monitor that bytes it sent were passed on, for a stream that is acknowledged.</summary>
	/// <param name="count">How many.</param>
	/// <param name="cancellationToken">A <see cref="CancellationToken"/> to observe while waiting for the task to complete.</param>
	/// <returns>A <see cref="ValueTask"/> that completes once the message is sent.</returns>
	public ValueTask AcknowledgeAsync(int count, CancellationToken cancellationToken = default) =>
		Volatile.Read(ref _closed) != 0 ? ValueTask.CompletedTask : post(new SshMonitorCredit { StreamId = id, Bytes = (uint)count }, cancellationToken);

	/// <summary>Sends data of the client as far as the credit goes, waiting for more.</summary>
	/// <param name="data">The data.</param>
	/// <param name="cancellationToken">A <see cref="CancellationToken"/> to observe while waiting for the task to complete.</param>
	/// <returns>A <see cref="ValueTask"/> that completes once all of it is sent.</returns>
	/// <exception cref="IOException">Thrown when the stream is closed.</exception>
	public async ValueTask WriteAsync(ReadOnlyMemory<byte> data, CancellationToken cancellationToken = default)
	{
		while (!data.IsEmpty)
		{
			int taken = await _output.TakeAsync(data.Length, cancellationToken).ConfigureAwait(false);
			SshMonitorData message = new() { StreamId = id, Data = data[..taken].ToArray() };

			try
			{
				await post(message, cancellationToken).ConfigureAwait(false);
			}
			finally
			{
				message.Erase();
			}

			if (acknowledged)
			{
				await _output.WaitAllGrantedAsync(cancellationToken).ConfigureAwait(false);
			}

			data = data[taken..];
		}
	}

	/// <summary>Says that the client sends no more; once, and not after the stream is closed.</summary>
	/// <param name="cancellationToken">A <see cref="CancellationToken"/> to observe while waiting for the task to complete.</param>
	/// <returns>A <see cref="ValueTask"/> that completes once it is said.</returns>
	public async ValueTask CompleteWritesAsync(CancellationToken cancellationToken = default)
	{
		if (Volatile.Read(ref _closed) != 0 || Interlocked.Exchange(ref _completed, 1) != 0)
		{
			return;
		}

		await post(new SshMonitorClose { StreamId = id, Mode = SshMonitorCloseMode.CompleteWrites }, cancellationToken).ConfigureAwait(false);
	}

	/// <summary>Frees the stream in the monitor, also one the monitor closed; once.</summary>
	/// <returns>A <see cref="ValueTask"/> that completes once it is said, or the channel to the monitor has ended.</returns>
	public async ValueTask CloseAsync()
	{
		if (Interlocked.Exchange(ref _closed, 1) != 0)
		{
			return;
		}

		EndByMonitor();

		try
		{
			await post(new SshMonitorClose { StreamId = id, Mode = SshMonitorCloseMode.Close }, CancellationToken.None).ConfigureAwait(false);
		}
		catch (Exception exception) when (exception is IOException or ObjectDisposedException)
		{
			// Nothing is left to close.
		}
	}
}
