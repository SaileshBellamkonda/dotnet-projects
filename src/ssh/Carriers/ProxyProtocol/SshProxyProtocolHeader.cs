// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Buffers;
using System.Buffers.Binary;
using System.Globalization;
using System.Net;
using System.Net.Sockets;
using System.Numerics;
using System.Text;

namespace GoldBull.Ssh.Carriers.ProxyProtocol;

/// <summary>
/// Reads one PROXY protocol header from a stream, and not one octet more.
/// </summary>
/// <remarks>
/// <para>
/// The version 1 line is read an octet at a time, at most 107 of them, and the version 2 header by the length it states,
/// so what follows the header stays in the stream. A version 2 header with a TCP address gives the addresses; every
/// other family or protocol that is assigned leaves those of the connection (section 2.2).
/// </para>
/// <para>
/// The CRC32C value of section 2.2.3 is read in network byte order, like every other number of the header. The
/// specification states no order of its own. It points to RFC 4960 appendix B for the calculation, whose sample code
/// swaps the bytes for SCTP; the other reading, that swapped number in network order, would turn the four octets round.
/// </para>
/// <para>
/// Specification: the PROXY protocol, versions 1 and 2,
/// <see href="https://www.haproxy.org/download/1.8/doc/proxy-protocol.txt"/> sections 2.1 to 2.2.8.
/// </para>
/// </remarks>
internal static class SshProxyProtocolHeader
{
	private const int LINE_LENGTH = 107;
	private const int FIXED_LENGTH = 16;
	private const byte CRC32C_TYPE = 0x03;

	private static readonly SearchValues<char> Ipv6Characters = SearchValues.Create("0123456789abcdefABCDEF:");

	private static ReadOnlySpan<byte> Signature => [0x0d, 0x0a, 0x0d, 0x0a, 0x00, 0x0d, 0x0a, 0x51, 0x55, 0x49, 0x54, 0x0a];

	/// <summary>Reads the header.</summary>
	/// <returns>The addresses of the header, or <see langword="null"/> where those of the connection stay.</returns>
	public static async ValueTask<(IPEndPoint Source, IPEndPoint Destination)?> ReadAsync(
		Stream stream,
		int maximumLength,
		CancellationToken cancellationToken)
	{
		byte[] start = new byte[FIXED_LENGTH];
		await FillAsync(stream, start.AsMemory(0, 1), cancellationToken).ConfigureAwait(false);

		return start[0] switch
		{
			(byte)'P' => await ReadLineAsync(stream, cancellationToken).ConfigureAwait(false),
			0x0d => await ReadBinaryAsync(stream, start, maximumLength, cancellationToken).ConfigureAwait(false),
			_ => throw Refused(SshProxyProtocolRefusal.NoHeader),
		};
	}

	private static SshProxyProtocolException Refused(SshProxyProtocolRefusal reason) => SshProxyProtocolCarrierLayer.Refused(reason);

	private static async ValueTask FillAsync(Stream stream, Memory<byte> buffer, CancellationToken cancellationToken)
	{
		int read = await stream.ReadAtLeastAsync(buffer, buffer.Length, throwOnEndOfStream: false, cancellationToken).ConfigureAwait(false);

		if (read < buffer.Length)
		{
			throw Refused(SshProxyProtocolRefusal.Incomplete);
		}
	}

	private static async ValueTask<(IPEndPoint, IPEndPoint)?> ReadLineAsync(Stream stream, CancellationToken cancellationToken)
	{
		byte[] line = new byte[LINE_LENGTH];
		line[0] = (byte)'P';

		for (int length = 1; length < LINE_LENGTH; length++)
		{
			await FillAsync(stream, line.AsMemory(length, 1), cancellationToken).ConfigureAwait(false);
			byte octet = line[length];

			if (length < 6 && octet != "PROXY "u8[length])
			{
				throw Refused(SshProxyProtocolRefusal.NoHeader);
			}

			// Only the two together end the line, and neither is part of it (section 2.1).
			if ((line[length - 1] == '\r') != (octet == '\n'))
			{
				throw Refused(SshProxyProtocolRefusal.Malformed);
			}

			if (octet == '\n')
			{
				return ParseLine(Encoding.Latin1.GetString(line, 0, length - 1));
			}
		}

		throw Refused(SshProxyProtocolRefusal.TooLong);
	}

	private static (IPEndPoint, IPEndPoint)? ParseLine(string line)
	{
		// What follows UNKNOWN is not looked at.
		if (line is "PROXY UNKNOWN" || line.StartsWith("PROXY UNKNOWN ", StringComparison.Ordinal))
		{
			return null;
		}

		string[] parts = line.Split(' ');

		if (parts.Length != 6 || parts[1] is not ("TCP4" or "TCP6"))
		{
			throw Refused(SshProxyProtocolRefusal.Malformed);
		}

		bool v6 = parts[1] == "TCP6";

		return (
			new IPEndPoint(ParseAddress(parts[2], v6), ParsePort(parts[4])),
			new IPEndPoint(ParseAddress(parts[3], v6), ParsePort(parts[5])));
	}

