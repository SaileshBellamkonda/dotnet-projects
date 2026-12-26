// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Diagnostics.CodeAnalysis;

using GoldBull.Ssh.Server.Separation.Protocol;
using GoldBull.Ssh.Server.Separation.Remote;

namespace GoldBull.Ssh.Server.Separation.Dispatch;

/// <summary>
/// The monitor's channel object of one stream: what a program writes goes to the network process as data, within the
/// credit that process gave, and what arrives is read within the window the monitor gave.
/// </summary>
/// <remarks>
/// <para>
/// The channel of the client is with the network process. <see cref="Closed"/> completes once that process says that the
/// channel is gone, or the connection ends; disposing this one only asks for it.
/// </para>
/// <para>
/// Specification: none (GoldBull design).
/// </para>
/// </remarks>
internal sealed class SshMonitorChannel : ISshChannel
{
	private readonly Func<SshMonitorMessage, ValueTask> _send;
	private readonly TaskCompletionSource _closed = new(TaskCreationOptions.RunContinuationsAsynchronously);
	private readonly SshMonitorReceiveWindow _input;
	private readonly bool _acknowledged;
	private readonly SshMonitorSendWindow _output = new(SshMonitorMaximum.WINDOW);
	[SuppressMessage("Usage", "CA2213:Disposable fields should be disposed", Justification = "A view of the channel, which holds nothing.")]
	private readonly DataStream _stream;
	[SuppressMessage("Usage", "CA2213:Disposable fields should be disposed", Justification = "A view of the channel, which holds nothing.")]
	private readonly DataStream _error;
	private int _completed;
	private int _disposed;

	/// <summary>Initializes a new instance of the <see cref="SshMonitorChannel"/> class.</summary>
	/// <param name="id">The identifier the monitor issued, by which the messages name the stream.</param>
	/// <param name="channelType">The type of the client's channel.</param>
	/// <param name="connection">The connection as the monitor knows it.</param>
	/// <param name="send">What sends a message to the network process; it throws once the connection ends.</param>
	/// <param name="acknowledged">
	/// Whether a write waits until the network process has passed the bytes on, so that what counts as sent has been.
	/// </param>
	public SshMonitorChannel(uint id, string channelType, ISshConnection connection, Func<SshMonitorMessage, ValueTask> send, bool acknowledged = false)
	{
		_acknowledged = acknowledged;
		_input = new(SshMonitorMaximum.WINDOW, acknowledged);
		Id = id;
		ChannelType = channelType;
		Connection = connection;
		_send = send;
		_stream = new DataStream(this, SshMonitorDataKind.Output);
		_error = new DataStream(this, SshMonitorDataKind.Error);
	}

	/// <summary>Gets the identifier of the stream.</summary>
	public uint Id { get; }

	/// <inheritdoc/>
	public ISshConnection Connection { get; }

	/// <inheritdoc/>
	public string ChannelType { get; }

	/// <inheritdoc/>
	public ReadOnlyMemory<byte> PeerData => default;

	/// <inheritdoc/>
	public Task Closed => _closed.Task;

	/// <inheritdoc/>
	public Stream Stream => _stream;

	/// <inheritdoc/>
	public Stream GetExtendedDataStream(uint dataType) =>
		dataType == SshExtendedDataTypes.STANDARD_ERROR ? _error : Stream.Null;

	/// <inheritdoc/>
	/// <remarks>
	/// Only how a program ended is told the network process, which sends it on; it sends no other request for the monitor.
	/// </remarks>
	public async ValueTask<bool> SendRequestAsync(SshRequest request, CancellationToken cancellationToken = default)
	{
		if (request.Name is not (SshSessionRequestNames.EXIT_STATUS or SshSessionRequestNames.EXIT_SIGNAL) || _closed.Task.IsCompleted)
		{
			return false;
		}

		SshSessionExit ended = SshSessionRequests.ParseExit(request);
		await TrySendAsync(SshMonitorDispatcher.Exit(Id, ended)).ConfigureAwait(false);

		return true;
	}

	/// <summary>Takes data of the client, which the channel owns from now on.</summary>
	/// <returns><see langword="false"/> when it is more than the window has room for, or follows the end of the data.</returns>
	public bool Deliver(byte[] data) => _input.Add(data);

	/// <summary>Takes back credit for what was sent.</summary>
	/// <returns><see langword="false"/> when the other end gives more than was sent, or nothing.</returns>
	public bool Grant(uint bytes) => _output.Grant(bytes);

	/// <summary>Records that the client sends no more.</summary>
	public void CompleteInput() => _input.Complete();

	/// <summary>Records that the network process serves the connection no longer.</summary>
	/// <remarks>
	/// A stream whose session can outlive the connection gets no end of file from that: the client has not ended its input.
	/// </remarks>
	public void Abandon()
	{
		if (_acknowledged)
		{
			_input.Break();
		}

		CloseByPeer();
	}

	/// <summary>Records that the client's channel is gone; what arrived can still be read.</summary>
	public void CloseByPeer()
	{
		_input.Complete();
		_output.Close();
		_ = _closed.TrySetResult();
	}

