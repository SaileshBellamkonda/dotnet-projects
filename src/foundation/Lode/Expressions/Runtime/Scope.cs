// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Lode.Expressions.Runtime;

/// <summary>
/// The names that an expression sees.
/// </summary>
/// <param name="outer">The names around these, or <see langword="null"/>.</param>
/// <param name="document">The document.</param>
internal sealed class Scope(Scope? outer, SourceDocument document)
{
	/// <summary>Gets the names around these.</summary>
	/// <value><see langword="null"/> at the root.</value>
	public Scope? Outer { get; } = outer;

	/// <summary>Gets the document.</summary>
	/// <value>Where diagnostics point.</value>
	public SourceDocument Document { get; } = document;

	/// <summary>Gets or sets the root value of the document.</summary>
	/// <value>What <c>$</c> stands for.</value>
	public Cell? Root { get; set; } = outer?.Root;

	/// <summary>Gets the variable of a comprehension that this scope declares.</summary>
	/// <value><see langword="null"/> for the scope of a map or of the document.</value>
	public string? Variable { get; init; }

	/// <summary>Gets the element that the variable stands for.</summary>
	/// <value>Set with <see cref="Variable"/>.</value>
	public Cell? Element { get; init; }

	/// <summary>Gets or sets the map that declares the names of this scope.</summary>
	/// <value><see langword="null"/> for any other scope.</value>
	public MapState? Map { get; set; }

	/// <summary>Looks a name up: variables first, then the maps, each from the inside out.</summary>
	/// <param name="name">The name.</param>
	/// <returns>The cell, or <see langword="null"/>.</returns>
	public Cell? Find(string name)
	{
		for (Scope? scope = this; scope is not null; scope = scope.Outer)
		{
			if (string.Equals(scope.Variable, name, StringComparison.Ordinal))
			{
				return scope.Element;
			}
		}

		for (Scope? scope = this; scope is not null; scope = scope.Outer)
		{
			if (scope.Map?.Find(name) is { } cell)
			{
				return cell;
			}
		}

		return null;
	}
}
