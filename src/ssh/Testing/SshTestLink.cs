// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Diagnostics.CodeAnalysis;
using System.Net;

namespace GoldBull.Ssh.Testing;

/// <summary>An in-memory connection: a client end and a server end that no socket is behind.</summary>
/// <remarks>
/// <para>
/// Each direction is an ordered and complete byte stream, unless the test says otherwise. A writer waits while the other
/// end has about a mebibyte unread. A lost connection fails reads and writes with <see cref="SshDisconnectedException"/>.
/// Closing one end ends its stream to the other. The streams have asynchronous reads and writes only.
/// </para>
/// <para>
/// Specification: none (GoldBull design).
/// </para>
/// </remarks>
public sealed class SshTestLink : IAsyncDisposable
{
	private const int CAPACITY = 1024 * 1024;

	private readonly Lock _gate = new();
	private readonly List<SshTestDelivery> _deliveries = [];
	private readonly TimeProvider _time;
	private readonly int? _fragmentSize;
	private readonly TimeSpan _delay;
	private readonly long? _cutAfter;
	private readonly Pipe _toServer;
	private readonly Pipe _toClient;
	private TaskCompletionSource _changed = NewSignal();
	private bool _cut;
	private bool _disposed;

	/// <summary>Initializes a new instance of the <see cref="SshTestLink"/> class.</summary>
	/// <param name="options">How the connection treats the bytes; <see langword="null"/> for the defaults.</param>
	/// <exception cref="ArgumentOutOfRangeException">
	/// Thrown when the fragment size is not positive, or the delay or the place of the cut is negative.
	/// </exception>
	public SshTestLink(SshTestLinkOptions? options = null)
		: this(options, target: null)
	{
	}

	internal SshTestLink(SshTestLinkOptions? options, EndPoint? target)
	{
		options ??= new SshTestLinkOptions();
		ArgumentOutOfRangeException.ThrowIfLessThan(options.FragmentSize ?? 1, 1, nameof(options));
		ArgumentOutOfRangeException.ThrowIfLessThan(options.Delay, TimeSpan.Zero, nameof(options));
		ArgumentOutOfRangeException.ThrowIfNegative(options.CutClientToServerAfter ?? 0, nameof(options));
		ArgumentNullException.ThrowIfNull(options.TimeProvider, nameof(options));

		_time = options.TimeProvider;
		_fragmentSize = options.FragmentSize;
		_delay = options.Delay;
		_cutAfter = options.CutClientToServerAfter;

		// Each direction draws on its own, so that how the two are interleaved changes nothing.
		_toServer = new Pipe(SshTestDirection.ClientToServer, Seeded(options.Seed));
		_toClient = new Pipe(SshTestDirection.ServerToClient, Seeded(options.Seed is int seed ? ~seed : null));
		Client = new SshTestCarrier(this, _toClient, _toServer, target);
		Server = new SshTestCarrier(this, _toServer, _toClient, remote: null);
		_cut = _cutAfter == 0;
	}

	/// <summary>Gets the client's end.</summary>
	/// <value>The carrier a client transport runs over.</value>
	public ISshCarrier Client { get; }

	/// <summary>Gets the server's end.</summary>
	/// <value>The carrier a server transport runs over.</value>
	public ISshCarrier Server { get; }

	/// <summary>Gets what was delivered so far.</summary>
	/// <value>A copy of the pieces in the order the readers got them.</value>
	public IReadOnlyList<SshTestDelivery> Deliveries
	{
		get
		{
			lock (_gate)
			{
				return [.. _deliveries];
			}
		}
	}

	/// <summary>Inverts the bits of one byte that is still to be sent.</summary>
	/// <param name="direction">The direction.</param>
	/// <param name="offset">How many bytes are sent from now on before the one that changes.</param>
	/// <exception cref="ArgumentOutOfRangeException">Thrown when <paramref name="offset"/> is negative.</exception>
	public void ChangeByte(SshTestDirection direction, long offset)
	{
		ArgumentOutOfRangeException.ThrowIfNegative(offset);

		lock (_gate)
		{
			Pipe pipe = Of(direction);
			pipe.Changes.Add(pipe.Sent + offset);
		}
	}

	/// <summary>Stops delivering in one direction. What is sent stays undelivered.</summary>
	/// <param name="direction">The direction.</param>
	public void Stall(SshTestDirection direction)
	{
		lock (_gate)
		{
			Of(direction).Stalled = true;
		}
	}

	/// <summary>Closes both ends; pending reads and writes fail.</summary>
	/// <returns>A <see cref="ValueTask"/> that represents the asynchronous operation.</returns>
	public ValueTask DisposeAsync()
	{
		lock (_gate)
		{
			if (!_disposed)
			{
				_disposed = true;
				_toServer.Discard();
				_toClient.Discard();
				Signal();
			}
		}

		return ValueTask.CompletedTask;
	}

	private static TaskCompletionSource NewSignal() => new(TaskCreationOptions.RunContinuationsAsynchronously);