	// The platform parser also takes short, octal and hexadecimal forms, which the line does not allow.
	private static IPAddress ParseAddress(string text, bool v6)
	{
		if (v6)
		{
			return !text.AsSpan().ContainsAnyExcept(Ipv6Characters)
				&& text.Split(':').All(static group => group.Length <= 4)
				&& IPAddress.TryParse(text, out IPAddress? address)
				&& address.AddressFamily == AddressFamily.InterNetworkV6
					? address
					: throw Refused(SshProxyProtocolRefusal.Malformed);
		}

		string[] parts = text.Split('.');

		return parts.Length == 4
			? new IPAddress([.. parts.Select(static part => (byte)ParseNumber(part, 255))])
			: throw Refused(SshProxyProtocolRefusal.Malformed);
	}

	private static int ParsePort(string text) => ParseNumber(text, IPEndPoint.MaxPort);

	private static int ParseNumber(string text, int maximum) =>
		text.Length is > 0 and <= 5
		&& (text.Length == 1 || text[0] != '0')
		&& int.TryParse(text, NumberStyles.None, CultureInfo.InvariantCulture, out int value)
		&& value <= maximum
			? value
			: throw Refused(SshProxyProtocolRefusal.Malformed);

	private static async ValueTask<(IPEndPoint, IPEndPoint)?> ReadBinaryAsync(
		Stream stream,
		byte[] start,
		int maximumLength,
		CancellationToken cancellationToken)
	{
		await FillAsync(stream, start.AsMemory(1), cancellationToken).ConfigureAwait(false);

		if (!start.AsSpan().StartsWith(Signature))
		{
			throw Refused(SshProxyProtocolRefusal.NoHeader);
		}

		int version = start[12] >> 4;
		int command = start[12] & 0x0f;
		int family = start[13] >> 4;
		int transport = start[13] & 0x0f;
		int length = BinaryPrimitives.ReadUInt16BigEndian(start.AsSpan(14));

		if (version != 2)
		{
			throw Refused(SshProxyProtocolRefusal.Malformed);
		}

		if (command > 1)
		{
			throw Refused(SshProxyProtocolRefusal.UnknownCommand);
		}

		bool relayed = command == 1;

		// The family of a LOCAL connection is ignored.
		if (relayed && (family > 3 || transport > 2))
		{
			throw Refused(SshProxyProtocolRefusal.UnknownFamilyOrProtocol);
		}

		if (length > maximumLength)
		{
			throw Refused(SshProxyProtocolRefusal.TooLong);
		}

		byte[] body = new byte[length];
		await FillAsync(stream, body, cancellationToken).ConfigureAwait(false);
		int addresses = family switch { 1 => 12, 2 => 36, 3 => 216, _ => 0 };

		if (relayed && length < addresses)
		{
			throw Refused(SshProxyProtocolRefusal.Malformed);
		}

		// Where the family is not known, neither is where the vectors begin.
		if (addresses > 0 && length >= addresses)
		{
			CheckVectors(start, body, addresses);
		}

		if (!relayed || transport != 1 || family is not (1 or 2))
		{
			return null;
		}

		int size = family == 1 ? 4 : 16;
		ReadOnlySpan<byte> ports = body.AsSpan(2 * size, 4);

		return (
			new IPEndPoint(new IPAddress(body.AsSpan(0, size)), BinaryPrimitives.ReadUInt16BigEndian(ports)),
			new IPEndPoint(new IPAddress(body.AsSpan(size, size)), BinaryPrimitives.ReadUInt16BigEndian(ports[2..])));
	}

	// Each vector is a type, a length of two octets and that many octets (section 2.2).
	private static void CheckVectors(ReadOnlySpan<byte> start, Span<byte> body, int offset)
	{
		int checksum = -1;

		while (offset < body.Length)
		{
			if (body.Length - offset < 3)
			{
				throw Refused(SshProxyProtocolRefusal.Malformed);
			}

			int length = BinaryPrimitives.ReadUInt16BigEndian(body[(offset + 1)..]);

			if (length > body.Length - offset - 3)
			{
				throw Refused(SshProxyProtocolRefusal.Malformed);
			}

			if (body[offset] == CRC32C_TYPE)
			{
				// Two would leave open which one the other was computed with.
				if (length != 4 || checksum >= 0)
				{
					throw Refused(SshProxyProtocolRefusal.Malformed);
				}

				checksum = offset + 3;
			}

			offset += 3 + length;
		}

		if (checksum < 0)
		{
			return;
		}

		uint stated = BinaryPrimitives.ReadUInt32BigEndian(body[checksum..]);
		body.Slice(checksum, 4).Clear();

		if (~Crc32C(Crc32C(uint.MaxValue, start), body) != stated)
		{
			throw Refused(SshProxyProtocolRefusal.ChecksumMismatch);
		}
	}

	private static uint Crc32C(uint crc, ReadOnlySpan<byte> data)
	{
		foreach (byte octet in data)
		{
			crc = BitOperations.Crc32C(crc, octet);
		}

		return crc;
	}
}
