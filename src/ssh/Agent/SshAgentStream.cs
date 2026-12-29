// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Net.Sockets;

namespace GoldBull.Ssh.Agent;

/// <summary>
/// A socket or pipe to an agent as a duplex: a lost connection is a disconnect and a closed one is disposed.
/// </summary>
/// <remarks>Specification: RFC 9987 section 6.</remarks>
internal sealed class SshAgentStream(Stream inner, Socket? socket) : Stream, ISshDuplex
{
	private bool _disposed;

	Stream ISshDuplex.Stream => this;

	public override bool CanRead => !_disposed;

	public override bool CanSeek => false;

	public override bool CanWrite => !_disposed;

	public override long Length => throw new NotSupportedException();

	public override long Position
	{
		get => throw new NotSupportedException();
		set => throw new NotSupportedException();
	}

	// A pipe cannot end one direction on its own, so there the end of file comes with the disposal.
	public ValueTask CompleteWritesAsync(CancellationToken cancellationToken = default)
	{
		ObjectDisposedException.ThrowIf(_disposed, this);
		cancellationToken.ThrowIfCancellationRequested();

		try
		{
			socket?.Shutdown(SocketShutdown.Send);
		}
		catch (SocketException exception)
		{
			throw Lost(exception);
		}

		return ValueTask.CompletedTask;
	}

	public override async ValueTask<int> ReadAsync(Memory<byte> buffer, CancellationToken cancellationToken = default)
	{
		ObjectDisposedException.ThrowIf(_disposed, this);

		try
		{
			return await inner.ReadAsync(buffer, cancellationToken).ConfigureAwait(false);
		}
		catch (IOException exception)
		{
			throw Lost(exception);
		}
	}

	public override Task<int> ReadAsync(byte[] buffer, int offset, int count, CancellationToken cancellationToken) =>
		ReadAsync(buffer.AsMemory(offset, count), cancellationToken).AsTask();

	public override async ValueTask WriteAsync(ReadOnlyMemory<byte> buffer, CancellationToken cancellationToken = default)
	{
		ObjectDisposedException.ThrowIf(_disposed, this);

		try
		{
			await inner.WriteAsync(buffer, cancellationToken).ConfigureAwait(false);
		}
		catch (IOException exception)
		{
			throw Lost(exception);
		}
	}

	public override Task WriteAsync(byte[] buffer, int offset, int count, CancellationToken cancellationToken) =>
		WriteAsync(buffer.AsMemory(offset, count), cancellationToken).AsTask();

	public override int Read(byte[] buffer, int offset, int count)
	{
		ObjectDisposedException.ThrowIf(_disposed, this);

		try
		{
			return inner.Read(buffer, offset, count);
		}
		catch (IOException exception)
		{
			throw Lost(exception);
		}
	}

	public override void Write(byte[] buffer, int offset, int count)
	{
		ObjectDisposedException.ThrowIf(_disposed, this);

		try
		{
			inner.Write(buffer, offset, count);
		}
		catch (IOException exception)
		{
			throw Lost(exception);
		}
	}

	// Writes go out as they are made.
	public override void Flush() => ObjectDisposedException.ThrowIf(_disposed, this);

	// The base method would take a thread of the pool to do nothing.
	public override Task FlushAsync(CancellationToken cancellationToken)
	{
		Flush();

		return cancellationToken.IsCancellationRequested ? Task.FromCanceled(cancellationToken) : Task.CompletedTask;
	}

	public override long Seek(long offset, SeekOrigin origin) => throw new NotSupportedException();

	public override void SetLength(long value) => throw new NotSupportedException();

	protected override void Dispose(bool disposing)
	{
		if (disposing && !_disposed)
		{
			_disposed = true;
			inner.Dispose();
		}

		base.Dispose(disposing);
	}

	// A read or write that the disposal of this side ends says so, not that the connection was lost.
	private Exception Lost(Exception cause) => _disposed
		? new ObjectDisposedException(nameof(SshAgentStream))
		: new SshDisconnectedException("The connection to the agent was lost.", cause) { DisconnectReason = SshDisconnectReason.ConnectionLost };
}
