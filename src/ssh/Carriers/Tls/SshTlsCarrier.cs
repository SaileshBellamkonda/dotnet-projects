// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Net;
using System.Net.Security;

namespace GoldBull.Ssh.Carriers.Tls;

/// <summary>
/// The bytes inside TLS. An end of file is a <c>close_notify</c>, a lost connection is a disconnect, and disposal closes
/// the carrier under TLS.
/// </summary>
/// <remarks>Specification: RFC 8446 section 6.1. Carrying SSH inside TLS is GoldBull design.</remarks>
internal sealed class SshTlsCarrier : ISshCarrier
{
	private readonly SslStream _tls;
	private readonly ISshCarrier _inner;
	private readonly Bytes _stream;
	private Task? _closeNotify;
	private volatile bool _disposed;

	public SshTlsCarrier(SslStream tls, ISshCarrier inner)
	{
		_tls = tls;
		_inner = inner;
		_stream = new Bytes(this);
	}

	public Stream Stream => _stream;

	public EndPoint? RemoteEndPoint => _inner.RemoteEndPoint;

	public EndPoint? LocalEndPoint => _inner.LocalEndPoint;

	public async ValueTask CompleteWritesAsync(CancellationToken cancellationToken = default)
	{
		ObjectDisposedException.ThrowIf(_disposed, this);
		cancellationToken.ThrowIfCancellationRequested();

		// TLS takes one close_notify: a call that was cancelled or comes again waits for the one that is on its way.
		_closeNotify ??= _tls.ShutdownAsync();

		try
		{
			await _closeNotify.WaitAsync(cancellationToken).ConfigureAwait(false);
		}
		catch (IOException exception)
		{
			throw Lost(exception);
		}

		await _inner.CompleteWritesAsync(cancellationToken).ConfigureAwait(false);
	}

	// The stream closes the carrier and does nothing more, so the two end each other once.
	public ValueTask DisposeAsync() => _stream.DisposeAsync();

	private async ValueTask CloseAsync()
	{
		if (_disposed)
		{
			return;
		}

		_disposed = true;

		// The connection goes first, which ends what is pending on it. TLS is let go also when that fails.
		try
		{
			await _inner.DisposeAsync().ConfigureAwait(false);
		}
		finally
		{
			await _tls.DisposeAsync().ConfigureAwait(false);
		}
	}

	private void Close()
	{
		if (_disposed)
		{
			return;
		}

		_disposed = true;

		// Disposing the stream of a carrier is disposing the carrier.
		try
		{
			_inner.Stream.Dispose();
		}
		finally
		{
			_tls.Dispose();
		}
	}

	private static SshDisconnectedException Lost(Exception cause) =>
		new("The TLS connection was lost.", cause) { DisconnectReason = SshDisconnectReason.ConnectionLost };

	private sealed class Bytes(SshTlsCarrier owner) : Stream
	{
		public override bool CanRead => !owner._disposed;

		public override bool CanSeek => false;

		public override bool CanWrite => !owner._disposed;

		public override long Length => throw new NotSupportedException();

		public override long Position
		{
			get => throw new NotSupportedException();
			set => throw new NotSupportedException();
		}

		public override async ValueTask<int> ReadAsync(Memory<byte> buffer, CancellationToken cancellationToken = default)
		{
			ObjectDisposedException.ThrowIf(owner._disposed, owner);
			int read;

			try
			{
				read = await owner._tls.ReadAsync(buffer, cancellationToken).ConfigureAwait(false);
			}
			catch (Exception exception) when (exception is IOException or ObjectDisposedException)
			{
				ObjectDisposedException.ThrowIf(owner._disposed, owner);

				throw Lost(exception);
			}

			// A read that disposal ended is not an end of file.
			ObjectDisposedException.ThrowIf(read == 0 && owner._disposed, owner);

			return read;
		}

		public override async ValueTask WriteAsync(ReadOnlyMemory<byte> buffer, CancellationToken cancellationToken = default)
		{
			ObjectDisposedException.ThrowIf(owner._disposed, owner);

			try
			{
				await owner._tls.WriteAsync(buffer, cancellationToken).ConfigureAwait(false);
			}
			catch (Exception exception) when (exception is IOException or ObjectDisposedException)
			{
				ObjectDisposedException.ThrowIf(owner._disposed, owner);

				throw Lost(exception);
			}
		}

		public override Task<int> ReadAsync(byte[] buffer, int offset, int count, CancellationToken cancellationToken) =>
			ReadAsync(buffer.AsMemory(offset, count), cancellationToken).AsTask();

		public override Task WriteAsync(byte[] buffer, int offset, int count, CancellationToken cancellationToken) =>
			WriteAsync(buffer.AsMemory(offset, count), cancellationToken).AsTask();

		public override int Read(byte[] buffer, int offset, int count) =>
			ReadAsync(buffer.AsMemory(offset, count)).AsTask().GetAwaiter().GetResult();

		public override void Write(byte[] buffer, int offset, int count) =>
			WriteAsync(buffer.AsMemory(offset, count)).AsTask().GetAwaiter().GetResult();

		public override void Flush()
		{
		}

		public override Task FlushAsync(CancellationToken cancellationToken)
		{
			ObjectDisposedException.ThrowIf(owner._disposed, owner);

			return owner._tls.FlushAsync(cancellationToken);
		}

		public override long Seek(long offset, SeekOrigin origin) => throw new NotSupportedException();

		public override void SetLength(long value) => throw new NotSupportedException();

		public override async ValueTask DisposeAsync()
		{
			await owner.CloseAsync().ConfigureAwait(false);
			await base.DisposeAsync().ConfigureAwait(false);
		}

		protected override void Dispose(bool disposing)
		{
			if (disposing)
			{
				owner.Close();
			}

			base.Dispose(disposing);
		}
	}
}
