// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Buffers;
using System.Diagnostics;

namespace GoldBull.NetTiller.Protocol.Snmp.Codec;

/// <summary>A v1 or v2c message (RFC 1157 section 4, RFC 1901 section 3). It is no record, so that no generated text holds the community.</summary>
/// <param name="version">The version.</param>
/// <param name="community">The community, which is a secret.</param>
/// <param name="pdu">The PDU.</param>
[DebuggerDisplay("SnmpMessage")]
internal sealed class SnmpMessage(SnmpVersion version, ReadOnlyMemory<byte> community, SnmpPdu pdu)
{
	public SnmpVersion Version { get; } = version;

	public ReadOnlyMemory<byte> Community { get; } = community;

	public SnmpPdu Pdu { get; } = pdu;

	// What the version field holds (RFC 1157 section 4, RFC 1901 section 3).
	private const int WIRE_V1 = 0;

	private const int WIRE_V2C = 1;

	/// <summary>Decodes a datagram.</summary>
	/// <remarks>
	/// The bindings are counted as they are read, so that no more than <see cref="SnmpLimits.MaxVarBinds"/> are built. Whether a response has the bindings of its request is not judged here. The PDUs of
	/// notifications and reports are refused, as the package asks for none.
	/// </remarks>
	/// <exception cref="ArgumentNullException"><paramref name="limits"/> is <see langword="null"/>.</exception>
	/// <exception cref="SnmpDecodeException">The datagram is not a version 1 or 2c message within the limits.</exception>
	public static SnmpMessage Decode(ReadOnlyMemory<byte> datagram, SnmpLimits limits)
	{
		ArgumentNullException.ThrowIfNull(limits);

		BerReader outer = new(datagram.Span, limits);
		BerReader message = outer.ReadConstructed(BerTag.SEQUENCE);
		outer.EnsureEnd();

		SnmpVersion version = message.ReadInteger32() switch
		{
			WIRE_V1 => SnmpVersion.V1,
			WIRE_V2C => SnmpVersion.V2c,
			_ => throw new SnmpDecodeException("The version is not 1 or 2c."),
		};
		byte[] community = message.ReadOctets().ToArray();
		SnmpPdu pdu = SnmpPduCodec.Read(ref message, version, limits);
		message.EnsureEnd();

		return new SnmpMessage(version, community, pdu);
	}

	/// <summary>Encodes the message.</summary>
	/// <exception cref="ArgumentNullException"><paramref name="limits"/> is <see langword="null"/>.</exception>
	/// <exception cref="ArgumentException">The message is not one its version has, or it is over a limit.</exception>
	public byte[] Encode(SnmpLimits limits)
	{
		ArgumentNullException.ThrowIfNull(limits);

		int wireVersion = Version switch
		{
			SnmpVersion.V1 => WIRE_V1,
			SnmpVersion.V2c => WIRE_V2C,
			_ => throw new ArgumentException("This message is of version 1 or 2c."),
		};
		ArrayBufferWriter<byte> output = new();
		BerWriter writer = new(output, limits);
		writer.BeginConstructed(BerTag.SEQUENCE);
		writer.WriteInteger32(wireVersion);
		writer.WriteOctets(Community.Span);
		SnmpPduCodec.Write(writer, Pdu, Version, limits);
		writer.EndConstructed();
		writer.Complete();
		return output.WrittenSpan.ToArray();
	}
}
