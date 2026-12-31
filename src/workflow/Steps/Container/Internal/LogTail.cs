// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Workflow.Steps.Container.Internal;

/// <summary>Keeps the end of one stream of the logs as it is written, and judges whether the engine can have dropped the start.</summary>
/// <remarks>
/// Both streams share the files of the engine, so they are judged together.
/// The engine keeps two files of <see cref="FILE_BYTES"/> each and removes the older one without a word. Once it has, at least one
/// full file is left, so logs whose files cannot have reached that size are whole. The size is judged from above.
/// </remarks>
internal sealed class LogTail(int maxBytes) : Stream
{
	/// <summary>The size at which the engine starts a new file of the logs.</summary>
	public const long FILE_BYTES = 10L * 1024 * 1024;

	// What a file holds around the text of one entry: its names, stream and time
	private const int ENTRY_BYTES = 130;

	// A longer line is stored in several entries
	private const int ENTRY_TEXT_BYTES = 16 * 1024;

	private readonly MemoryStream _held = new();
	private long _escaped;
	private long _lines;
	private long _read;
	private bool _cut;

	public override bool CanRead => false;

	public override bool CanSeek => false;

	public override bool CanWrite => true;

	public override long Length => throw new NotSupportedException();

	public override long Position
	{
		get => throw new NotSupportedException();
		set => throw new NotSupportedException();
	}

	// The most the entries of this stream take in the files of the engine
	private long OnDisk => _read == 0 ? 0 : _escaped + (ENTRY_BYTES * (_lines + (_read / ENTRY_TEXT_BYTES) + 1));

	public static ContainerLogs ToLogs(LogTail output, LogTail error)
	{
		bool rotated = output.OnDisk + error.OnDisk >= FILE_BYTES;
		return new ContainerLogs(output.ToPart(rotated), error.ToPart(rotated));
	}

	public override void Write(byte[] buffer, int offset, int count) => Write(buffer.AsSpan(offset, count));

	public override ValueTask WriteAsync(ReadOnlyMemory<byte> buffer, CancellationToken cancellationToken = default)
	{
		Write(buffer.Span);
		return ValueTask.CompletedTask;
	}

	public override Task WriteAsync(byte[] buffer, int offset, int count, CancellationToken cancellationToken)
	{
		Write(buffer.AsSpan(offset, count));
		return Task.CompletedTask;
	}

	public override void Flush()
	{
		// Nothing is buffered
	}

	public override int Read(byte[] buffer, int offset, int count) => throw new NotSupportedException();

	public override long Seek(long offset, SeekOrigin origin) => throw new NotSupportedException();

	public override void SetLength(long value) => throw new NotSupportedException();

	public override void Write(ReadOnlySpan<byte> data)
	{
		foreach (byte value in data)
		{
			// The most a byte can take when the engine writes it as JSON
			_escaped += value switch
			{
				(byte)'\n' or (byte)'\r' or (byte)'\t' or (byte)'"' or (byte)'\\' => 2,
				< 0x20 or >= 0x80 or (byte)'<' or (byte)'>' or (byte)'&' => 6,
				_ => 1,
			};
			if (value == (byte)'\n')
			{
				_lines++;
			}
		}

		_read += data.Length;
		_held.Write(data);

		// Only the end is kept, so the logs of a container never fill the memory of the worker
		if (_held.Length > 2L * maxBytes)
		{
			Cut();
		}
	}

	protected override void Dispose(bool disposing)
	{
		if (disposing)
		{
			_held.Dispose();
		}

		base.Dispose(disposing);
	}

	private LogPart ToPart(bool rotated)
	{
		if (_held.Length > maxBytes)
		{
			Cut();
		}

		return new LogPart(_held.ToArray(), _cut || (rotated && _read > 0));
	}

	private void Cut()
	{
		byte[] tail = _held.ToArray()[^maxBytes..];
		_held.SetLength(0);
		_held.Write(tail);
		_cut = true;
	}
}
