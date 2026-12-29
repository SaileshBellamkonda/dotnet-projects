// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Buffers;
using System.Buffers.Binary;
using System.Text;

namespace GoldBull.Ssh.BouncyCastleAlgorithms;

/// <summary>
/// The <c>string</c> data type of RFC 4251 section 5, which also carries an <c>mpint</c>.
/// </summary>
/// <remarks>
/// <para>
/// Specification: RFC 4251 section 5.
/// </para>
/// </remarks>
internal static class SshData
{
	/// <summary>Encodes strings one after the other.</summary>
	/// <param name="fields">The contents of the strings.</param>
	/// <returns>The encoded strings.</returns>
	public static byte[] Encode(params ReadOnlySpan<ReadOnlyMemory<byte>> fields)
	{
		ArrayBufferWriter<byte> writer = new();
		foreach (ReadOnlyMemory<byte> field in fields)
		{
			BinaryPrimitives.WriteUInt32BigEndian(writer.GetSpan(sizeof(uint)), (uint)field.Length);
			writer.Advance(sizeof(uint));
			writer.Write(field.Span);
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

	/// <summary>Reads the next string of a message of a key exchange.</summary>
	/// <param name="data">The data; advanced past the string.</param>
	/// <returns>A copy of the content.</returns>
	/// <exception cref="SshException">Thrown when the message ends inside a field.</exception>
	public static byte[] ReadRequired(ref ReadOnlySpan<byte> data) =>
		TryRead(ref data, out ReadOnlySpan<byte> value)
			? value.ToArray()
			: throw KeyExchangeFailed("A key exchange message ends inside a field.");

	/// <summary>Creates the exception that fails a key exchange.</summary>
	/// <param name="message">What is wrong, without any secret.</param>
	/// <param name="innerException">The cause, when there is one.</param>
	/// <returns>The exception.</returns>
	public static SshException KeyExchangeFailed(string message, Exception? innerException = null) =>
		new(message, innerException) { DisconnectReason = SshDisconnectReason.KeyExchangeFailed };
}
