// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Buffers;
using System.Buffers.Binary;
using System.Numerics;
using System.Text;

namespace GoldBull.Ssh.Protocol.Packets;

/// <summary>
/// Writes the SSH data types, for the libraries and for a plug-in that encodes messages or blobs of its own.
/// </summary>
/// <remarks>
/// <para>
/// Each call appends to the buffer writer given to the constructor. Numbers are written most significant byte first.
/// </para>
/// <para>
/// Specification: RFC 4251 section 5.
/// </para>
/// </remarks>
public ref struct SshDataWriter
{
	private readonly IBufferWriter<byte> _output;

	/// <summary>Initializes a new instance of the <see cref="SshDataWriter"/> struct.</summary>
	/// <param name="output">Where the bytes go.</param>
	/// <exception cref="ArgumentNullException">Thrown when <paramref name="output"/> is <see langword="null"/>.</exception>
	public SshDataWriter(IBufferWriter<byte> output)
	{
		ArgumentNullException.ThrowIfNull(output);
		_output = output;
	}

	/// <summary>Writes a byte, such as a message number.</summary>
	/// <param name="value">The byte.</param>
	public void WriteByte(byte value)
	{
		_output.GetSpan(sizeof(byte))[0] = value;
		_output.Advance(sizeof(byte));
	}

	/// <summary>Writes a boolean as <c>0</c> or <c>1</c>.</summary>
	/// <param name="value">The value.</param>
	public void WriteBoolean(bool value) => WriteByte(value ? (byte)1 : (byte)0);

	/// <summary>Writes a uint32.</summary>
	/// <param name="value">The value.</param>
	public void WriteUInt32(uint value)
	{
		BinaryPrimitives.WriteUInt32BigEndian(_output.GetSpan(sizeof(uint)), value);
		_output.Advance(sizeof(uint));
	}

	/// <summary>Writes a uint64.</summary>
	/// <param name="value">The value.</param>
	public void WriteUInt64(ulong value)
	{
		BinaryPrimitives.WriteUInt64BigEndian(_output.GetSpan(sizeof(ulong)), value);
		_output.Advance(sizeof(ulong));
	}

	/// <summary>Writes a string of arbitrary bytes: its length and then the bytes.</summary>
	/// <param name="value">The bytes.</param>
	public void WriteString(ReadOnlySpan<byte> value)
	{
		WriteUInt32((uint)value.Length);
		_output.Write(value);
	}

	/// <summary>Writes a string that holds text, in UTF-8.</summary>
	/// <param name="value">The text.</param>
	/// <exception cref="ArgumentNullException">Thrown when <paramref name="value"/> is <see langword="null"/>.</exception>
	public void WriteString(string value)
	{
		ArgumentNullException.ThrowIfNull(value);
		int length = Encoding.UTF8.GetByteCount(value);
		WriteUInt32((uint)length);
		_output.Advance(Encoding.UTF8.GetBytes(value, _output.GetSpan(length)));
	}

	/// <summary>Writes a name-list: the names joined by commas, in US-ASCII.</summary>
	/// <param name="names">The names in order; none writes an empty string.</param>
	/// <exception cref="ArgumentException">Thrown when a name is empty, holds a comma or is not US-ASCII.</exception>
	public void WriteNameList(IReadOnlyList<string> names)
	{
		ArgumentNullException.ThrowIfNull(names);

		foreach (string name in names)
		{
			if (string.IsNullOrEmpty(name) || name.Contains(',', StringComparison.Ordinal) || !Ascii.IsValid(name))
			{
				throw new ArgumentException("A name of a name-list is not empty, holds no comma and is US-ASCII.", nameof(names));
			}
		}

		WriteString(string.Join(',', names));
	}

	/// <summary>Writes an mpint: two's complement without redundant leading bytes, and zero as an empty string.</summary>
	/// <param name="value">The value.</param>
	public void WriteMpint(BigInteger value)
	{
		if (value.IsZero)
		{
			WriteUInt32(0);

			return;
		}

		// The shortest two's complement form, which is what the encoding asks for.
		int length = value.GetByteCount(isUnsigned: false);
		WriteUInt32((uint)length);
		value.TryWriteBytes(_output.GetSpan(length), out int written, isUnsigned: false, isBigEndian: true);
		_output.Advance(written);
	}
}
