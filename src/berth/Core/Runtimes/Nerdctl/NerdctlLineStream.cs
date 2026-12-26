#nullable enable

using System;
using System.IO;
using System.Threading;
using System.Threading.Tasks;

namespace GoldBull.Berth.Runtimes.Nerdctl;

/// <summary>
/// Passes the lines of an output on as they are complete, leaving out those a filter drops.
/// </summary>
/// <param name="destination">Receives the lines; it is not disposed.</param>
/// <param name="filter">Returns what is written for a line, or <see langword="null" /> to drop it.</param>
internal sealed class NerdctlLineStream(Stream destination, Func<ReadOnlyMemory<byte>, ReadOnlyMemory<byte>?> filter) : Stream
{
	private readonly MemoryStream _line = new();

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
	public override void Flush()
	{
		// Only whole lines are passed on; CompleteAsync writes a last one without an end.
	}

	/// <inheritdoc />
	public override int Read(byte[] buffer, int offset, int count) => throw new NotSupportedException();

	/// <inheritdoc />
	public override long Seek(long offset, SeekOrigin origin) => throw new NotSupportedException();

	/// <inheritdoc />
	public override void SetLength(long value) => throw new NotSupportedException();

	/// <inheritdoc />
	public override void Write(byte[] buffer, int offset, int count)
		=> WriteAsync(buffer.AsMemory(offset, count)).AsTask().GetAwaiter().GetResult();

	/// <inheritdoc />
	public override Task WriteAsync(byte[] buffer, int offset, int count, CancellationToken cancellationToken)
		=> WriteAsync(buffer.AsMemory(offset, count), cancellationToken).AsTask();

	/// <inheritdoc />
	public override async ValueTask WriteAsync(ReadOnlyMemory<byte> buffer, CancellationToken cancellationToken = default)
	{
		while (!buffer.IsEmpty)
		{
			int end = buffer.Span.IndexOf((byte)'\n');
			int length = end < 0 ? buffer.Length : end + 1;

			_line.Write(buffer.Span[..length]);
			buffer = buffer[length..];

			if (end >= 0)
			{
				await CompleteAsync(cancellationToken)
					.ConfigureAwait(false);
			}
		}
	}

	/// <summary>
	/// Passes on what is left of the last line.
	/// </summary>
	/// <param name="cancellationToken">A <see cref="CancellationToken" /> to observe while waiting for the task to complete.</param>
	/// <returns>A <see cref="Task" /> that completes when the line is written.</returns>
	public async Task CompleteAsync(CancellationToken cancellationToken = default)
	{
		if (_line.Length == 0)
		{
			return;
		}

		ReadOnlyMemory<byte>? written = filter(_line.ToArray());
		_line.SetLength(0);

		if (written is { } line)
		{
			await destination.WriteAsync(line, cancellationToken)
				.ConfigureAwait(false);

			await destination.FlushAsync(cancellationToken)
				.ConfigureAwait(false);
		}
	}

	/// <inheritdoc />
	protected override void Dispose(bool disposing)
	{
		if (disposing)
		{
			_line.Dispose();
		}

		base.Dispose(disposing);
	}
}
