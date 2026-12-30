// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Buffers;
using System.Buffers.Binary;
using System.Text;

using Org.BouncyCastle.Math;

namespace GoldBull.Ssh.Algorithms.BouncyCastle;

/// <summary>
/// Writes and reads the <c>uint32</c>, <c>string</c> and <c>mpint</c> fields of a key exchange or key blob.
/// </summary>
/// <remarks>
/// <para>
/// Specification: RFC 4251 section 5.
/// </para>
/// </remarks>
internal static class SshExchangeData
{
	/// <summary>Writes one <c>uint32</c>.</summary>
	/// <param name="writer">The destination.</param>
	/// <param name="value">The value.</param>
	public static void WriteUInt32(ArrayBufferWriter<byte> writer, uint value)
	{
		BinaryPrimitives.WriteUInt32BigEndian(writer.GetSpan(sizeof(uint)), value);
		writer.Advance(sizeof(uint));
	}

	/// <summary>Writes one <c>string</c>.</summary>
	/// <param name="writer">The destination.</param>
	/// <param name="value">The content.</param>
	public static void WriteString(ArrayBufferWriter<byte> writer, ReadOnlySpan<byte> value)
	{
		WriteUInt32(writer, (uint)value.Length);
		writer.Write(value);
	}

	/// <summary>Writes one positive <c>mpint</c>.</summary>
	/// <param name="writer">The destination.</param>
	/// <param name="value">A positive number.</param>
	public static void WriteMpint(ArrayBufferWriter<byte> writer, BigInteger value) => WriteString(writer, value.ToByteArray());

	/// <summary>Encodes strings one after the other.</summary>
	/// <param name="fields">The contents of the strings.</param>
	/// <returns>The encoded strings.</returns>
	public static byte[] Strings(params ReadOnlySpan<ReadOnlyMemory<byte>> fields)
	{
		ArrayBufferWriter<byte> writer = new();
		foreach (ReadOnlyMemory<byte> field in fields)
		{
			WriteString(writer, field.Span);
		}

		return writer.WrittenSpan.ToArray();
	}

	/// <summary>Encodes a name as the content of a string.</summary>
	/// <param name="name">A US-ASCII name.</param>
	/// <returns>The bytes.</returns>
	public static byte[] Name(string name) => Encoding.ASCII.GetBytes(name);

	/// <summary>Reads one string.</summary>
	/// <param name="data">The data; advanced past the string.</param>
	/// <param name="value">The content of the string.</param>
	/// <returns><see langword="false"/> when the data does not hold a whole string.</returns>
	public static bool TryRead(ref ReadOnlySpan<byte> data, out ReadOnlySpan<byte> value)
	{
		value = default;
		if (!BinaryPrimitives.TryReadUInt32BigEndian(data, out uint length) || length > data.Length - sizeof(uint))
		{
			return false;
		}

		value = data.Slice(sizeof(uint), (int)length);
		data = data[(sizeof(uint) + (int)length)..];
		return true;
	}

	/// <summary>Reads the next string of a key exchange message.</summary>
	/// <param name="data">The data; advanced past the string.</param>
	/// <returns>A copy of the content.</returns>
	/// <exception cref="SshException">Thrown when the message ends inside a field.</exception>
	public static byte[] ReadString(ref ReadOnlySpan<byte> data) =>
		TryRead(ref data, out ReadOnlySpan<byte> value)
			? value.ToArray()
			: throw Failed("A key exchange message ends inside a field.");

	/// <summary>Reads the next <c>uint32</c> of a key exchange message.</summary>
	/// <param name="data">The data; advanced past the value.</param>
	/// <returns>The value.</returns>
	/// <exception cref="SshException">Thrown when the message ends inside the field.</exception>
	public static uint ReadUInt32(ref ReadOnlySpan<byte> data)
	{
		if (!BinaryPrimitives.TryReadUInt32BigEndian(data, out uint value))
		{
			throw Failed("A key exchange message ends inside a field.");
		}

		data = data[sizeof(uint)..];
		return value;
	}

	/// <summary>Reads the next <c>mpint</c> of a key exchange message.</summary>
	/// <param name="data">The data; advanced past the value.</param>
	/// <param name="maximumBits">The largest number of bits the value can have.</param>
	/// <returns>The value, which can be zero or negative; the caller judges its range.</returns>
	/// <exception cref="SshException">Thrown when the field is cut off, too long or has unneeded leading bytes.</exception>
	public static BigInteger ReadMpint(ref ReadOnlySpan<byte> data, int maximumBits)
	{
		byte[] content = ReadString(ref data);

		// A positive number of the largest size takes one byte more for its sign. Judged before the number is made.
		if (content.Length > (maximumBits / 8) + 1)
		{
			throw Failed("A number of the key exchange is too large.");
		}

		if (content.Length == 0)
		{
			return BigInteger.Zero;
		}

		BigInteger value = new(content);
		return content.AsSpan().SequenceEqual(value.ToByteArray()) ? value : throw Failed("A number of the key exchange has unneeded leading bytes.");
	}

	/// <summary>Fails when a message has bytes after its last field.</summary>
	/// <param name="rest">What is left of the message.</param>
	/// <exception cref="SshException">Thrown when something is left.</exception>
	public static void RequireEnd(ReadOnlySpan<byte> rest)
	{
		if (!rest.IsEmpty)
		{
			throw Failed("The message is longer than its fields.");
		}
	}

	/// <summary>Fails when a message has another number than the one that is due.</summary>
	/// <param name="message">The message.</param>
	/// <param name="number">The number that is due.</param>
	/// <returns>The body.</returns>
	/// <exception cref="SshException">Thrown when the number differs.</exception>
	public static ReadOnlySpan<byte> Body(SshMessage message, byte number) =>
		message.Number == number ? message.Body.Span : throw Failed("A key exchange message came out of order.");

	/// <summary>Creates the exception that fails a key exchange.</summary>
	/// <param name="message">What is wrong, without any secret.</param>
	/// <param name="innerException">The cause, when there is one.</param>
	/// <returns>The exception.</returns>
	public static SshException Failed(string message, Exception? innerException = null) =>
		new(message, innerException) { DisconnectReason = SshDisconnectReason.KeyExchangeFailed };
}
