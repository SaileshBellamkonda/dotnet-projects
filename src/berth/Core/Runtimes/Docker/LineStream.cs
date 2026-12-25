#nullable enable

using System;
using System.IO;
using System.Text;

namespace GoldBull.Berth.Runtimes.Docker;

/// <summary>
/// Hands the UTF-8 text written to it on line by line.
/// </summary>
/// <param name="onLine">The receiver of each line.</param>
internal sealed class LineStream(Action<string> onLine) : Stream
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

	/// <summary>
	/// Hands on a last line that has no line break.
	/// </summary>
	public void Complete()
	{
		if (_line.Length == 0)
		{
			return;
		}

		string line = Encoding.UTF8.GetString(_line.GetBuffer(), 0, (int)_line.Length).TrimEnd('\r');
		_line.SetLength(0);
		onLine(line);
	}

	/// <inheritdoc />
	public override void Flush()
	{
		// A line is handed on when it ends.
	}

	/// <inheritdoc />
	public override int Read(byte[] buffer, int offset, int count) => throw new NotSupportedException();

	/// <inheritdoc />
	public override long Seek(long offset, SeekOrigin origin) => throw new NotSupportedException();

	/// <inheritdoc />
	public override void SetLength(long value) => throw new NotSupportedException();

	/// <inheritdoc />
	public override void Write(byte[] buffer, int offset, int count) => Write(buffer.AsSpan(offset, count));

	/// <inheritdoc />
	public override void Write(ReadOnlySpan<byte> buffer)
	{
		for (int end = buffer.IndexOf((byte)'\n'); end >= 0; end = buffer.IndexOf((byte)'\n'))
		{
			_line.Write(buffer[..end]);
			buffer = buffer[(end + 1)..];

			// An empty line is a line too.
			string line = Encoding.UTF8.GetString(_line.GetBuffer(), 0, (int)_line.Length).TrimEnd('\r');
			_line.SetLength(0);
			onLine(line);
		}

		_line.Write(buffer);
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
