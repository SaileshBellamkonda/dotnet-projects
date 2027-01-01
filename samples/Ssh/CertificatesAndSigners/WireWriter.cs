// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Buffers;
using System.Buffers.Binary;
using System.Text;

namespace GoldBull.Ssh.CertificatesAndSigners;

/// <summary>
/// Writes the data types of RFC 4251 section 5.
/// </summary>
internal sealed class WireWriter
{
	private readonly ArrayBufferWriter<byte> _data = new();

	/// <summary>Writes bytes as they are.</summary>
	/// <param name="value">The bytes.</param>
	/// <returns>This writer.</returns>
	public WireWriter Raw(ReadOnlySpan<byte> value)
	{
		_data.Write(value);

		return this;
	}

	/// <summary>Writes a <c>uint32</c>.</summary>
	/// <param name="value">The number.</param>
	/// <returns>This writer.</returns>
	public WireWriter UInt32(uint value)
	{
		Span<byte> bytes = stackalloc byte[sizeof(uint)];
		BinaryPrimitives.WriteUInt32BigEndian(bytes, value);

		return Raw(bytes);
	}

	/// <summary>Writes a <c>uint64</c>.</summary>
	/// <param name="value">The number.</param>
	/// <returns>This writer.</returns>
	public WireWriter UInt64(ulong value)
	{
		Span<byte> bytes = stackalloc byte[sizeof(ulong)];
		BinaryPrimitives.WriteUInt64BigEndian(bytes, value);

		return Raw(bytes);
	}

	/// <summary>Writes a <c>string</c> of bytes: the length and then the bytes.</summary>
	/// <param name="value">The bytes.</param>
	/// <returns>This writer.</returns>
	public WireWriter Bytes(ReadOnlySpan<byte> value) => UInt32((uint)value.Length).Raw(value);

	/// <summary>Writes a <c>string</c> of text.</summary>
	/// <param name="value">The text.</param>
	/// <returns>This writer.</returns>
	public WireWriter Text(string value) => Bytes(Encoding.UTF8.GetBytes(value));

	/// <summary>Writes a positive <c>mpint</c>.</summary>
	/// <param name="value">The magnitude, most significant byte first.</param>
	/// <returns>This writer.</returns>
	public WireWriter Number(ReadOnlySpan<byte> value)
	{
		ReadOnlySpan<byte> digits = value.TrimStart((byte)0);
		bool sign = digits.Length > 0 && digits[0] >= 0x80;
		UInt32((uint)(digits.Length + (sign ? 1 : 0)));

		return (sign ? Raw([0]) : this).Raw(digits);
	}

	/// <summary>Gets what has been written.</summary>
	/// <returns>A copy of the bytes.</returns>
	public byte[] ToArray() => _data.WrittenSpan.ToArray();
}
