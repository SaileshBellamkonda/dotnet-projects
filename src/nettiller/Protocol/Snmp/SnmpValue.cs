// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Protocol.Snmp;

/// <summary>The value of a variable: one of the kinds of <see cref="SnmpValueKind"/>.</summary>
/// <param name="Text">The text of the value. A value created from text is an OCTET STRING.</param>
public sealed record SnmpValue(string Text)
{
	/// <summary>Gets the NULL value.</summary>
	/// <value>The value.</value>
	public static SnmpValue Null { get; } = new(string.Empty) { Kind = SnmpValueKind.Null };

	/// <summary>Gets the <c>noSuchObject</c> exception.</summary>
	/// <value>The value.</value>
	public static SnmpValue NoSuchObject { get; } = new(string.Empty) { Kind = SnmpValueKind.NoSuchObject };

	/// <summary>Gets the <c>noSuchInstance</c> exception.</summary>
	/// <value>The value.</value>
	public static SnmpValue NoSuchInstance { get; } = new(string.Empty) { Kind = SnmpValueKind.NoSuchInstance };

	/// <summary>Gets the <c>endOfMibView</c> exception.</summary>
	/// <value>The value.</value>
	public static SnmpValue EndOfMibView { get; } = new(string.Empty) { Kind = SnmpValueKind.EndOfMibView };

	/// <summary>Gets the type of the value.</summary>
	/// <value><see cref="SnmpValueKind.OctetString"/> for a value created from text.</value>
	public SnmpValueKind Kind { get; private init; }

	/// <summary>Gets the number of an INTEGER value.</summary>
	/// <value>0 for another kind.</value>
	public int SignedNumber { get; private init; }

	/// <summary>Gets the number of a Counter32, Gauge32, TimeTicks or Counter64 value.</summary>
	/// <value>0 for another kind.</value>
	public ulong UnsignedNumber { get; private init; }

	/// <summary>Gets the octets of an OCTET STRING, IpAddress, Opaque or unknown value.</summary>
	/// <value>Empty for another kind.</value>
	public ReadOnlyMemory<byte> Octets { get; private init; }

	/// <summary>Gets the identifier of an OBJECT IDENTIFIER value.</summary>
	/// <value><see langword="null"/> for another kind.</value>
	public SnmpOid? Oid { get; private init; }

	/// <summary>Creates an INTEGER value.</summary>
	/// <param name="number">The number.</param>
	/// <returns>The value.</returns>
	public static SnmpValue Integer32(int number) => throw new NotImplementedException();

	/// <summary>Creates an OCTET STRING value from octets.</summary>
	/// <param name="octets">The octets, which are copied.</param>
	/// <returns>The value.</returns>
	public static SnmpValue OctetString(ReadOnlySpan<byte> octets) => throw new NotImplementedException();

	/// <summary>Creates an OBJECT IDENTIFIER value.</summary>
	/// <param name="oid">The identifier.</param>
	/// <returns>The value.</returns>
	public static SnmpValue ObjectIdentifier(SnmpOid oid) => throw new NotImplementedException();

	/// <summary>Creates an IpAddress value.</summary>
	/// <param name="octets">The four octets, in network order.</param>
	/// <returns>The value.</returns>
	public static SnmpValue IpAddress(ReadOnlySpan<byte> octets) => throw new NotImplementedException();

	/// <summary>Creates a Counter32 value.</summary>
	/// <param name="number">The count.</param>
	/// <returns>The value.</returns>
	public static SnmpValue Counter32(uint number) => throw new NotImplementedException();

	/// <summary>Creates a Gauge32 value.</summary>
	/// <param name="number">The gauge.</param>
	/// <returns>The value.</returns>
	public static SnmpValue Gauge32(uint number) => throw new NotImplementedException();

	/// <summary>Creates a TimeTicks value.</summary>
	/// <param name="hundredths">The time in hundredths of a second.</param>
	/// <returns>The value.</returns>
	public static SnmpValue TimeTicks(uint hundredths) => throw new NotImplementedException();

	/// <summary>Creates an Opaque value.</summary>
	/// <param name="octets">The octets, which are copied.</param>
	/// <returns>The value.</returns>
	public static SnmpValue Opaque(ReadOnlySpan<byte> octets) => throw new NotImplementedException();

	/// <summary>Creates a Counter64 value.</summary>
	/// <param name="number">The count.</param>
	/// <returns>The value.</returns>
	public static SnmpValue Counter64(ulong number) => throw new NotImplementedException();

	/// <summary>Formats the octets as hexadecimal text.</summary>
	/// <returns>The text.</returns>
	public string ToHexString() => throw new NotImplementedException();
}
