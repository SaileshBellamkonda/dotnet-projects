// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Lode.Model;

/// <summary>
/// One value of a Lode document.
/// </summary>
/// <remarks>
/// <para>
/// Two values are equal when they have the same <see cref="Kind"/> and the same normalized content. A map compares its
/// entries without their order; a list compares its elements in order.
/// </para>
/// <para>
/// A value does not change after it is made, so its hash is computed once. Neither comparing nor hashing uses the call
/// stack in proportion to the nesting, so a deeply nested value cannot exhaust it. A pair of parts is compared once, so
/// values that share parts cost no more than their parts.
/// </para>
/// </remarks>
public abstract class LodeNode : IEquatable<LodeNode>
{
	/// <summary>Initializes a value; only the kinds of this assembly exist.</summary>
	/// <param name="kind">The kind.</param>
	/// <param name="contentHash">A hash of the content that is equal for equal content.</param>
	private protected LodeNode(LodeKind kind, int contentHash)
	{
		Kind = kind;
		ContentHash = HashCode.Combine(kind, contentHash);
	}

	/// <summary>Gets the kind of the value.</summary>
	/// <value>The kind.</value>
	public LodeKind Kind { get; }

	private int ContentHash { get; }

	/// <summary>Compares this value with another.</summary>
	/// <param name="other">The other value.</param>
	/// <returns><see langword="true"/> when both have the same kind and the same normalized content.</returns>
	public bool Equals(LodeNode? other)
	{
		if (other is null)
		{
			return false;
		}

		Stack<(LodeNode Left, LodeNode Right)> pending = new();
		HashSet<(LodeNode Left, LodeNode Right)> seen = new(PairComparer.Instance);
		pending.Push((this, other));
		while (pending.TryPop(out (LodeNode Left, LodeNode Right) pair))
		{
			if (!ReferenceEquals(pair.Left, pair.Right) && seen.Add(pair)
				&& (pair.Left.Kind != pair.Right.Kind || pair.Left.ContentHash != pair.Right.ContentHash || !pair.Left.ContentEquals(pair.Right, pending)))
			{
				return false;
			}
		}

		return true;
	}

	/// <inheritdoc/>
	public sealed override bool Equals(object? obj)
		=> Equals(obj as LodeNode);

	/// <inheritdoc/>
	public sealed override int GetHashCode()
		=> ContentHash;

	/// <summary>Compares the content of this value with that of a value of the same kind.</summary>
	/// <param name="other">A value of the same kind.</param>
	/// <param name="pending">Receives the pairs of nested values that still have to be equal.</param>
	/// <returns><see langword="false"/> when the two are already known to differ.</returns>
	private protected abstract bool ContentEquals(LodeNode other, Stack<(LodeNode Left, LodeNode Right)> pending);

	// By reference: comparing the values here would be the comparison that is under way.
	private sealed class PairComparer : IEqualityComparer<(LodeNode Left, LodeNode Right)>
	{
		public static PairComparer Instance { get; } = new();

		public bool Equals((LodeNode Left, LodeNode Right) x, (LodeNode Left, LodeNode Right) y)
			=> ReferenceEquals(x.Left, y.Left) && ReferenceEquals(x.Right, y.Right);

		public int GetHashCode((LodeNode Left, LodeNode Right) obj)
			=> HashCode.Combine(RuntimeHelpers.GetHashCode(obj.Left), RuntimeHelpers.GetHashCode(obj.Right));
	}
}
