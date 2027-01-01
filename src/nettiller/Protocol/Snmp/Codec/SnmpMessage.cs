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

	// The highest error status of each version (RFC 1157 section 4.1.1, RFC 3416 section 3).
	private const int LAST_STATUS_V1 = 5;

	private const int LAST_STATUS_V2C = 18;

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
		SnmpPdu pdu = DecodePdu(ref message, version, limits);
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
		if (!IsPdu(Pdu.Type, Version) || !IsErrorFields(Pdu.Type, Pdu.ErrorStatus, Pdu.ErrorIndex, Version))
		{
			throw new ArgumentException("The PDU is not one the version has.");
		}

		if (Pdu.VarBinds.Count > limits.MaxVarBinds)
		{
			throw new ArgumentException("The message has more variable bindings than the limit.");
		}

		ArrayBufferWriter<byte> output = new();
		BerWriter writer = new(output, limits);
		writer.BeginConstructed(BerTag.SEQUENCE);
		writer.WriteInteger32(wireVersion);
		writer.WriteOctets(Community.Span);
		writer.BeginConstructed((byte)Pdu.Type);
		writer.WriteInteger32(Pdu.RequestId);
		writer.WriteInteger32(Pdu.ErrorStatus);
		writer.WriteInteger32(Pdu.ErrorIndex);
		writer.BeginConstructed(BerTag.SEQUENCE);
		foreach (SnmpVarBind varBind in Pdu.VarBinds)
		{
			SnmpValue value = varBind.Value ?? SnmpValue.Null;
			if (!IsValue(value.Kind, Version))
			{
				throw new ArgumentException("A value is of a type the version does not have.");
			}

			writer.BeginConstructed(BerTag.SEQUENCE);
			writer.WriteObjectIdentifier(varBind.Oid);
			writer.WriteValue(value);
			writer.EndConstructed();
		}

		writer.EndConstructed();
		writer.EndConstructed();
		writer.EndConstructed();
		writer.Complete();
		return output.WrittenSpan.ToArray();
	}

	private static SnmpPdu DecodePdu(ref BerReader message, SnmpVersion version, SnmpLimits limits)
	{
		SnmpPduType type = (SnmpPduType)message.PeekTag();
		if (!IsPdu(type, version))
		{
			throw new SnmpDecodeException("The PDU type is not one the version has.");
		}

		BerReader pdu = message.ReadConstructed((byte)type);
		int requestId = pdu.ReadInteger32();
		int errorStatus = pdu.ReadInteger32();
		int errorIndex = pdu.ReadInteger32();
		if (!IsErrorFields(type, errorStatus, errorIndex, version))
		{
			throw new SnmpDecodeException("The error status or index is out of range.");
		}

		BerReader list = pdu.ReadConstructed(BerTag.SEQUENCE);
		pdu.EnsureEnd();

		List<SnmpVarBind> varBinds = [];
		while (list.HasData)
		{
			if (varBinds.Count >= limits.MaxVarBinds)
			{
				throw new SnmpDecodeException("The message has more variable bindings than the limit.");
			}

			BerReader binding = list.ReadConstructed(BerTag.SEQUENCE);
			SnmpOid oid = binding.ReadObjectIdentifier();
			SnmpValue value = binding.ReadValue();
			binding.EnsureEnd();
			if (!IsValue(value.Kind, version))
			{
				throw new SnmpDecodeException("A value is of a type the version does not have.");
			}

			varBinds.Add(new SnmpVarBind(oid, value));
		}

		return new SnmpPdu(type, requestId, errorStatus, errorIndex, varBinds);
	}

	// Version 1 has no GetBulk (RFC 1157 section 4.1).
	private static bool IsPdu(SnmpPduType type, SnmpVersion version) =>
		type is SnmpPduType.GetRequest or SnmpPduType.GetNextRequest or SnmpPduType.Response or SnmpPduType.SetRequest
		|| (type == SnmpPduType.GetBulkRequest && version != SnmpVersion.V1);

	// In a GetBulk the two fields are non-repeaters and max-repetitions, which only have to be positive or zero (RFC 3416 section 3).
	private static bool IsErrorFields(SnmpPduType type, int status, int index, SnmpVersion version) =>
		status >= 0
		&& index >= 0
		&& (type == SnmpPduType.GetBulkRequest || status <= (version == SnmpVersion.V1 ? LAST_STATUS_V1 : LAST_STATUS_V2C));

	// The exceptions and Counter64 came with version 2 (RFC 3584 section 4.2).
	private static bool IsValue(SnmpValueKind kind, SnmpVersion version) =>
		version != SnmpVersion.V1 || kind is not (SnmpValueKind.Counter64 or SnmpValueKind.NoSuchObject or SnmpValueKind.NoSuchInstance or SnmpValueKind.EndOfMibView);
}
