// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Protocol.Snmp.Codec;

/// <summary>Reads BER with definite lengths from a datagram, within <see cref="SnmpLimits"/> (RFC 3417 section 8, X.690 section 8).</summary>
internal ref struct BerReader
{
	/// <summary>Initializes a reader over the data.</summary>
	public BerReader(ReadOnlySpan<byte> data, SnmpLimits limits) => throw new NotImplementedException();

	/// <summary>Gets a value indicating whether an element is left.</summary>
	public readonly bool HasData { get; }

	/// <summary>Reads the tag of the next element without taking it.</summary>
	public byte PeekTag() => throw new NotImplementedException();

	/// <summary>Takes a constructed element and returns a reader over its contents.</summary>
	public BerReader ReadConstructed(byte tag) => throw new NotImplementedException();

	/// <summary>Takes a signed 32-bit integer.</summary>
	public int ReadInteger32(byte tag = BerTag.INTEGER) => throw new NotImplementedException();

	/// <summary>Takes an unsigned 32-bit integer.</summary>
	public uint ReadUnsigned32(byte tag) => throw new NotImplementedException();

	/// <summary>Takes an unsigned 64-bit integer.</summary>
	public ulong ReadUnsigned64(byte tag = BerTag.COUNTER64) => throw new NotImplementedException();

	/// <summary>Takes a string of octets as a slice of the input.</summary>
	public ReadOnlySpan<byte> ReadOctets(byte tag = BerTag.OCTET_STRING) => throw new NotImplementedException();

	/// <summary>Takes an element that has no contents.</summary>
	public void ReadNull(byte tag = BerTag.NULL) => throw new NotImplementedException();

	/// <summary>Takes an object identifier.</summary>
	public SnmpOid ReadObjectIdentifier(byte tag = BerTag.OBJECT_IDENTIFIER) => throw new NotImplementedException();

	/// <summary>Refuses anything that is left.</summary>
	public void EnsureEnd() => throw new NotImplementedException();
}
