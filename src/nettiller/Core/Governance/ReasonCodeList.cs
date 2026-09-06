// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Core.Governance;

/// <summary>
/// A read-only list of reason codes that is compared as a value: the codes under which a policy asked for an approval, and the codes that were approved.
/// </summary>
/// <remarks>
/// <para>
/// <see cref="Of"/> checks every code against the grammar of <see cref="ReasonCodes"/>, keeps each code once in the order in which it first appears, and copies the codes, so the caller that gave them cannot change the list afterwards, and what <see cref="Items"/> hands out is a
/// read-only wrapper that cannot be cast back to an array or a list: the lists reach hooks and gates, which are code of the host and of third parties.
/// </para>
/// <para>
/// The default value is the empty list, so a record that holds one needs no initializer. Two lists are equal when they hold the same codes in the same order, which is what lets the records that hold one keep comparing as values.
/// </para>
/// </remarks>
internal readonly struct ReasonCodeList : IEquatable<ReasonCodeList>
{
	private static readonly IReadOnlyList<string> _none = Array.AsReadOnly<string>([]);

	private readonly IReadOnlyList<string>? _items;

	private ReasonCodeList(IReadOnlyList<string> items) => _items = items;

	/// <summary>Gets the empty list.</summary>
	/// <value>The default value.</value>
	internal static ReasonCodeList Empty => default;

	/// <summary>Gets the codes.</summary>
	/// <value>The codes, without a repeated code and in the order in which they first appeared; empty for the default value. The list is read-only.</value>
	internal IReadOnlyList<string> Items => _items ?? _none;

	/// <summary>Determines whether two lists hold the same codes in the same order.</summary>
	/// <param name="left">The first list.</param>
	/// <param name="right">The second list.</param>
	/// <returns><see langword="true"/> when they are equal.</returns>
	public static bool operator ==(ReasonCodeList left, ReasonCodeList right) => left.Equals(right);

	/// <summary>Determines whether two lists differ.</summary>
	/// <param name="left">The first list.</param>
	/// <param name="right">The second list.</param>
	/// <returns><see langword="true"/> when they are not equal.</returns>
	public static bool operator !=(ReasonCodeList left, ReasonCodeList right) => !left.Equals(right);

	/// <summary>Creates a list from reason codes.</summary>
	/// <param name="reasonCodes">The codes.</param>
	/// <returns>The list: a copy of the codes without a repeated code, in order.</returns>
	/// <exception cref="ArgumentNullException"><paramref name="reasonCodes"/> or one of its codes is <see langword="null"/>.</exception>
	/// <exception cref="ArgumentException">A code is outside the grammar; the message is fixed text that does not repeat the code.</exception>
	internal static ReasonCodeList Of(IEnumerable<string> reasonCodes)
	{
		ArgumentNullException.ThrowIfNull(reasonCodes);

		List<string> distinct = [];
		foreach (string reasonCode in reasonCodes)
		{
			string valid = ReasonCodes.Check(reasonCode);
			if (!distinct.Contains(valid, StringComparer.Ordinal))
			{
				distinct.Add(valid);
			}
		}

		return distinct.Count == 0 ? default : new ReasonCodeList(Array.AsReadOnly([.. distinct]));
	}

	/// <inheritdoc/>
	public bool Equals(ReasonCodeList other) => Items.SequenceEqual(other.Items, StringComparer.Ordinal);

	/// <inheritdoc/>
	public override bool Equals(object? obj) => obj is ReasonCodeList other && Equals(other);

	/// <inheritdoc/>
	public override int GetHashCode()
	{
		HashCode hash = new();
		foreach (string reasonCode in Items)
		{
			hash.Add(reasonCode, StringComparer.Ordinal);
		}

		return hash.ToHashCode();
	}
}
