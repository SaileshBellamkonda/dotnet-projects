namespace GoldBull.ContainerRuntimes.Docker;

/// <summary>
/// Passes written bytes on and keeps the last of them. Disposing leaves the destination open.
/// </summary>
/// <param name="destination">The stream that receives everything.</param>
internal sealed class TailStream(Stream destination) : Stream
{
	private const int CAPACITY = 4096;

	private byte[] _tail = [];

	/// <summary>
	/// Gets the last bytes written.
	/// </summary>
	/// <value>At most 4 KiB.</value>
	public ReadOnlyMemory<byte> Tail => _tail;

	/// <inheritdoc />
	public override bool CanRead => false;

	/// <inheritdoc />
	public override bool CanSeek => false;

	/// <inheritdoc />
	public override bool CanWrite => true;

	/// <inheritdoc />
	public override long Length => throw new NotSupportedException();

	/// <inheritdoc />
	public override long Position
	{
		get => throw new NotSupportedException();
		set => throw new NotSupportedException();
	}

	/// <inheritdoc />
	public override void Flush() => destination.Flush();

	/// <inheritdoc />
	public override Task FlushAsync(CancellationToken cancellationToken) => destination.FlushAsync(cancellationToken);

	/// <inheritdoc />
	public override int Read(byte[] buffer, int offset, int count) => throw new NotSupportedException();

	/// <inheritdoc />
	public override long Seek(long offset, SeekOrigin origin) => throw new NotSupportedException();

	/// <inheritdoc />
	public override void SetLength(long value) => throw new NotSupportedException();

	/// <inheritdoc />
	public override void Write(byte[] buffer, int offset, int count)
	{
		Keep(buffer.AsSpan(offset, count));
		destination.Write(buffer, offset, count);
	}

	/// <inheritdoc />
	public override ValueTask WriteAsync(ReadOnlyMemory<byte> buffer, CancellationToken cancellationToken = default)
	{
		Keep(buffer.Span);
		return destination.WriteAsync(buffer, cancellationToken);
	}

	/// <inheritdoc />
	public override Task WriteAsync(byte[] buffer, int offset, int count, CancellationToken cancellationToken)
		=> WriteAsync(buffer.AsMemory(offset, count), cancellationToken).AsTask();

	private void Keep(ReadOnlySpan<byte> written)
	{
		if (written.Length >= CAPACITY)
		{
			_tail = written[^CAPACITY..].ToArray();
			return;
		}

		int kept = Math.Min(_tail.Length, CAPACITY - written.Length);
		_tail = [.. _tail.AsSpan(_tail.Length - kept), .. written];
	}
}
