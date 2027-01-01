// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Protocol.Snmp.Loopback;

/// <summary>
/// An SNMPv3 message with the security parameters of the user-based model (RFC 3412 section 6, RFC 3414 section 2.4), read and written with <see cref="MiniBer"/> only. The reader is strict, so that
/// an untidy message of the manager under test is not answered.
/// </summary>
internal sealed record AgentV3Message
{
	public const byte AUTH = 0x01;

	public const byte PRIV = 0x02;

	public const byte REPORTABLE = 0x04;

	private const byte INTEGER = 0x02;

	private const byte OCTET_STRING = 0x04;

	private const byte SEQUENCE = 0x30;

	public required long MessageId { get; init; }

	public required long MaxSize { get; init; }

	public required byte Flags { get; init; }

	public required byte[] EngineId { get; init; }

	public required long Boots { get; init; }

	public required long Time { get; init; }

	public required byte[] UserName { get; init; }

	public required byte[] Mac { get; init; }

	/// <summary>Gets where the authentication parameters start in the datagram that was read.</summary>
	public int MacOffset { get; init; }

	public required byte[] Salt { get; init; }

	/// <summary>Gets the encoded <c>msgData</c>: the scoped PDU, or the octet string that holds it encrypted.</summary>
	public required byte[] Data { get; init; }

	/// <summary>Reads a datagram.</summary>
	/// <exception cref="FormatException">The datagram is no well-formed version 3 message of the user-based model.</exception>
	public static AgentV3Message Read(ReadOnlySpan<byte> datagram)
	{
		int position = 0;
		Range message = Take(datagram, SEQUENCE, ref position);
		Require(position == datagram.Length);
		position = message.Start.Value;
		Require(MiniBer.ToInteger(datagram[Take(datagram, INTEGER, ref position)]) == 3);
		List<MiniBer.Element> header = MiniBer.Read(datagram[Take(datagram, SEQUENCE, ref position)]);
		Range parameters = Take(datagram, OCTET_STRING, ref position);
		byte[] data = datagram[position..].ToArray();

		// RFC 3412 sections 6 and 7.2: four header fields, at least 484 octets, privacy only with authentication.
		Require(header.Count == 4 && header[2].Content.Length == 1 && MiniBer.ToInteger(header[3].Content) == 3);
		long maxSize = MiniBer.ToInteger(header[1].Content);
		byte flags = header[2].Content[0];
		Require(maxSize >= 484 && (flags & (AUTH | PRIV)) != PRIV);

		int inner = parameters.Start.Value;
		Range sequence = Take(datagram, SEQUENCE, ref inner);
		Require(inner == parameters.End.Value);
		inner = sequence.Start.Value;
		Range engineId = Take(datagram, OCTET_STRING, ref inner);
		Range boots = Take(datagram, INTEGER, ref inner);
		Range time = Take(datagram, INTEGER, ref inner);
		Range userName = Take(datagram, OCTET_STRING, ref inner);
		Range mac = Take(datagram, OCTET_STRING, ref inner);
		Range salt = Take(datagram, OCTET_STRING, ref inner);
		Require(inner == sequence.End.Value);

		return new AgentV3Message
		{
			MessageId = MiniBer.ToInteger(header[0].Content),
			MaxSize = maxSize,
			Flags = flags,
			EngineId = datagram[engineId].ToArray(),
			Boots = MiniBer.ToInteger(datagram[boots]),
			Time = MiniBer.ToInteger(datagram[time]),
			UserName = datagram[userName].ToArray(),
			Mac = datagram[mac].ToArray(),
			MacOffset = mac.Start.Value,
			Salt = datagram[salt].ToArray(),
			Data = data,
		};
	}

	/// <summary>Reads a scoped PDU (RFC 3412 section 6).</summary>
	/// <param name="data">The encoded scoped PDU.</param>
	/// <param name="padding">The number of octets that may follow it; DES leaves up to 7 (RFC 3414 section 8.1.1.3).</param>
	public static (byte[] ContextEngineId, byte[] ContextName, byte[] Pdu) ReadScopedPdu(ReadOnlySpan<byte> data, int padding = 0)
	{
		int position = 0;
		Range scoped = Take(data, SEQUENCE, ref position);
		Require(data.Length - position <= padding);
		position = scoped.Start.Value;
		Range engineId = Take(data, OCTET_STRING, ref position);
		Range contextName = Take(data, OCTET_STRING, ref position);
		return (data[engineId].ToArray(), data[contextName].ToArray(), data[position..scoped.End.Value].ToArray());
	}

	public static byte[] ScopedPdu(ReadOnlySpan<byte> contextEngineId, ReadOnlySpan<byte> contextName, byte[] pdu) =>
		MiniBer.Sequence(MiniBer.OctetString(contextEngineId), MiniBer.OctetString(contextName), pdu);

	public byte[] Encode() => MiniBer.Sequence(
		MiniBer.Integer(3),
		MiniBer.Sequence(MiniBer.Integer(MessageId), MiniBer.Integer(MaxSize), MiniBer.OctetString([Flags]), MiniBer.Integer(3)),
		MiniBer.OctetString(MiniBer.Sequence(
			MiniBer.OctetString(EngineId),
			MiniBer.Integer(Boots),
			MiniBer.Integer(Time),
			MiniBer.OctetString(UserName),
			MiniBer.OctetString(Mac),
			MiniBer.OctetString(Salt))),
		Data);

	// Reads one element with this tag, and returns where its contents lie.
	private static Range Take(ReadOnlySpan<byte> data, byte tag, ref int position)
	{
		(byte found, int length) = MiniBer.Header(data, ref position);
		Require(found == tag);
		Range content = position..(position + length);
		position += length;
		return content;
	}

	private static void Require(bool condition)
	{
		if (!condition)
		{
			throw new FormatException("The message is not one the agent accepts.");
		}
	}
}
