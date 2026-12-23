// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Buffers.Binary;
using System.Net;
using System.Text;

namespace GoldBull.Ssh.Carriers.ProxyProtocol.Doubles;

/// <summary>PROXY protocol headers written octet by octet (sections 2.1 and 2.2 of the specification).</summary>
internal static class ProxyHeader
{
	public const byte LOCAL = 0x20;
	public const byte PROXY = 0x21;
	public const byte TCP4 = 0x11;
	public const byte TCP6 = 0x21;
	public const byte CRC32C_TYPE = 0x03;
	public const byte NOOP_TYPE = 0x04;
	public const byte APPLICATION_TYPE = 0xe0;

	public const string SOURCE = "203.0.113.9";
	public const int SOURCE_PORT = 51000;

	public static byte[] Signature => [0x0d, 0x0a, 0x0d, 0x0a, 0x00, 0x0d, 0x0a, 0x51, 0x55, 0x49, 0x54, 0x0a];

	public static byte[] Version1(string line) => Encoding.ASCII.GetBytes(line + "\r\n");

	public static byte[] Version1() => Version1($"PROXY TCP4 {SOURCE} 10.0.0.9 {SOURCE_PORT} 22");

	/// <summary>Writes a version 2 header whose length is that of the body.</summary>
	public static byte[] Version2(byte command, byte family, params byte[] body) => [.. Fixed(command, family, body.Length), .. body];

	/// <summary>Writes the first 16 octets of a version 2 header.</summary>
	public static byte[] Fixed(byte command, byte family, int length) => [.. Signature, command, family, (byte)(length >> 8), (byte)length];

	public static byte[] Addresses(string source = SOURCE, string destination = "10.0.0.9", int sourcePort = SOURCE_PORT, int destinationPort = 22)
	{
		byte[] ports = new byte[4];
		BinaryPrimitives.WriteUInt16BigEndian(ports, (ushort)sourcePort);
		BinaryPrimitives.WriteUInt16BigEndian(ports.AsSpan(2), (ushort)destinationPort);

		return [.. IPAddress.Parse(source).GetAddressBytes(), .. IPAddress.Parse(destination).GetAddressBytes(), .. ports];
	}

	public static byte[] Tlv(byte type, params byte[] value) => [type, (byte)(value.Length >> 8), (byte)value.Length, .. value];

	/// <summary>
	/// Writes a version 2 header that ends in a CRC32C TLV, with the checksum of the header in it (section 2.2.3), in
	/// network byte order like every other number of the header.
	/// </summary>
	public static byte[] WithChecksum()
	{
		byte[] header = Version2(PROXY, TCP4, [.. Addresses(), .. Tlv(CRC32C_TYPE, new byte[4])]);
		BinaryPrimitives.WriteUInt32BigEndian(header.AsSpan(header.Length - 4), Crc32C(header));

		return header;
	}

	/// <summary>Writes <see cref="WithChecksum"/> with one bit of the checksum turned over.</summary>
	public static byte[] WithWrongChecksum()
	{
		byte[] header = WithChecksum();
		header[^1] ^= 1;

		return header;
	}

	// The Castagnoli polynomial, reflected, as in RFC 4960 appendix B.
	private static uint Crc32C(byte[] data)
	{
		uint crc = uint.MaxValue;

		foreach (byte octet in data)
		{
			crc ^= octet;

			for (int bit = 0; bit < 8; bit++)
			{
				crc = (crc >> 1) ^ (0x82f63b78u & (uint)-(int)(crc & 1));
			}
		}

		return ~crc;
	}
}
