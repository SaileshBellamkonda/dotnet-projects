// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.AgentDotNet.Evaluation;

/// <summary>
/// Counts the bytes and lines of one output stream and keeps its first line.
/// </summary>
internal sealed class OutputTally
{
	private const int FIRST_LINE_LIMIT = 256;

	private readonly Lock _gate = new();

	private readonly List<byte> _firstLine = [];

	private long _bytes;

	private long _newLines;

	private bool _endsInNewLine;

	/// <summary>
	/// Gets the number of bytes added.
	/// </summary>
	/// <value>The byte count.</value>
	public long Bytes
	{
		get
		{
			lock (_gate)
			{
				return _bytes;
			}
		}
	}

	/// <summary>
	/// Gets the number of lines added; a last line without a line end counts.
	/// </summary>
	/// <value>The line count.</value>
	public long Lines
	{
		get
		{
			lock (_gate)
			{
				return _bytes == 0 || _endsInNewLine ? _newLines : _newLines + 1;
			}
		}
	}

	/// <summary>
	/// Gets the first line, cut at a fixed length.
	/// </summary>
	/// <value>The first line, or <see langword="null"/> when nothing was added.</value>
	public string? FirstLine
	{
		get
		{
			lock (_gate)
			{
				return _bytes == 0 ? null : Encoding.UTF8.GetString([.. _firstLine]).TrimEnd('\r');
			}
		}
	}

	/// <summary>
	/// Adds the next piece of the stream.
	/// </summary>
	/// <param name="chunk">The bytes read.</param>
	public void Add(ReadOnlySpan<byte> chunk)
	{
		if (chunk.IsEmpty)
		{
			return;
		}

		lock (_gate)
		{
			if (_newLines == 0)
			{
				int end = chunk.IndexOf((byte)'\n');
				ReadOnlySpan<byte> head = end < 0 ? chunk : chunk[..end];
				_firstLine.AddRange(head[..Math.Min(head.Length, FIRST_LINE_LIMIT - _firstLine.Count)]);
			}

			_bytes += chunk.Length;
			_newLines += chunk.Count((byte)'\n');
			_endsInNewLine = chunk[^1] == (byte)'\n';
		}
	}
}
