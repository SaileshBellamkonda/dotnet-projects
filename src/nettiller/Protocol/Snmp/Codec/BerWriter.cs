// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Buffers;

namespace GoldBull.NetTiller.Protocol.Snmp.Codec;

/// <summary>Writes BER with definite, minimal lengths into an output, within <see cref="SnmpLimits"/>.</summary>
internal sealed class BerWriter
{
	/// <summary>Initializes a writer into the output.</summary>
	public BerWriter(IBufferWriter<byte> output, SnmpLimits limits) => throw new NotImplementedException();

	/// <summary>Opens a constructed element; the matching <see cref="EndConstructed"/> closes it.</summary>
	public void BeginConstructed(byte tag) => throw new NotImplementedException();

	/// <summary>Closes the innermost constructed element.</summary>
	public void EndConstructed() => throw new NotImplementedException();

	/// <summary>Writes a signed 32-bit integer.</summary>
	public void WriteInteger32(int number, byte tag = BerTag.INTEGER) => throw new NotImplementedException();

	/// <summary>Writes an unsigned integer of up to 64 bits.</summary>
	public void WriteUnsigned(ulong number, byte tag) => throw new NotImplementedException();

	/// <summary>Writes a string of octets.</summary>
	public void WriteOctets(ReadOnlySpan<byte> octets, byte tag = BerTag.OCTET_STRING) => throw new NotImplementedException();

	/// <summary>Writes an element that has no contents.</summary>
	public void WriteNull(byte tag = BerTag.NULL) => throw new NotImplementedException();

	/// <summary>Writes an object identifier.</summary>
	public void WriteObjectIdentifier(SnmpOid oid, byte tag = BerTag.OBJECT_IDENTIFIER) => throw new NotImplementedException();

	/// <summary>Puts the message into the output, and refuses one over the size limit.</summary>
	public void Complete() => throw new NotImplementedException();
}
