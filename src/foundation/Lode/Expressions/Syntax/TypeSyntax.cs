// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Lode.Expressions.Syntax;

/// <summary>
/// A type as written: alternatives, each of them terms that all have to hold.
/// </summary>
/// <param name="alternatives">The alternatives, at least one.</param>
internal sealed class TypeSyntax(IReadOnlyList<IReadOnlyList<TypeTerm>> alternatives)
{
	/// <summary>Gets the alternatives.</summary>
	/// <value>In the order of the document.</value>
	public IReadOnlyList<IReadOnlyList<TypeTerm>> Alternatives { get; } = alternatives;
}
