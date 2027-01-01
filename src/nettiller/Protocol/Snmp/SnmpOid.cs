// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Protocol.Snmp;

/// <summary>An object identifier, in dotted text such as <c>1.3.6.1.2.1.1.3.0</c>.</summary>
/// <param name="Value">The dotted text.</param>
public sealed record SnmpOid(string Value) : IComparable<SnmpOid>
{
	/// <summary>Creates an identifier from its sub-identifiers.</summary>
	/// <param name="arcs">The sub-identifiers, which are copied.</param>
	/// <returns>The identifier.</returns>
	public static SnmpOid FromArcs(ReadOnlySpan<uint> arcs) => throw new NotImplementedException();

	/// <summary>Compares identifiers in the lexicographic order of their sub-identifiers, which is the order a walk follows.</summary>
	/// <param name="other">The identifier to compare with.</param>
	/// <returns>A negative number, zero or a positive number as this identifier sorts before, with or after <paramref name="other"/>.</returns>
	public int CompareTo(SnmpOid? other) => throw new NotImplementedException();

	/// <summary>Tells whether this identifier is the prefix itself or lies below it.</summary>
	/// <param name="prefix">The prefix.</param>
	/// <returns><see langword="true"/> when every sub-identifier of <paramref name="prefix"/> leads this identifier.</returns>
	public bool StartsWith(SnmpOid prefix) => throw new NotImplementedException();

	/// <summary>Compares two identifiers as <see cref="CompareTo"/> does.</summary>
	/// <param name="left">The first identifier.</param>
	/// <param name="right">The second identifier.</param>
	/// <returns><see langword="true"/> when <paramref name="left"/> sorts before <paramref name="right"/>.</returns>
	public static bool operator <(SnmpOid? left, SnmpOid? right) => Comparer<SnmpOid>.Default.Compare(left, right) < 0;

	/// <summary>Compares two identifiers as <see cref="CompareTo"/> does.</summary>
	/// <param name="left">The first identifier.</param>
	/// <param name="right">The second identifier.</param>
	/// <returns><see langword="true"/> when <paramref name="left"/> does not sort after <paramref name="right"/>.</returns>
	public static bool operator <=(SnmpOid? left, SnmpOid? right) => Comparer<SnmpOid>.Default.Compare(left, right) <= 0;

	/// <summary>Compares two identifiers as <see cref="CompareTo"/> does.</summary>
	/// <param name="left">The first identifier.</param>
	/// <param name="right">The second identifier.</param>
	/// <returns><see langword="true"/> when <paramref name="left"/> sorts after <paramref name="right"/>.</returns>
	public static bool operator >(SnmpOid? left, SnmpOid? right) => Comparer<SnmpOid>.Default.Compare(left, right) > 0;

	/// <summary>Compares two identifiers as <see cref="CompareTo"/> does.</summary>
	/// <param name="left">The first identifier.</param>
	/// <param name="right">The second identifier.</param>
	/// <returns><see langword="true"/> when <paramref name="left"/> does not sort before <paramref name="right"/>.</returns>
	public static bool operator >=(SnmpOid? left, SnmpOid? right) => Comparer<SnmpOid>.Default.Compare(left, right) >= 0;
}
