// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

#pragma warning disable GBNP0005 // The neutral channel contract is experimental; this package implements it in memory.

namespace GoldBull.NetTiller.Testing;

/// <summary>The stream of one end of an in-memory channel: it reads one direction and writes the other.</summary>
internal sealed class ChannelStream(ChannelPipe? input, Action<byte[]>? output, Action? close, Func<bool>? isClosed) : Stream
{
	public override bool CanRead => input is not null;

	public override bool CanSeek => false;

	public override bool CanWrite => output is not null;

	public override long Length => throw new NotSupportedException();

	public override long Position
	{
		get => throw new NotSupportedException();
		set => throw new NotSupportedException();
	}

	public override void Flush()
	{
	}

	public override Task FlushAsync(CancellationToken cancellationToken) => Task.CompletedTask;

	public override long Seek(long offset, SeekOrigin origin) => throw new NotSupportedException();

	public override void SetLength(long value) => throw new NotSupportedException();

	public override int Read(byte[] buffer, int offset, int count) => ReadAsync(buffer.AsMemory(offset, count)).AsTask().GetAwaiter().GetResult();

	public override Task<int> ReadAsync(byte[] buffer, int offset, int count, CancellationToken cancellationToken) =>
		ReadAsync(buffer.AsMemory(offset, count), cancellationToken).AsTask();

	public override ValueTask<int> ReadAsync(Memory<byte> buffer, CancellationToken cancellationToken = default)
	{
		ObjectDisposedException.ThrowIf(isClosed?.Invoke() == true, this);
		return input?.ReadAsync(buffer, cancellationToken) ?? throw new NotSupportedException();
	}

	public override void Write(byte[] buffer, int offset, int count) => Write(buffer.AsSpan(offset, count));

	public override void Write(ReadOnlySpan<byte> buffer)
	{
		ObjectDisposedException.ThrowIf(isClosed?.Invoke() == true, this);
		if (output is null)
		{
			throw new NotSupportedException();
		}

		if (!buffer.IsEmpty)
		{
			output(buffer.ToArray());
		}
	}

	public override Task WriteAsync(byte[] buffer, int offset, int count, CancellationToken cancellationToken) =>
		WriteAsync(buffer.AsMemory(offset, count), cancellationToken).AsTask();

	public override ValueTask WriteAsync(ReadOnlyMemory<byte> buffer, CancellationToken cancellationToken = default)
	{
		if (cancellationToken.IsCancellationRequested)
		{
			return ValueTask.FromCanceled(cancellationToken);
		}

		try
		{
			Write(buffer.Span);
			return ValueTask.CompletedTask;
		}
		catch (Exception exception) when (exception is DeviceConnectionException or InvalidOperationException or NotSupportedException)
		{
			return ValueTask.FromException(exception);
		}
	}

	protected override void Dispose(bool disposing)
	{
		close?.Invoke();
		base.Dispose(disposing);
	}
}
