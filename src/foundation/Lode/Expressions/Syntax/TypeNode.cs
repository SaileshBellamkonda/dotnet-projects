// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using GoldBull.Lode.Model;
using GoldBull.Lode.Reading;

namespace GoldBull.Lode.Expressions.Syntax;

/// <summary>
/// A <c>type</c> entry, which evaluation leaves out.
/// </summary>
/// <param name="at">Where its diagnostics point.</param>
/// <param name="name">The name of the type.</param>
/// <param name="type">The type.</param>
/// <param name="clauses">The <c>where</c> clauses, each with its text.</param>
internal sealed class TypeNode(TextPosition at, string name, TypeSyntax type, IReadOnlyList<(LodeNode Rule, string Text, TextPosition At)> clauses)
	: LodeDeferred(at, 1)
{
	/// <summary>Gets the name of the type.</summary>
	/// <value>The name after <c>type</c>.</value>
	public string Name { get; } = name;

	/// <summary>Gets the type.</summary>
	/// <value>What is declared.</value>
	public TypeSyntax Type { get; } = type;

	/// <summary>Gets the <c>where</c> clauses.</summary>
	/// <value>In order.</value>
	public IReadOnlyList<(LodeNode Rule, string Text, TextPosition At)> Clauses { get; } = clauses;

	/// <summary>Gets or sets where the name stands.</summary>
	/// <value>Its first character.</value>
	public TextPosition NameAt { get; set; }

	/// <inheritdoc/>
	public override bool IsEntry => true;
}
