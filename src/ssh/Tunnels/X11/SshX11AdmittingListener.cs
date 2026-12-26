// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Diagnostics.CodeAnalysis;
using System.Security.Cryptography;
using System.Text;
using System.Threading.Channels;

namespace GoldBull.Ssh.Tunnels.X11;

/// <summary>A listener of a display that gives only the connections which presented the cookie of its request.</summary>
/// <remarks>
/// <para>
/// Each connection is checked on its own, so that a silent one holds up no other; a bounded number is checked at once,
/// each for a bounded time, and a new one beyond that number ends the check of the oldest, so that connections which say
/// nothing cannot keep others out. What was read to check is read again from the connection that is given. With one connection
/// asked for, the listener is closed once a connection with the cookie arrived.
/// </para>
/// <para>Specification: RFC 4254 section 6.3; X Window System Protocol, "Connection Setup".</para>
/// </remarks>
[SuppressMessage("Usage", "CA2213:Disposable fields should be disposed", Justification = "The source has no timer and no wait handle and a late check may still use its token; the stream belongs to the connection, which is disposed of.")]
internal sealed class SshX11AdmittingListener(
	ISshForwardingListener inner,
	string protocol,
	ReadOnlyMemory<byte> cookie,
	bool single,
	TimeProvider time) : ISshForwardingListener
{
	private const int CHECKED_AT_ONCE = 16;

	private static readonly TimeSpan CheckTime = TimeSpan.FromSeconds(10);

	private readonly Channel<ISshForwardedConnection> _admitted = Channel.CreateBounded<ISshForwardedConnection>(CHECKED_AT_ONCE);
	// What ends each running check, the oldest first.
	private readonly LinkedList<CancellationTokenSource> _checking = new();
	private readonly CancellationTokenSource _stop = new();
	private Task? _pump;
	private int _served;
	private int _disposed;

	public SshForwardingEndpoint Binding => inner.Binding;

	public async ValueTask<ISshForwardedConnection> AcceptAsync(CancellationToken cancellationToken = default)
	{
		ObjectDisposedException.ThrowIf(Volatile.Read(ref _disposed) != 0, this);
		_pump ??= PumpAsync(_stop.Token);

		return await _admitted.Reader.ReadAsync(cancellationToken).ConfigureAwait(false);
	}

	public async ValueTask DisposeAsync()
	{
		if (Interlocked.Exchange(ref _disposed, 1) != 0)
		{
			return;
		}

		await _stop.CancelAsync().ConfigureAwait(false);
		await inner.DisposeAsync().ConfigureAwait(false);

		if (_pump is not null)
		{
			await _pump.ConfigureAwait(ConfigureAwaitOptions.SuppressThrowing);
		}

		_ = _admitted.Writer.TryComplete();

		while (_admitted.Reader.TryRead(out ISshForwardedConnection? waiting))
		{
			await waiting.DisposeAsync().ConfigureAwait(false);
		}
	}

	[SuppressMessage("Design", "CA1031:Do not catch general exception types", Justification = "A listener that fails gives no more connections.")]
	private async Task PumpAsync(CancellationToken cancellationToken)
	{
		await Task.CompletedTask.ConfigureAwait(ConfigureAwaitOptions.ForceYielding);

		try
		{
			while (!cancellationToken.IsCancellationRequested && Volatile.Read(ref _served) == 0)
			{
				ISshForwardedConnection program = await inner.AcceptAsync(cancellationToken).ConfigureAwait(false);
				_ = CheckAsync(program, cancellationToken);
			}
		}
		catch (Exception exception) when (exception is not OutOfMemoryException)
		{
			// Without a connection that was served, whoever waits is told that none will come.
			if (!cancellationToken.IsCancellationRequested && Volatile.Read(ref _served) == 0)
			{
				_ = _admitted.Writer.TryComplete(exception);
			}
		}
	}

	[SuppressMessage("Design", "CA1031:Do not catch general exception types", Justification = "Whatever a connection does, it alone is closed.")]
	[SuppressMessage("Reliability", "CA2000:Dispose objects before losing scope", Justification = "Whoever takes the admitted connection disposes of it.")]
	private async Task CheckAsync(ISshForwardedConnection program, CancellationToken cancellationToken)
	{
		bool given = false;
		using CancellationTokenSource late = new(CheckTime, time);
		using CancellationTokenSource either = CancellationTokenSource.CreateLinkedTokenSource(late.Token, cancellationToken);
		LinkedListNode<CancellationTokenSource> running = new(either);
		CancellationTokenSource? oldest = null;

		// Before anything is awaited, so that the order is that of arrival.
		lock (_checking)
		{
			_checking.AddLast(running);

			if (_checking.Count > CHECKED_AT_ONCE)
			{
				oldest = _checking.First!.Value;
				_checking.RemoveFirst();
			}
		}

		try
		{
			// Under no lock: what ends with it runs here. One that ended meanwhile is disposed of.
			if (oldest is not null)
			{
				try
				{
					await oldest.CancelAsync().ConfigureAwait(false);
				}
				catch (ObjectDisposedException)
				{
				}
			}

			SshX11Setup? read = await SshX11Setup.ReadAsync(program.Stream, either.Token).ConfigureAwait(false);

			if (read is not { } setup)
			{
				return;
			}

			if (!setup.ProtocolName.SequenceEqual(Encoding.ASCII.GetBytes(protocol))
				|| !CryptographicOperations.FixedTimeEquals(setup.ProtocolData, cookie.Span)
				|| (single && Interlocked.Exchange(ref _served, 1) != 0))
			{
				setup.Clear();

				return;
			}

			await _admitted.Writer.WriteAsync(new Admitted(program, setup.Received), cancellationToken).ConfigureAwait(false);
			given = true;

			if (single)
			{
				await inner.DisposeAsync().ConfigureAwait(false);
			}
		}
		catch (Exception exception) when (exception is not OutOfMemoryException)
		{
			// Too late, broken or no longer listening.
		}
		finally
		{
			if (!given)
			{
				await program.DisposeAsync().ConfigureAwait(false);
			}

			lock (_checking)
			{
				if (running.List is not null)
				{
					_checking.Remove(running);
				}
			}
		}
	}

	// The connection, with what was read of it put in front again.
	private sealed class Admitted(ISshForwardedConnection program, ReadOnlyMemory<byte> read) : ISshForwardedConnection
	{
		private readonly Replay _stream = new(program.Stream, read);

		public Stream Stream => _stream;

		public SshForwardingEndpoint? Originator => program.Originator;

		public ValueTask CompleteWritesAsync(CancellationToken cancellationToken = default) => program.CompleteWritesAsync(cancellationToken);

		public ValueTask DisposeAsync() => program.DisposeAsync();
	}

	private sealed class Replay(Stream inner, ReadOnlyMemory<byte> first) : Stream
	{
		private ReadOnlyMemory<byte> _first = first;

		public override bool CanRead => true;

		public override bool CanWrite => true;

		public override bool CanSeek => false;

		public override long Length => throw new NotSupportedException();

		public override long Position
		{
			get => throw new NotSupportedException();
			set => throw new NotSupportedException();
		}

		public override ValueTask<int> ReadAsync(Memory<byte> buffer, CancellationToken cancellationToken = default)
		{
			if (_first.IsEmpty)
			{
				return inner.ReadAsync(buffer, cancellationToken);
			}

			int count = Math.Min(buffer.Length, _first.Length);
			_first[..count].CopyTo(buffer);
			_first = _first[count..];

			return ValueTask.FromResult(count);
		}

		public override Task<int> ReadAsync(byte[] buffer, int offset, int count, CancellationToken cancellationToken) =>
			ReadAsync(buffer.AsMemory(offset, count), cancellationToken).AsTask();

		public override ValueTask WriteAsync(ReadOnlyMemory<byte> buffer, CancellationToken cancellationToken = default) =>
			inner.WriteAsync(buffer, cancellationToken);

		public override Task WriteAsync(byte[] buffer, int offset, int count, CancellationToken cancellationToken) =>
			inner.WriteAsync(buffer, offset, count, cancellationToken);

		public override void Flush() => inner.Flush();

		public override Task FlushAsync(CancellationToken cancellationToken) => inner.FlushAsync(cancellationToken);

		public override int Read(byte[] buffer, int offset, int count) => throw new NotSupportedException();

		public override void Write(byte[] buffer, int offset, int count) => inner.Write(buffer, offset, count);

		public override long Seek(long offset, SeekOrigin origin) => throw new NotSupportedException();

		public override void SetLength(long value) => throw new NotSupportedException();
	}
}
