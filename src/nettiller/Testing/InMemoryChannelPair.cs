// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Diagnostics.CodeAnalysis;
using System.Runtime.InteropServices;

#pragma warning disable GBNP0005 // The neutral channel contract is experimental; this package implements it in memory.

namespace GoldBull.NetTiller.Testing;

/// <summary>
/// Two linked ends of one channel in memory: <see cref="Channel"/> for the code under test and the server streams for the loopback server of a test.
/// </summary>
/// <remarks>
/// <para>
/// What one end writes the other reads, in order, after the latency. The writes never wait for the reader. No network is used.
/// </para>
/// </remarks>
[Experimental("GBNP0005", Message = "The neutral channel contract is experimental: it has no consumer yet and may change in a minor release.")]
public sealed class InMemoryChannelPair : IAsyncDisposable
{
	private readonly TaskCompletionSource<DeviceChannelExit> _exit = new(TaskCreationOptions.RunContinuationsAsynchronously);

	private readonly Lock _gate = new();

	private readonly ChannelPipe _toServer;

	private readonly ChannelPipe _toClient;

	private readonly ChannelPipe? _toClientError;

	private readonly ChannelFaultPlan _faults;

	private readonly List<byte> _tail = [];

	private readonly int? _maxBufferedBytes;

	private readonly Action<int>? _sent;

	private readonly Action? _closed;

	private int _message = 1;

	private int _offset;

	private bool _clientClosed;

	/// <summary>Initializes a new instance of the <see cref="InMemoryChannelPair"/> class.</summary>
	/// <param name="kind">The kind of the channel; only a command channel has an error stream and an exit status.</param>
	/// <param name="maxBufferedBytes">The unread bytes a stream of the client may hold before the channel is closed, or <see langword="null"/> for no limit.</param>
	/// <param name="clock">The clock of the latency and the delays, or <see langword="null"/> for the system clock.</param>
	/// <param name="latency">How long each written part takes to arrive.</param>
	/// <param name="faults">The faults of what the server writes, or <see langword="null"/> for none.</param>
	/// <exception cref="ArgumentOutOfRangeException">Thrown when <paramref name="maxBufferedBytes"/> is not positive or <paramref name="latency"/> is negative.</exception>
	public InMemoryChannelPair(
		DeviceChannelKind kind = DeviceChannelKind.Command,
		int? maxBufferedBytes = null,
		TimeProvider? clock = null,
		TimeSpan latency = default,
		ChannelFaultPlan? faults = null)
		: this(kind, maxBufferedBytes, clock, latency, faults, sent: null, closed: null)
	{
	}

	[SuppressMessage("Reliability", "CA2000:Dispose objects before losing scope", Justification = "The streams hold nothing to release; the pipes they read and write belong to the pair.")]
	internal InMemoryChannelPair(
		DeviceChannelKind kind,
		int? maxBufferedBytes,
		TimeProvider? clock,
		TimeSpan latency,
		ChannelFaultPlan? faults,
		Action<int>? sent,
		Action? closed)
	{
		if (maxBufferedBytes is { } limit)
		{
			ArgumentOutOfRangeException.ThrowIfNegativeOrZero(limit, nameof(maxBufferedBytes));
		}

		ArgumentOutOfRangeException.ThrowIfLessThan(latency, TimeSpan.Zero);

		TimeProvider time = clock ?? TimeProvider.System;
		_maxBufferedBytes = maxBufferedBytes;
		_faults = faults ?? ChannelFaultPlan.Empty;
		_sent = sent;
		_closed = closed;
		_toServer = new ChannelPipe(time, latency, LoseConnection);
		_toClient = new ChannelPipe(time, latency, LoseConnection);
		_toClientError = kind == DeviceChannelKind.Command ? new ChannelPipe(time, latency, LoseConnection) : null;

		bool IsClosed() => Volatile.Read(ref _clientClosed);
		ChannelStream client = new(_toClient, SendToServer, close: null, IsClosed);
		ChannelStream? clientError = _toClientError is null ? null : new(_toClientError, output: null, close: null, IsClosed);
		Channel = new InMemoryChannel(this, kind, client, clientError);
		ServerStream = new ChannelStream(_toServer, SendToClient, CompleteServerWriting, isClosed: null);
		ServerErrorStream = _toClientError is null ? null : new ChannelStream(input: null, data => Deliver(_toClientError, data, TimeSpan.Zero), close: null, isClosed: null);
	}

	/// <summary>Gets the end of the channel that the code under test uses.</summary>
	/// <value>The channel.</value>
	public IDeviceChannel Channel { get; }

	/// <summary>Gets the stream of the server: it reads what the client wrote and writes what the client reads.</summary>
	/// <value>A duplex stream. Disposing it completes the writing of the server.</value>
	public Stream ServerStream { get; }

	/// <summary>Gets the stream that the server writes the error output of a command to.</summary>
	/// <value>A writable stream for a command channel; <see langword="null"/> for the other kinds.</value>
	public Stream? ServerErrorStream { get; }

