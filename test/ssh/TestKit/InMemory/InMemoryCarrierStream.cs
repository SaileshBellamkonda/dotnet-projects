// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Ssh.TestKit.InMemory;

/// <summary>
/// The stream of one end of an in-memory connection.
/// </summary>
/// <remarks>
/// <para>
/// Synchronous reads and writes are refused, so that a test also finds code that would block a thread on the network.
/// </para>
/// <para>
/// Specification: none (GoldBull design).
/// </para>
/// </remarks>
internal sealed class InMemoryCarrierStream(InMemoryLink incoming, InMemoryLink outgoing) : Stream
{
	private bool _disposed;

	public override bool CanRead => !_disposed;

	public override bool CanSeek => false;

	public override bool CanWrite => !_disposed;

	public override long Length => throw new NotSupportedException();

	public override long Position
	{
		get => throw new NotSupportedException();
		set => throw new NotSupportedException();
	}

	public override ValueTask<int> ReadAsync(Memory<byte> buffer, CancellationToken cancellationToken = default)
	{
		ObjectDisposedException.ThrowIf(_disposed, this);

		return incoming.ReadAsync(buffer, cancellationToken);
	}

	public override Task<int> ReadAsync(byte[] buffer, int offset, int count, CancellationToken cancellationToken) =>
		ReadAsync(buffer.AsMemory(offset, count), cancellationToken).AsTask();

	public override ValueTask WriteAsync(ReadOnlyMemory<byte> buffer, CancellationToken cancellationToken = default)
	{
		ObjectDisposedException.ThrowIf(_disposed, this);

		return outgoing.WriteAsync(buffer, cancellationToken);
	}

	public override Task WriteAsync(byte[] buffer, int offset, int count, CancellationToken cancellationToken) =>
		WriteAsync(buffer.AsMemory(offset, count), cancellationToken).AsTask();

	public override Task FlushAsync(CancellationToken cancellationToken) =>
		cancellationToken.IsCancellationRequested ? Task.FromCanceled(cancellationToken) : Task.CompletedTask;

	public override void Flush()
	{
	}

	public override int Read(byte[] buffer, int offset, int count) => throw new NotSupportedException("The in-memory stream has no synchronous reads.");

	public override void Write(byte[] buffer, int offset, int count) => throw new NotSupportedException("The in-memory stream has no synchronous writes.");

	public override long Seek(long offset, SeekOrigin origin) => throw new NotSupportedException();

	public override void SetLength(long value) => throw new NotSupportedException();

	protected override void Dispose(bool disposing)
	{
		if (disposing && !_disposed)
		{
			_disposed = true;
			outgoing.CompleteWriter();
			incoming.CloseReader();
		}

		base.Dispose(disposing);
	}
}