	[SuppressMessage("Security", "CA5394:Do not use insecure randomness", Justification = "A seed makes a test repeatable.")]
	private static Random? Seeded(int? seed) => seed is int value ? new Random(value) : null;

	private static SshDisconnectedException Lost() =>
		new("The in-memory connection was lost.") { DisconnectReason = SshDisconnectReason.ConnectionLost };

	private Pipe Of(SshTestDirection direction) => direction switch
	{
		SshTestDirection.ClientToServer => _toServer,
		SshTestDirection.ServerToClient => _toClient,
		_ => throw new ArgumentOutOfRangeException(nameof(direction)),
	};

	// Under the gate. Wakes whoever waits for anything of this connection to change.
	private void Signal()
	{
		TaskCompletionSource changed = _changed;
		_changed = NewSignal();
		changed.TrySetResult();
	}

	private async ValueTask WriteAsync(Pipe pipe, ReadOnlyMemory<byte> data, CancellationToken cancellationToken)
	{
		cancellationToken.ThrowIfCancellationRequested();

		while (true)
		{
			Task changed;

			lock (_gate)
			{
				if (_disposed)
				{
					throw Lost();
				}

				// The client learns of the cut; what the server sends goes nowhere, as to a peer that vanished, so that it
				// still reads all that reached it. This holds after the client has closed its end too.
				if (_cut && pipe == _toClient)
				{
					return;
				}

				if (_cut || pipe.ReaderClosed)
				{
					throw Lost();
				}

				if (pipe.Completed)
				{
					throw new IOException("Writing to this direction has ended.");
				}

				while (!data.IsEmpty && !_cut && pipe.Buffered < CAPACITY)
				{
					data = data[Send(pipe, data.Span)..];
				}

				if (data.IsEmpty)
				{
					return;
				}

				if (_cut)
				{
					throw Lost();
				}

				changed = _changed.Task;
			}

			await changed.WaitAsync(cancellationToken).ConfigureAwait(false);
		}
	}

	// Under the gate. Takes one piece off the front of what is written and returns its length.
	[SuppressMessage("Security", "CA5394:Do not use insecure randomness", Justification = "A seed makes a test repeatable.")]
	private int Send(Pipe pipe, ReadOnlySpan<byte> data)
	{
		long largest = _fragmentSize ?? data.Length;

		if (pipe.Random is Random sizes && _fragmentSize is int fragment)
		{
			largest = sizes.NextInt64(1, (long)fragment + 1);
		}

		int length = (int)Math.Min(largest, data.Length);

		if (pipe == _toServer && _cutAfter is long cut)
		{
			length = (int)Math.Min(length, cut - pipe.Sent);
		}

		byte[] bytes = data[..length].ToArray();

		foreach (long place in pipe.Changes.Where(place => place >= pipe.Sent && place < pipe.Sent + length))
		{
			bytes[place - pipe.Sent] ^= 0xff;
		}

		TimeSpan delay = pipe.Random is Random delays && _delay > TimeSpan.Zero ? TimeSpan.FromTicks(delays.NextInt64(_delay.Ticks + 1)) : _delay;
		Piece piece = new(bytes, delay) { Released = delay == TimeSpan.Zero };
		pipe.Pieces.Enqueue(piece);
		pipe.Sent += length;
		pipe.Buffered += length;

		if (!piece.Released)
		{
			// Set here, so that a clock the test moves after the write counts from the write.
			piece.Timer = _time.CreateTimer(_ => Release(piece), state: null, delay, Timeout.InfiniteTimeSpan);
		}

		if (pipe == _toServer && pipe.Sent == _cutAfter)
		{
			_cut = true;
			_toClient.Discard();
		}

		Signal();

		return length;
	}

	private void Release(Piece piece)
	{
		lock (_gate)
		{
			piece.Released = true;
			Signal();
		}
	}

	private async ValueTask<int> ReadAsync(Pipe pipe, Memory<byte> buffer, CancellationToken cancellationToken)
	{
		cancellationToken.ThrowIfCancellationRequested();

		while (true)
		{
			Task changed;

			lock (_gate)
			{
				ObjectDisposedException.ThrowIf(pipe.ReaderClosed, typeof(SshTestCarrier));

				if (_disposed || (_cut && pipe == _toClient))
				{
					throw Lost();
				}

				if (!pipe.Stalled)
				{
					if (pipe.Pieces.TryPeek(out Piece? head))
					{
						if (head.Released)
						{
							return Take(pipe, head, buffer.Span);
						}
					}
					else if (_cut)
					{
						throw Lost();
					}
					else if (pipe.Completed)
					{
						return 0;
					}
				}

				changed = _changed.Task;
			}

			await changed.WaitAsync(cancellationToken).ConfigureAwait(false);
		}
	}

