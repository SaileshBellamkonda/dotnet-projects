// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Buffers;
using System.Buffers.Binary;
using System.Numerics;
using System.Text;

namespace GoldBull.Ssh.TestKit.Peers;

/// <summary>
/// Builds the payloads the scripted peer sends, from the SSH data types.
/// </summary>
/// <remarks>
/// <para>
/// It is written apart from the codec of the libraries, so that a test does not check that codec against itself. It
/// writes what it is given without checking it: a test can build a name-list with an empty name.
/// </para>
/// <para>
/// Specification: RFC 4251 section 5.
/// </para>
/// </remarks>
public sealed class PeerDataWriter
{
	private readonly ArrayBufferWriter<byte> _buffer = new();

	/// <summary>Writes a byte, such as a message number.</summary>
	/// <param name="value">The byte.</param>
	/// <returns>This writer.</returns>
	public PeerDataWriter WriteByte(byte value) => WriteRaw([value]);

	/// <summary>Writes a boolean.</summary>
	/// <param name="value">The value.</param>
	/// <returns>This writer.</returns>
	public PeerDataWriter WriteBoolean(bool value) => WriteByte(value ? (byte)1 : (byte)0);

	/// <summary>Writes a uint32.</summary>
	/// <param name="value">The value.</param>
	/// <returns>This writer.</returns>
	public PeerDataWriter WriteUInt32(uint value)
	{
		BinaryPrimitives.WriteUInt32BigEndian(_buffer.GetSpan(sizeof(uint)), value);
		_buffer.Advance(sizeof(uint));

		return this;
	}

	/// <summary>Writes a uint64.</summary>
	/// <param name="value">The value.</param>
	/// <returns>This writer.</returns>
	public PeerDataWriter WriteUInt64(ulong value)
	{
		BinaryPrimitives.WriteUInt64BigEndian(_buffer.GetSpan(sizeof(ulong)), value);
		_buffer.Advance(sizeof(ulong));

		return this;
	}

	/// <summary>Writes a string of arbitrary bytes: its length and then the bytes.</summary>
	/// <param name="value">The bytes.</param>
	/// <returns>This writer.</returns>
	public PeerDataWriter WriteString(ReadOnlySpan<byte> value) => WriteUInt32((uint)value.Length).WriteRaw(value);

	/// <summary>Writes a string that holds text, in UTF-8.</summary>
	/// <param name="value">The text.</param>
	/// <returns>This writer.</returns>
	public PeerDataWriter WriteString(string value)
	{
		ArgumentNullException.ThrowIfNull(value);

		return WriteString(Encoding.UTF8.GetBytes(value));
	}

	/// <summary>Writes a name-list: a string of the names joined by commas.</summary>
	/// <param name="names">The names, in order.</param>
	/// <returns>This writer.</returns>
	public PeerDataWriter WriteNameList(params ReadOnlySpan<string> names) => WriteString(string.Join(',', names));

	/// <summary>Writes an mpint: two's complement, most significant byte first, without redundant bytes.</summary>
	/// <param name="value">The value; zero is written as an empty string.</param>
	/// <returns>This writer.</returns>
	public PeerDataWriter WriteMpint(BigInteger value) => WriteString(value.IsZero ? [] : value.ToByteArray(isUnsigned: false, isBigEndian: true));

	/// <summary>Writes bytes as they are.</summary>
	/// <param name="value">The bytes.</param>
	/// <returns>This writer.</returns>
	public PeerDataWriter WriteRaw(ReadOnlySpan<byte> value)
	{
		_buffer.Write(value);

		return this;
	}

	/// <summary>Gets what was written.</summary>
	/// <returns>A copy of the bytes.</returns>
	public byte[] ToArray() => _buffer.WrittenSpan.ToArray();
}