	internal Task<DeviceChannelExit> ExitTask => _exit.Task;

	/// <summary>Ends everything the server writes. The client reads what is left and then the end, and can still write.</summary>
	public void CompleteServerWriting()
	{
		_toClient.Complete();
		_toClientError?.Complete();
		_ = _exit.TrySetResult(default);
	}

	/// <summary>Ends a command with a status or a signal, and ends everything the server writes.</summary>
	/// <param name="status">The exit status, or <see langword="null"/>.</param>
	/// <param name="signal">The name of the signal, or <see langword="null"/>.</param>
	/// <exception cref="InvalidOperationException">Thrown when the channel is not a command channel.</exception>
	public void Exit(int? status, string? signal = null)
	{
		if (Channel.Kind != DeviceChannelKind.Command)
		{
			throw new InvalidOperationException("Only a command channel reports an exit status.");
		}

		_ = _exit.TrySetResult(new DeviceChannelExit(status, signal));
		CompleteServerWriting();
	}

	/// <summary>Loses the connection: unread data is dropped, and pending and later calls of both ends fail with a <see cref="DeviceConnectionException"/>.</summary>
	public void LoseConnection()
	{
		_toServer.Sever();
		_toClient.Sever();
		_toClientError?.Sever();
		FailExit();
	}

	/// <summary>Disposes the client end and ends what the server writes.</summary>
	/// <returns>A task that has completed.</returns>
	public ValueTask DisposeAsync()
	{
		CloseClient();
		return ValueTask.CompletedTask;
	}

	internal void CompleteClientWriting() => _toServer.Complete();

	internal void CloseClient()
	{
		lock (_gate)
		{
			if (_clientClosed)
			{
				return;
			}

			Volatile.Write(ref _clientClosed, true);
		}

		_toServer.Complete();
		_toClient.Sever();
		_toClientError?.Sever();
		_ = _exit.TrySetResult(default);
		_closed?.Invoke();
	}

	private void SendToServer(byte[] data)
	{
		_ = _toServer.Write(data, TimeSpan.Zero);
		_sent?.Invoke(data.Length);
	}

	private void Deliver(ChannelPipe pipe, byte[] data, TimeSpan delay)
	{
		if (pipe.Write(data, delay) > _maxBufferedBytes)
		{
			pipe.Fail(static () => new DeviceOutputLimitExceededException("The channel received more unread data than its limit."));
			_toServer.Sever();
			_toClient.Sever();
			_toClientError?.Sever();
			FailExit();
		}
	}

	// Splits what the server writes into messages and applies the faults of each.
	private void SendToClient(byte[] data)
	{
		lock (_gate)
		{
			List<byte> part = [];
			byte[] delimiter = _faults.Delimiter;

			for (int i = 0; i < data.Length; i++)
			{
				int? closeAt = _faults.Find(ChannelFaultPlan.FaultKind.CloseMid, _message)?.Bytes;
				if (_offset >= closeAt)
				{
					Send(part);
					_toClient.CompleteWithLoss();
					return;
				}

				bool ends = delimiter.Length == 0 ? i == data.Length - 1 : EndsWithDelimiter(data[i], delimiter);
				bool corrupt = (delimiter.Length == 0 ? _offset == 0 : ends) && _faults.Find(ChannelFaultPlan.FaultKind.Corrupt, _message) is not null;
				bool kept = _faults.Find(ChannelFaultPlan.FaultKind.Drop, _message) is null
					&& !(_offset >= _faults.Find(ChannelFaultPlan.FaultKind.Truncate, _message)?.Bytes);
				if (kept)
				{
					part.Add(corrupt ? (byte)(data[i] ^ 0xFF) : data[i]);
				}

				_offset++;
				if (ends)
				{
					Send(part);
					if (closeAt is not null)
					{
						_toClient.CompleteWithLoss();
						return;
					}

					_message++;
					_offset = 0;
					_tail.Clear();
				}
			}

			Send(part);
		}
	}

	private bool EndsWithDelimiter(byte next, byte[] delimiter)
	{
		_tail.Add(next);
		if (_tail.Count > delimiter.Length)
		{
			_tail.RemoveAt(0);
		}

		return _tail.Count == delimiter.Length && CollectionsMarshal.AsSpan(_tail).SequenceEqual(delimiter);
	}

	// Sends the collected bytes of the current message and empties the list.
	private void Send(List<byte> part)
	{
		if (part.Count > 0)
		{
			Deliver(_toClient, [.. part], _faults.Find(ChannelFaultPlan.FaultKind.Delay, _message)?.Time ?? TimeSpan.Zero);
			part.Clear();
		}
	}

	private void FailExit()
	{
		if (_exit.TrySetException(ChannelPipe.Lost()))
		{
			// Observed here: nobody has to wait for the exit of a lost channel.
			_ = _exit.Task.Exception;
		}
	}
}
