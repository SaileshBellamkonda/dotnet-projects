// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Protocol.Snmp.Codec;

/// <summary>Reads and writes the PDU of a message of any version (RFC 1157 section 4.1, RFC 3416 section 3).</summary>
internal static class SnmpPduCodec
{
	// The highest error status of each version (RFC 1157 section 4.1.1, RFC 3416 section 3).
	private const int LAST_STATUS_V1 = 5;

	private const int LAST_STATUS = 18;

	/// <summary>Writes a PDU.</summary>
	/// <exception cref="ArgumentException">The PDU is not one the version has, or it is over a limit.</exception>
	public static void Write(BerWriter writer, SnmpPdu pdu, SnmpVersion version, SnmpLimits limits)
	{
		ArgumentNullException.ThrowIfNull(writer);
		ArgumentNullException.ThrowIfNull(pdu);
		ArgumentNullException.ThrowIfNull(limits);

		if (!IsPdu(pdu.Type, version) || !IsErrorFields(pdu.Type, pdu.ErrorStatus, pdu.ErrorIndex, version))
		{
			throw new ArgumentException("The PDU is not one the version has.");
		}

		if (pdu.VarBinds.Count > limits.MaxVarBinds)
		{
			throw new ArgumentException("The message has more variable bindings than the limit.");
		}

		writer.BeginConstructed((byte)pdu.Type);
		writer.WriteInteger32(pdu.RequestId);
		writer.WriteInteger32(pdu.ErrorStatus);
		writer.WriteInteger32(pdu.ErrorIndex);
		writer.BeginConstructed(BerTag.SEQUENCE);
		foreach (SnmpVarBind varBind in pdu.VarBinds)
		{
			SnmpValue value = varBind.Value ?? SnmpValue.Null;
			if (!IsValue(value.Kind, version))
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
	}

	/// <summary>Takes a PDU. The bindings are counted as they are read, so that no more than <see cref="SnmpLimits.MaxVarBinds"/> are built.</summary>
	/// <exception cref="SnmpDecodeException">The element is not a PDU of the version within the limits.</exception>
	public static SnmpPdu Read(ref BerReader message, SnmpVersion version, SnmpLimits limits)
	{
		ArgumentNullException.ThrowIfNull(limits);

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

	// Version 1 has no GetBulk (RFC 1157 section 4.1), and only version 3 expects a Report (RFC 3412 section 7.1).
	private static bool IsPdu(SnmpPduType type, SnmpVersion version) => type switch
	{
		SnmpPduType.GetRequest or SnmpPduType.GetNextRequest or SnmpPduType.Response or SnmpPduType.SetRequest => true,
		SnmpPduType.GetBulkRequest => version != SnmpVersion.V1,
		SnmpPduType.Report => version == SnmpVersion.V3,
		_ => false,
	};

	// In a GetBulk the two fields are non-repeaters and max-repetitions, which only have to be positive or zero (RFC 3416 section 3).
	private static bool IsErrorFields(SnmpPduType type, int status, int index, SnmpVersion version) =>
		status >= 0
		&& index >= 0
		&& (type == SnmpPduType.GetBulkRequest || status <= (version == SnmpVersion.V1 ? LAST_STATUS_V1 : LAST_STATUS));

	// The exceptions and Counter64 came with version 2 (RFC 3584 section 4.2).
	private static bool IsValue(SnmpValueKind kind, SnmpVersion version) =>
		version != SnmpVersion.V1 || kind is not (SnmpValueKind.Counter64 or SnmpValueKind.NoSuchObject or SnmpValueKind.NoSuchInstance or SnmpValueKind.EndOfMibView);
}
