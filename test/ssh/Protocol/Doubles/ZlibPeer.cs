// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.IO.Compression;

namespace GoldBull.Ssh.Protocol.Doubles;

/// <summary>
/// The zlib stream of one direction, as the peer keeps it with <see cref="ZLibStream"/> of the .NET class library
/// (RFC 4253 section 6.2).
/// </summary>
internal sealed class ZlibPeer : IDisposable
{
	private readonly MemoryStream _output = new();
	private readonly List<byte> _received = [];
	private ZLibStream? _deflater;
	private int _delivered;

	/// <summary>Compresses one payload of the stream and flushes it.</summary>
	public byte[] Compress(ReadOnlySpan<byte> payload)
	{
		_deflater ??= new ZLibStream(_output, CompressionMode.Compress, leaveOpen: true);
		_output.SetLength(0);
		_deflater.Write(payload);
		_deflater.Flush();

		return _output.ToArray();
	}

	/// <summary>Takes the next compressed payload of the stream and returns what it adds.</summary>
	public byte[] Decompress(ReadOnlySpan<byte> compressed)
	{
		_received.AddRange(compressed);
		using ZLibStream inflater = new(new MemoryStream([.. _received]), CompressionMode.Decompress);
		using MemoryStream plain = new();
		inflater.CopyTo(plain);
		byte[] added = plain.ToArray()[_delivered..];
		_delivered = (int)plain.Length;

		return added;
	}

	public void Dispose()
	{
		_deflater?.Dispose();
		_output.Dispose();
	}
}
