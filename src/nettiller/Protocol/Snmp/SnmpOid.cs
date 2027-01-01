// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Globalization;

namespace GoldBull.NetTiller.Protocol.Snmp;

/// <summary>An object identifier, such as <c>1.3.6.1.2.1.1.3.0</c>.</summary>
/// <remarks>
/// It has 2 to 128 sub-identifiers of at most 4294967295 (RFC 2578 section 3.5). The first is 0, 1 or 2, and the second is below 40 unless the first is 2. The first two travel as one sub-identifier (X.690 section
/// 8.19.4), so their combination must fit too.
/// </remarks>
public sealed record SnmpOid : IComparable<SnmpOid>
{
	// RFC 2578 section 3.5.
	internal const int MAX_ARCS = 128;

	private readonly uint[] _arcs;

	/// <summary>Initializes an identifier from dotted text.</summary>
	/// <param name="value">The dotted text.</param>
	/// <exception cref="ArgumentNullException"><paramref name="value"/> is <see langword="null"/>.</exception>
	/// <exception cref="ArgumentException"><paramref name="value"/> is not an object identifier.</exception>
	public SnmpOid(string value)
	{
		ArgumentNullException.ThrowIfNull(value);

		// One part more than the limit, so that a hostile text is not split into more.
		string[] parts = value.Split('.', MAX_ARCS + 1);
		if (parts.Length is < 2 or > MAX_ARCS)
		{
			throw Invalid(nameof(value));
		}

		_arcs = new uint[parts.Length];
		for (int i = 0; i < parts.Length; i++)
		{
			if (!uint.TryParse(parts[i], NumberStyles.None, CultureInfo.InvariantCulture, out _arcs[i]))
			{
				throw Invalid(nameof(value));
			}
		}

		Value = Dotted(_arcs, nameof(value));
	}

	private SnmpOid(uint[] arcs)
	{
		_arcs = arcs;
		Value = Dotted(arcs, nameof(arcs));
	}

	/// <summary>Gets the dotted text.</summary>
	/// <value>The sub-identifiers without leading zeros, separated by dots.</value>
	public string Value { get; }

	/// <summary>Gets the sub-identifiers.</summary>
	/// <value>The sub-identifiers, first to last.</value>
	public ReadOnlyMemory<uint> Arcs => _arcs;

	/// <summary>Creates an identifier from its sub-identifiers.</summary>
	/// <param name="arcs">The sub-identifiers, which are copied.</param>
	/// <returns>The identifier.</returns>
	/// <exception cref="ArgumentException"><paramref name="arcs"/> is not an object identifier.</exception>
	public static SnmpOid FromArcs(ReadOnlySpan<uint> arcs) => arcs.Length is < 2 or > MAX_ARCS ? throw Invalid(nameof(arcs)) : new SnmpOid(arcs.ToArray());

	/// <summary>Compares identifiers in the lexicographic order of their sub-identifiers, which is the order a walk follows.</summary>
	/// <param name="other">The identifier to compare with.</param>
	/// <returns>A negative number, zero or a positive number as this identifier sorts before, with or after <paramref name="other"/>.</returns>
	public int CompareTo(SnmpOid? other) => other is null ? 1 : _arcs.AsSpan().SequenceCompareTo(other._arcs);

	/// <summary>Tells whether this identifier is the prefix itself or lies below it.</summary>
	/// <param name="prefix">The prefix.</param>
	/// <returns><see langword="true"/> when every sub-identifier of <paramref name="prefix"/> leads this identifier.</returns>
	/// <exception cref="ArgumentNullException"><paramref name="prefix"/> is <see langword="null"/>.</exception>
	public bool StartsWith(SnmpOid prefix)
	{
		ArgumentNullException.ThrowIfNull(prefix);

		return _arcs.AsSpan().StartsWith(prefix._arcs);
	}

	/// <summary>Tells whether the identifiers have the same sub-identifiers.</summary>
	/// <param name="other">The identifier to compare with.</param>
	/// <returns><see langword="true"/> when they do.</returns>
	public bool Equals(SnmpOid? other) => other is not null && _arcs.AsSpan().SequenceEqual(other._arcs);

	/// <inheritdoc/>
	public override int GetHashCode() => string.GetHashCode(Value, StringComparison.Ordinal);

	/// <summary>Gets the dotted text.</summary>
	/// <returns><see cref="Value"/>.</returns>
	public override string ToString() => Value;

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

	private static ArgumentException Invalid(string parameter) => new("The object identifier is not valid.", parameter);

	// Checks the bounds of the first two arcs and gives the text.
	private static string Dotted(uint[] arcs, string parameter) =>
		arcs[0] > 2 || (arcs[0] < 2 && arcs[1] >= 40) || (arcs[0] * 40UL) + arcs[1] > uint.MaxValue ? throw Invalid(parameter) : string.Join('.', arcs);
}
