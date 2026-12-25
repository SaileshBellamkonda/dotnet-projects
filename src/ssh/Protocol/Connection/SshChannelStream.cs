// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Ssh.Protocol.Connection;

/// <summary>The data of a channel, or one type of its extended data, as a stream.</summary>
/// <remarks>
/// <para>
/// A write completes when its bytes are accepted for sending, so there is nothing to flush. The synchronous calls block
/// the calling thread.
/// </para>
/// <para>
/// Disposing the stream of the channel closes the channel. Disposing a stream of extended data only stops this side
/// reading and writing that type, and what still arrives of it is discarded.
/// </para>
/// <para>
/// Specification: RFC 4254 sections 5.2 and 5.3.
/// </para>
/// </remarks>
internal sealed class SshChannelStream(SshChannel channel, uint? dataType, SshChannelBuffer received) : Stream
{
	private bool _disposed;

	// Disposing the channel is disposing its streams.
	public override bool CanRead => !_disposed && !channel.IsDisposed;

	public override bool CanWrite => !_disposed && !channel.IsDisposed;

	public override bool CanSeek => false;

	public override long Length => throw new NotSupportedException();

	public override long Position
	{
		get => throw new NotSupportedException();
		set => throw new NotSupportedException();
	}

	public override ValueTask<int> ReadAsync(Memory<byte> buffer, CancellationToken cancellationToken = default) =>
		channel.ReadAsync(received, buffer, cancellationToken);

	public override Task<int> ReadAsync(byte[] buffer, int offset, int count, CancellationToken cancellationToken)
	{
		ValidateBufferArguments(buffer, offset, count);

		return channel.ReadAsync(received, buffer.AsMemory(offset, count), cancellationToken).AsTask();
	}

	public override int Read(byte[] buffer, int offset, int count) =>
		ReadAsync(buffer, offset, count, CancellationToken.None).GetAwaiter().GetResult();

	public override ValueTask WriteAsync(ReadOnlyMemory<byte> buffer, CancellationToken cancellationToken = default) =>
		channel.WriteAsync(dataType, received, buffer, cancellationToken);

	public override Task WriteAsync(byte[] buffer, int offset, int count, CancellationToken cancellationToken)
	{
		ValidateBufferArguments(buffer, offset, count);

		return channel.WriteAsync(dataType, received, buffer.AsMemory(offset, count), cancellationToken).AsTask();
	}

	public override void Write(byte[] buffer, int offset, int count) =>
		WriteAsync(buffer, offset, count, CancellationToken.None).GetAwaiter().GetResult();

	public override void Flush()
	{
	}

	public override Task FlushAsync(CancellationToken cancellationToken) =>
		cancellationToken.IsCancellationRequested ? Task.FromCanceled(cancellationToken) : Task.CompletedTask;

	public override long Seek(long offset, SeekOrigin origin) => throw new NotSupportedException();

	public override void SetLength(long value) => throw new NotSupportedException();

	protected override void Dispose(bool disposing)
	{
		if (disposing)
		{
			_disposed = true;

			if (dataType is null)
			{
				channel.Close();
			}
			else
			{
				channel.Discard(received);
			}
		}

		base.Dispose(disposing);
	}
}
