// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using GoldBull.Lode.Expressions.Runtime;
using GoldBull.Lode.Expressions.Syntax;

namespace GoldBull.Lode.Schema;

/// <summary>
/// A declared type and what it is read with.
/// </summary>
/// <param name="node">The <c>type</c> entry.</param>
/// <param name="names">The type names it sees.</param>
/// <param name="values">The value names that its defaults see.</param>
/// <param name="document">The schema document that declares it.</param>
internal sealed class Declaration(TypeNode node, SchemaScope names, Scope values, SourceDocument document)
{
	/// <summary>Gets the <c>type</c> entry.</summary>
	/// <value>The declaration as written.</value>
	public TypeNode Node { get; } = node;

	/// <summary>Gets the type names it sees.</summary>
	/// <value>The names.</value>
	public SchemaScope Names { get; } = names;

	/// <summary>Gets the value names that its defaults see.</summary>
	/// <value>The names.</value>
	public Scope Values { get; } = values;

	/// <summary>Gets the schema document.</summary>
	/// <value>Where its diagnostics point.</value>
	public SourceDocument Document { get; } = document;

	/// <summary>Gets the tags that a value of the type can carry.</summary>
	/// <value>Empty for a type that names none.</value>
	public HashSet<string> Tags { get; } = new(StringComparer.Ordinal);

	/// <summary>Gets or sets a value indicating whether a string can satisfy the type.</summary>
	/// <value>What a map key type needs.</value>
	public bool AcceptsStrings { get; set; }

	/// <summary>Gets or sets a value indicating whether a map can satisfy the type, as far as its shape says.</summary>
	/// <value>What tells the alternatives of a union apart.</value>
	public bool TakesMaps { get; set; }

	/// <summary>Gets or sets a value indicating whether a list can satisfy the type, as far as its shape says.</summary>
	/// <value>What tells the alternatives of a union apart.</value>
	public bool TakesLists { get; set; }
}
