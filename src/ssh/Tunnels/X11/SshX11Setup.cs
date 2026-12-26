// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Buffers.Binary;
using System.Security.Cryptography;

namespace GoldBull.Ssh.Tunnels.X11;

/// <summary>The first message of an X client, which names its authorization.</summary>
/// <remarks>
/// <para>
/// The layout is the information an X client sends at connection setup: one byte for the byte order (<c>0x42</c> most
/// significant first, <c>0x6C</c> least significant first), one unused byte, two 16-bit protocol versions, the 16-bit
/// lengths n and d of the authorization name and data, two unused bytes, then the name and the data, each followed by
/// unused bytes up to a multiple of four. Every 16-bit value has the byte order of the first byte.
/// </para>
/// <para>
/// Specification: <see href="https://www.x.org/releases/current/doc/xproto/x11protocol.html">X Window System
/// Protocol</see> (X Version 11, Release 7.7), Appendix B "Protocol Encoding", sections "Syntactic Conventions" and
/// "Connection Setup".
/// </para>
/// </remarks>
internal sealed class SshX11Setup
{
	/// <summary>The most bytes held while the cookie is looked for.</summary>
	public const int LIMIT = 1024;

	private const int FIXED_PART = 12;
	private const byte MOST_SIGNIFICANT_FIRST = 0x42;
	private const byte LEAST_SIGNIFICANT_FIRST = 0x6C;

	// The whole setup, followed by what had arrived behind it.
	private readonly byte[] _buffer;
	private readonly int _filled;
	private readonly int _nameLength;
	private readonly int _dataLength;

	private SshX11Setup(byte[] buffer, int filled, int nameLength, int dataLength)
	{
		_buffer = buffer;
		_filled = filled;
		_nameLength = nameLength;
		_dataLength = dataLength;
	}

	/// <summary>Gets everything that was read: the setup and what had arrived behind it.</summary>
	public ReadOnlyMemory<byte> Received => _buffer.AsMemory(0, _filled);

	public ReadOnlySpan<byte> ProtocolName => _buffer.AsSpan(FIXED_PART, _nameLength);

	public ReadOnlySpan<byte> ProtocolData => _buffer.AsSpan(FIXED_PART + Padded(_nameLength), _dataLength);

	/// <summary>Reads a setup, holding at most <see cref="LIMIT"/> bytes.</summary>
	/// <returns>
	/// The setup, or <see langword="null"/> when the stream ends inside it, when it is longer than the limit or when it
	/// does not start as one.
	/// </returns>
	public static async ValueTask<SshX11Setup?> ReadAsync(Stream program, CancellationToken cancellationToken)
	{
		byte[] buffer = new byte[LIMIT];
		int filled = 0;

		while (true)
		{
			int read = await program.ReadAsync(buffer.AsMemory(filled), cancellationToken).ConfigureAwait(false);

			if (read == 0)
			{
				return null;
			}

			filled += read;

			if (buffer[0] is not (MOST_SIGNIFICANT_FIRST or LEAST_SIGNIFICANT_FIRST))
			{
				return null;
			}

			if (filled < FIXED_PART)
			{
				continue;
			}

			int nameLength = Read(buffer[0], buffer.AsSpan(6));
			int dataLength = Read(buffer[0], buffer.AsSpan(8));
			int length = FIXED_PART + Padded(nameLength) + Padded(dataLength);

			// Told by the lengths alone, before any of what they announce has arrived.
			if (length > LIMIT)
			{
				return null;
			}

			if (filled >= length)
			{
				return new SshX11Setup(buffer, filled, nameLength, dataLength);
			}
		}
	}

	/// <summary>
	/// Returns this setup with the cookie of the display in place of the one the program sent, and every other byte as
	/// it was. A cookie of another length changes the length d and its padding with it.
	/// </summary>
	// Gap FWD-G4.
	public byte[] WithCookie(ReadOnlySpan<byte> cookie)
	{
		ReadOnlySpan<byte> received = _buffer.AsSpan(0, _filled);
		int dataStart = FIXED_PART + Padded(_nameLength);
		int end = dataStart + Padded(_dataLength);
		ReadOnlySpan<byte> behind = received[end..];
		byte[] sent = new byte[dataStart + Padded(cookie.Length) + behind.Length];
		received[..dataStart].CopyTo(sent);
		Write(sent[0], sent.AsSpan(8), cookie.Length);

		// The unused bytes behind a cookie of the same length stay as the program sent them.
		if (cookie.Length == _dataLength)
		{
			received[dataStart..end].CopyTo(sent.AsSpan(dataStart));
		}

		cookie.CopyTo(sent.AsSpan(dataStart));
		behind.CopyTo(sent.AsSpan(dataStart + Padded(cookie.Length)));

		return sent;
	}

	/// <summary>Forgets the bytes, which hold a cookie.</summary>
	public void Clear() => CryptographicOperations.ZeroMemory(_buffer);

	// pad(E) = (4 - (E mod 4)) mod 4
	private static int Padded(int length) => length + ((4 - (length % 4)) % 4);

	private static int Read(byte order, ReadOnlySpan<byte> at) =>
		order == MOST_SIGNIFICANT_FIRST ? BinaryPrimitives.ReadUInt16BigEndian(at) : BinaryPrimitives.ReadUInt16LittleEndian(at);

	private static void Write(byte order, Span<byte> at, int value)
	{
		if (order == MOST_SIGNIFICANT_FIRST)
		{
			BinaryPrimitives.WriteUInt16BigEndian(at, (ushort)value);
		}
		else
		{
			BinaryPrimitives.WriteUInt16LittleEndian(at, (ushort)value);
		}
	}
}
