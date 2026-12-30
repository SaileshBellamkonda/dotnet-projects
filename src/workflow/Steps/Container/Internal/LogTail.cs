// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Workflow.Steps.Container.Internal;

/// <summary>Keeps the end of the logs as they are read, and judges whether the engine can have dropped their start.</summary>
/// <remarks>
/// The engine keeps two files of <see cref="FILE_BYTES"/> each and removes the older one without a word. Once it has, at least one
/// full file is left, so logs whose files cannot have reached that size are whole. The size is judged from above.
/// </remarks>
internal sealed class LogTail(int maxBytes) : IDisposable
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

	public void Dispose() => _held.Dispose();

	public void Add(ReadOnlySpan<byte> data)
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

	public ContainerLogs ToLogs()
	{
		if (_held.Length > maxBytes)
		{
			Cut();
		}

		long onDisk = _escaped + (ENTRY_BYTES * (_lines + (_read / ENTRY_TEXT_BYTES) + 1));
		return new ContainerLogs(_held.ToArray(), _cut || onDisk >= FILE_BYTES);
	}

	private void Cut()
	{
		byte[] tail = _held.ToArray()[^maxBytes..];
		_held.SetLength(0);
		_held.Write(tail);
		_cut = true;
	}
}
