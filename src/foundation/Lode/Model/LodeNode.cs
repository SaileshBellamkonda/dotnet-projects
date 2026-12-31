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
/// </remarks>
public abstract class LodeNode : IEquatable<LodeNode>
{
	/// <summary>Initializes a value; only the kinds of this assembly exist.</summary>
	/// <param name="kind">The kind.</param>
	private protected LodeNode(LodeKind kind)
	{
		Kind = kind;
	}

	/// <summary>Gets the kind of the value.</summary>
	/// <value>The kind.</value>
	public LodeKind Kind { get; }

	/// <summary>Compares this value with another.</summary>
	/// <param name="other">The other value.</param>
	/// <returns><see langword="true"/> when both have the same kind and the same normalized content.</returns>
	[SuppressMessage("Design", "CA1065:Do not raise exceptions in unexpected locations", Justification = "Equality is not implemented; a placeholder result would let a negative assertion pass.")]
	public bool Equals(LodeNode? other)
		=> throw new NotImplementedException();

	/// <inheritdoc/>
	[SuppressMessage("Design", "CA1065:Do not raise exceptions in unexpected locations", Justification = "Equality is not implemented; a placeholder result would let a negative assertion pass.")]
	public sealed override bool Equals(object? obj)
		=> throw new NotImplementedException();

	/// <inheritdoc/>
	[SuppressMessage("Design", "CA1065:Do not raise exceptions in unexpected locations", Justification = "Equality is not implemented; a placeholder result would let a negative assertion pass.")]
	public sealed override int GetHashCode()
		=> throw new NotImplementedException();
}