	// Under the gate.
	private int Take(Pipe pipe, Piece head, Span<byte> buffer)
	{
		int count = Math.Min(buffer.Length, head.Data.Length - head.Offset);

		// A read of nothing only waits for data.
		if (count == 0)
		{
			return 0;
		}

		head.Data.AsSpan(head.Offset, count).CopyTo(buffer);
		head.Offset += count;
		pipe.Buffered -= count;
		_deliveries.Add(new SshTestDelivery { Direction = pipe.Direction, Length = count, Delay = head.Delay });

		if (head.Offset == head.Data.Length)
		{
			pipe.Pieces.Dequeue().Timer?.Dispose();
		}

		Signal();

		return count;
	}

	private void CompleteWrites(Pipe pipe)
	{
		lock (_gate)
		{
			pipe.Completed = true;
			Signal();
		}
	}

	private void Close(Pipe incoming, Pipe outgoing)
	{
		lock (_gate)
		{
			outgoing.Completed = true;
			incoming.ReaderClosed = true;
			incoming.Discard();
			Signal();
		}
	}

	/// <summary>One direction. Its members are used under the gate.</summary>
	private sealed class Pipe(SshTestDirection direction, Random? random)
	{
		public SshTestDirection Direction { get; } = direction;

		public Random? Random { get; } = random;

		public Queue<Piece> Pieces { get; } = new();

		public HashSet<long> Changes { get; } = [];

		public long Sent { get; set; }

		public long Buffered { get; set; }

		public bool Completed { get; set; }

		public bool ReaderClosed { get; set; }

		public bool Stalled { get; set; }

		public void Discard()
		{
			while (Pieces.TryDequeue(out Piece? piece))
			{
				piece.Timer?.Dispose();
			}

			Buffered = 0;
		}
	}

	private sealed class Piece(byte[] data, TimeSpan delay)
	{
		public byte[] Data { get; } = data;

		public TimeSpan Delay { get; } = delay;

		public int Offset { get; set; }

		public bool Released { get; set; }

		public ITimer? Timer { get; set; }
	}

	/// <summary>One end: it reads one direction and writes the other.</summary>
	private sealed class SshTestCarrier : ISshCarrier
	{
		private readonly SshTestLink _link;
		private readonly Pipe _incoming;
		private readonly Pipe _outgoing;
		private readonly CarrierStream _stream;

		public SshTestCarrier(SshTestLink link, Pipe incoming, Pipe outgoing, EndPoint? remote)
		{
			_link = link;
			_incoming = incoming;
			_outgoing = outgoing;
			_stream = new CarrierStream(this);
			RemoteEndPoint = remote;
		}

		public Stream Stream => _stream;

		public EndPoint? RemoteEndPoint { get; }

		public EndPoint? LocalEndPoint => null;

		public ValueTask CompleteWritesAsync(CancellationToken cancellationToken = default)
		{
			if (cancellationToken.IsCancellationRequested)
			{
				return ValueTask.FromCanceled(cancellationToken);
			}

			_link.CompleteWrites(_outgoing);

			return ValueTask.CompletedTask;
		}

		public ValueTask DisposeAsync() => _stream.DisposeAsync();

		private sealed class CarrierStream(SshTestCarrier carrier) : Stream
		{
			private bool _closed;

			public override bool CanRead => !_closed;

			public override bool CanSeek => false;

			public override bool CanWrite => !_closed;

			public override long Length => throw new NotSupportedException();

			public override long Position
			{
				get => throw new NotSupportedException();
				set => throw new NotSupportedException();
			}

			public override ValueTask<int> ReadAsync(Memory<byte> buffer, CancellationToken cancellationToken = default)
			{
				ObjectDisposedException.ThrowIf(_closed, this);

				return carrier._link.ReadAsync(carrier._incoming, buffer, cancellationToken);
			}

			public override Task<int> ReadAsync(byte[] buffer, int offset, int count, CancellationToken cancellationToken) =>
				ReadAsync(buffer.AsMemory(offset, count), cancellationToken).AsTask();

			public override ValueTask WriteAsync(ReadOnlyMemory<byte> buffer, CancellationToken cancellationToken = default)
			{
				ObjectDisposedException.ThrowIf(_closed, this);

				return carrier._link.WriteAsync(carrier._outgoing, buffer, cancellationToken);
			}

			public override Task WriteAsync(byte[] buffer, int offset, int count, CancellationToken cancellationToken) =>
				WriteAsync(buffer.AsMemory(offset, count), cancellationToken).AsTask();

			public override Task FlushAsync(CancellationToken cancellationToken) =>
				cancellationToken.IsCancellationRequested ? Task.FromCanceled(cancellationToken) : Task.CompletedTask;

			public override void Flush()
			{
			}

			public override int Read(byte[] buffer, int offset, int count) => throw new NotSupportedException("The stream has no synchronous reads.");

			public override void Write(byte[] buffer, int offset, int count) => throw new NotSupportedException("The stream has no synchronous writes.");

			public override long Seek(long offset, SeekOrigin origin) => throw new NotSupportedException();

			public override void SetLength(long value) => throw new NotSupportedException();

			protected override void Dispose(bool disposing)
			{
				if (disposing && !_closed)
				{
					_closed = true;
					carrier._link.Close(carrier._incoming, carrier._outgoing);
				}

				base.Dispose(disposing);
			}
		}
	}
}
