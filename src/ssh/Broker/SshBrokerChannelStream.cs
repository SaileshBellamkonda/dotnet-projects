// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Ssh.Broker;

/// <summary>One kind of data of a shared channel as a stream. Disposing the main one closes the channel.</summary>
/// <remarks>Specification: RFC 4254 section 5.2.</remarks>
internal sealed class SshBrokerChannelStream(SshBrokerChannel channel, uint dataType) : Stream
{
	public override bool CanRead => true;

	public override bool CanWrite => dataType == 0;

	public override bool CanSeek => false;

	public override long Length => throw new NotSupportedException();

	public override long Position
	{
		get => throw new NotSupportedException();
		set => throw new NotSupportedException();
	}

	public override ValueTask<int> ReadAsync(Memory<byte> buffer, CancellationToken cancellationToken = default) =>
		channel.ReadAsync(dataType, buffer, cancellationToken);

	public override Task<int> ReadAsync(byte[] buffer, int offset, int count, CancellationToken cancellationToken)
	{
		ValidateBufferArguments(buffer, offset, count);

		return channel.ReadAsync(dataType, buffer.AsMemory(offset, count), cancellationToken).AsTask();
	}

	public override int Read(byte[] buffer, int offset, int count) =>
		ReadAsync(buffer, offset, count, CancellationToken.None).GetAwaiter().GetResult();

	public override ValueTask WriteAsync(ReadOnlyMemory<byte> buffer, CancellationToken cancellationToken = default) =>
		channel.WriteAsync(dataType, buffer, cancellationToken);

	public override Task WriteAsync(byte[] buffer, int offset, int count, CancellationToken cancellationToken)
	{
		ValidateBufferArguments(buffer, offset, count);

		return channel.WriteAsync(dataType, buffer.AsMemory(offset, count), cancellationToken).AsTask();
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
		if (disposing && dataType == 0)
		{
			_ = channel.DisposeAsync().AsTask();
		}

		base.Dispose(disposing);
	}
}
