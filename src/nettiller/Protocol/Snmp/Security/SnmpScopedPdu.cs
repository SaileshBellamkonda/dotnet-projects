// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Buffers;

using GoldBull.NetTiller.Protocol.Snmp.Codec;

namespace GoldBull.NetTiller.Protocol.Snmp.Security;

/// <summary>A PDU and the context it belongs to (RFC 3412 section 6.8).</summary>
/// <param name="ContextEngineId">The context engine identifier.</param>
/// <param name="ContextName">The context name.</param>
/// <param name="Pdu">The PDU.</param>
internal sealed record SnmpScopedPdu(ReadOnlyMemory<byte> ContextEngineId, ReadOnlyMemory<byte> ContextName, SnmpPdu Pdu)
{
	// The longest SnmpAdminString (RFC 3411 section 5), which a context name is.
	private const int MAX_CONTEXT_NAME = 255;

	/// <summary>Encodes the scoped PDU, which is what privacy encrypts.</summary>
	/// <exception cref="ArgumentNullException"><paramref name="limits"/> is <see langword="null"/>.</exception>
	/// <exception cref="ArgumentException">The PDU is not one version 3 has, or a limit is passed.</exception>
	public byte[] Encode(SnmpLimits limits)
	{
		ArgumentNullException.ThrowIfNull(limits);

		ArrayBufferWriter<byte> output = new();
		BerWriter writer = new(output, limits);
		Write(writer, limits);
		writer.Complete();
		return output.WrittenSpan.ToArray();
	}

	/// <summary>Decodes a decrypted scoped PDU. Octets after it are the padding of the cipher and are ignored (RFC 3414 section 8.1.1.2).</summary>
	/// <exception cref="ArgumentNullException"><paramref name="limits"/> is <see langword="null"/>.</exception>
	/// <exception cref="SnmpDecodeException">The data does not start with a scoped PDU within the limits.</exception>
	public static SnmpScopedPdu Decode(ReadOnlyMemory<byte> data, SnmpLimits limits)
	{
		ArgumentNullException.ThrowIfNull(limits);

		BerReader reader = new(data.Span, limits);
		return Read(ref reader, limits);
	}

	/// <summary>Writes the scoped PDU.</summary>
	internal void Write(BerWriter writer, SnmpLimits limits)
	{
		if (ContextName.Length > MAX_CONTEXT_NAME)
		{
			throw new ArgumentException("The context name is longer than its bound.");
		}

		writer.BeginConstructed(BerTag.SEQUENCE);
		writer.WriteOctets(ContextEngineId.Span);
		writer.WriteOctets(ContextName.Span);
		SnmpPduCodec.Write(writer, Pdu, SnmpVersion.V3, limits);
		writer.EndConstructed();
	}

	/// <summary>Takes a scoped PDU.</summary>
	internal static SnmpScopedPdu Read(ref BerReader reader, SnmpLimits limits)
	{
		BerReader sequence = reader.ReadConstructed(BerTag.SEQUENCE);
		byte[] engineId = sequence.ReadOctets().ToArray();
		ReadOnlySpan<byte> name = sequence.ReadOctets();
		if (name.Length > MAX_CONTEXT_NAME)
		{
			throw new SnmpDecodeException("The context name is longer than its bound.", sequence.Offset);
		}

		byte[] contextName = name.ToArray();
		SnmpPdu pdu = SnmpPduCodec.Read(ref sequence, SnmpVersion.V3, limits);
		sequence.EnsureEnd();

		// A Report names its error counter in a binding (RFC 3412 section 7.1 step 3).
		return pdu.Type == SnmpPduType.Report && pdu.VarBinds.Count == 0
			? throw new SnmpDecodeException("A Report has no binding.", sequence.Offset)
			: new SnmpScopedPdu(engineId, contextName, pdu);
	}
}
