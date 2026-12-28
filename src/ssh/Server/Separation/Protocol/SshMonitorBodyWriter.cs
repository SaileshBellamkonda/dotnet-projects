// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Buffers;
using System.Security.Cryptography;

namespace GoldBull.Ssh.Server.Separation.Protocol;

/// <summary>Where the fields of a message body go: a buffer that leaves no copy behind when it grows.</summary>
/// <remarks>Specification: none (GoldBull design).</remarks>
internal sealed class SshMonitorBodyWriter : IBufferWriter<byte>
{
	private const int FIRST = 256;

	private byte[] _buffer = [];
	private int _written;

	/// <summary>Gets how many bytes were written.</summary>
	public int WrittenCount => _written;

	/// <summary>Gets what was written.</summary>
	public ReadOnlySpan<byte> WrittenSpan => _buffer.AsSpan(0, _written);

	public void Advance(int count)
	{
		ArgumentOutOfRangeException.ThrowIfNegative(count);
		ArgumentOutOfRangeException.ThrowIfGreaterThan(count, _buffer.Length - _written);
		_written += count;
	}

	public Memory<byte> GetMemory(int sizeHint = 0)
	{
		Reserve(sizeHint);

		return _buffer.AsMemory(_written);
	}

	public Span<byte> GetSpan(int sizeHint = 0)
	{
		Reserve(sizeHint);

		return _buffer.AsSpan(_written);
	}

	/// <summary>Erases what was written.</summary>
	public void Clear()
	{
		CryptographicOperations.ZeroMemory(_buffer);
		_written = 0;
	}

	private void Reserve(int sizeHint)
	{
		int needed = checked(_written + Math.Max(sizeHint, 1));

		if (needed <= _buffer.Length)
		{
			return;
		}

		byte[] larger = new byte[Math.Max(needed, Math.Max(FIRST, _buffer.Length * 2))];
		_buffer.AsSpan(0, _written).CopyTo(larger);
		// A field written before may be a password or a secret.
		CryptographicOperations.ZeroMemory(_buffer);
		_buffer = larger;
	}
}
