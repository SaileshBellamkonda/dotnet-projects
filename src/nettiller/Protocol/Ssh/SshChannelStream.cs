// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Protocol.Ssh;

/// <summary>
/// The byte stream that an <see cref="ISshChannel"/> exposes: reads come from the bounded <see cref="SshChannelBuffer"/>, writes go to the channel through a delegate, and both observe
/// cancellation.
/// </summary>
/// <remarks>
/// <para>
/// The stream is a view of the channel, not its owner: disposing the stream does not close the channel (<see cref="IAsyncDisposable.DisposeAsync"/> of the channel does). The synchronous
/// <see cref="Read(byte[], int, int)"/> and <see cref="Write(byte[], int, int)"/> block on the asynchronous path for callers (such as a <see cref="StreamReader"/>) that need a synchronous stream.
/// </para>
/// </remarks>
internal sealed class SshChannelStream : Stream
{
	private readonly SshChannelBuffer? _readBuffer;

	private readonly Func<ReadOnlyMemory<byte>, CancellationToken, ValueTask>? _write;

	/// <summary>Initializes a new instance of the <see cref="SshChannelStream"/> class.</summary>
	/// <param name="readBuffer">The buffer reads come from, or <see langword="null"/> for a write-only stream.</param>
	/// <param name="write">The delegate that sends bytes to the channel, or <see langword="null"/> for a read-only stream.</param>
	internal SshChannelStream(SshChannelBuffer? readBuffer, Func<ReadOnlyMemory<byte>, CancellationToken, ValueTask>? write)
	{
		_readBuffer = readBuffer;
		_write = write;
	}

	/// <inheritdoc/>
	public override bool CanRead => _readBuffer is not null;

	/// <inheritdoc/>
	public override bool CanSeek => false;

	/// <inheritdoc/>
	public override bool CanWrite => _write is not null;

	/// <inheritdoc/>
	public override long Length => throw new NotSupportedException();

	/// <inheritdoc/>
	public override long Position
	{
		get => throw new NotSupportedException();
		set => throw new NotSupportedException();
	}

	/// <inheritdoc/>
	public override void Flush()
	{
	}

	/// <inheritdoc/>
	public override Task FlushAsync(CancellationToken cancellationToken) => Task.CompletedTask;

	/// <inheritdoc/>
	public override ValueTask<int> ReadAsync(Memory<byte> buffer, CancellationToken cancellationToken = default) =>
		_readBuffer is null ? throw new NotSupportedException() : _readBuffer.ReadAsync(buffer, cancellationToken);

	/// <inheritdoc/>
	public override Task<int> ReadAsync(byte[] buffer, int offset, int count, CancellationToken cancellationToken) =>
		ReadAsync(buffer.AsMemory(offset, count), cancellationToken).AsTask();

	/// <inheritdoc/>
	public override int Read(byte[] buffer, int offset, int count) =>
		ReadAsync(buffer.AsMemory(offset, count), CancellationToken.None).AsTask().GetAwaiter().GetResult();

	/// <inheritdoc/>
	public override int Read(Span<byte> buffer)
	{
		byte[] rented = System.Buffers.ArrayPool<byte>.Shared.Rent(buffer.Length);
		try
		{
			int read = ReadAsync(rented.AsMemory(0, buffer.Length), CancellationToken.None).AsTask().GetAwaiter().GetResult();
			rented.AsSpan(0, read).CopyTo(buffer);
			return read;
		}
		finally
		{
			System.Buffers.ArrayPool<byte>.Shared.Return(rented);
		}
	}

	/// <inheritdoc/>
	public override ValueTask WriteAsync(ReadOnlyMemory<byte> buffer, CancellationToken cancellationToken = default) =>
		_write is null ? throw new NotSupportedException() : _write(buffer, cancellationToken);

	/// <inheritdoc/>
	public override Task WriteAsync(byte[] buffer, int offset, int count, CancellationToken cancellationToken) =>
		WriteAsync(buffer.AsMemory(offset, count), cancellationToken).AsTask();

	/// <inheritdoc/>
	public override void Write(byte[] buffer, int offset, int count) =>
		WriteAsync(buffer.AsMemory(offset, count), CancellationToken.None).AsTask().GetAwaiter().GetResult();

	/// <inheritdoc/>
	public override void Write(ReadOnlySpan<byte> buffer) =>
		WriteAsync(buffer.ToArray(), CancellationToken.None).AsTask().GetAwaiter().GetResult();

	/// <inheritdoc/>
	public override long Seek(long offset, SeekOrigin origin) => throw new NotSupportedException();

	/// <inheritdoc/>
	public override void SetLength(long value) => throw new NotSupportedException();
}