	/// <summary>Ends the stream as idle: tells the network process and no longer waits for its word.</summary>
	/// <returns>A <see cref="ValueTask"/> that completes once the process was told.</returns>
	public async ValueTask ExpireAsync()
	{
		if (_closed.Task.IsCompleted)
		{
			return;
		}

		// First, so that what runs on the stream ends even where the process reads nothing.
		CloseByPeer();
		await TrySendAsync(new SshMonitorClose { StreamId = Id, Mode = SshMonitorCloseMode.Close }).ConfigureAwait(false);
	}

	/// <inheritdoc/>
	public async ValueTask CompleteWritesAsync(CancellationToken cancellationToken = default)
	{
		if (_closed.Task.IsCompleted || Volatile.Read(ref _disposed) != 0 || Interlocked.Exchange(ref _completed, 1) != 0)
		{
			return;
		}

		_output.Close();
		await TrySendAsync(new SshMonitorClose { StreamId = Id, Mode = SshMonitorCloseMode.CompleteWrites }).ConfigureAwait(false);
	}

	/// <inheritdoc/>
	public async ValueTask DisposeAsync()
	{
		if (Interlocked.Exchange(ref _disposed, 1) != 0)
		{
			return;
		}

		_output.Close();

		if (!_closed.Task.IsCompleted)
		{
			await TrySendAsync(new SshMonitorClose { StreamId = Id, Mode = SshMonitorCloseMode.Close }).ConfigureAwait(false);
		}

		_input.Dispose();
	}

	// A close that cannot be sent is one of a connection that is ending.
	private async ValueTask TrySendAsync(SshMonitorMessage message)
	{
		try
		{
			await _send(message).ConfigureAwait(false);
		}
		catch (Exception exception) when (exception is IOException or OperationCanceledException or ObjectDisposedException)
		{
			// Nothing is left to close.
		}
	}

	private async ValueTask<int> ReadAsync(Memory<byte> buffer, CancellationToken cancellationToken)
	{
		int read = await _input.ReadAsync(buffer, cancellationToken).ConfigureAwait(false);

		if (read > 0 && _input.TakeCredit() is uint credit and > 0 && !_closed.Task.IsCompleted)
		{
			await TrySendAsync(new SshMonitorCredit { StreamId = Id, Bytes = credit }).ConfigureAwait(false);
		}

		return read;
	}

	private async ValueTask WriteAsync(SshMonitorDataKind kind, ReadOnlyMemory<byte> data, CancellationToken cancellationToken)
	{
		while (!data.IsEmpty)
		{
			// The token stops the wait for credit only: a message is never cut short.
			int wanted = _acknowledged ? Math.Min(data.Length, SshMonitorMaximum.ACKNOWLEDGED) : data.Length;
			int taken = await _output.TakeAsync(wanted, cancellationToken).ConfigureAwait(false);

			try
			{
				await _send(new SshMonitorData { StreamId = Id, Kind = kind, Data = data[..taken].ToArray() }).ConfigureAwait(false);
			}
			catch (Exception exception) when (exception is OperationCanceledException or ObjectDisposedException)
			{
				throw new IOException("The stream is closed.", exception);
			}

			if (_acknowledged)
			{
				await _output.WaitAllGrantedAsync(cancellationToken).ConfigureAwait(false);
			}

			data = data[taken..];
		}
	}

	/// <summary>One kind of the data of the stream.</summary>
	private sealed class DataStream(SshMonitorChannel channel, SshMonitorDataKind kind) : Stream
	{
		public override bool CanRead => kind == SshMonitorDataKind.Output;

		public override bool CanWrite => true;

		public override bool CanSeek => false;

		public override long Length => throw new NotSupportedException();

		public override long Position
		{
			get => throw new NotSupportedException();
			set => throw new NotSupportedException();
		}

		public override ValueTask<int> ReadAsync(Memory<byte> buffer, CancellationToken cancellationToken = default) =>
			// The client sends nothing but its data.
			kind == SshMonitorDataKind.Output ? channel.ReadAsync(buffer, cancellationToken) : ValueTask.FromResult(0);

		public override Task<int> ReadAsync(byte[] buffer, int offset, int count, CancellationToken cancellationToken) =>
			ReadAsync(buffer.AsMemory(offset, count), cancellationToken).AsTask();

		[SuppressMessage("Reliability", "CA2012:Use ValueTasks correctly", Justification = "Turned into a task at once.")]
		public override int Read(byte[] buffer, int offset, int count) =>
			ReadAsync(buffer, offset, count, CancellationToken.None).GetAwaiter().GetResult();

		public override ValueTask WriteAsync(ReadOnlyMemory<byte> buffer, CancellationToken cancellationToken = default) =>
			channel.WriteAsync(kind, buffer, cancellationToken);

		public override Task WriteAsync(byte[] buffer, int offset, int count, CancellationToken cancellationToken) =>
			WriteAsync(buffer.AsMemory(offset, count), cancellationToken).AsTask();

		public override void Write(byte[] buffer, int offset, int count) =>
			WriteAsync(buffer, offset, count, CancellationToken.None).GetAwaiter().GetResult();

		public override void Flush()
		{
			// Each write is sent as it is made.
		}

		public override Task FlushAsync(CancellationToken cancellationToken) => Task.CompletedTask;

		public override long Seek(long offset, SeekOrigin origin) => throw new NotSupportedException();

		public override void SetLength(long value) => throw new NotSupportedException();
	}
}
