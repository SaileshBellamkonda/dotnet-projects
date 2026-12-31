// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using GoldBull.Lode.Model;
using GoldBull.Lode.Reading;

namespace GoldBull.Lode.Expressions.Syntax;

/// <summary>
/// One term of a type.
/// </summary>
/// <param name="kind">What it asks.</param>
/// <param name="at">Where it stands.</param>
internal sealed class TypeTerm(TermKind kind, TextPosition at)
{
	/// <summary>Gets what the term asks.</summary>
	/// <value>The kind.</value>
	public TermKind Kind { get; } = kind;

	/// <summary>Gets where the term stands.</summary>
	/// <value>Its first character.</value>
	public TextPosition At { get; } = at;

	/// <summary>Gets the name of a named type or tag, the operator of a bound, or the text of a pattern.</summary>
	/// <value>Empty for the other kinds.</value>
	public string Text { get; init; } = string.Empty;

	/// <summary>Gets the literal, the lower bound of a range or the value of a bound.</summary>
	/// <value><see langword="null"/> for the other kinds.</value>
	public LodeNode? Low { get; init; }

	/// <summary>Gets the upper bound of a range.</summary>
	/// <value><see langword="null"/> for the other kinds.</value>
	public LodeNode? High { get; init; }

	/// <summary>Gets the term that the size of a <c>len</c> term is checked with.</summary>
	/// <value>A literal, range or bound.</value>
	public TypeTerm? Size { get; init; }

	/// <summary>Gets the element type of a list, the value type of a map or the payload type of a tag.</summary>
	/// <value><see langword="null"/> for a tag without a payload and for the other kinds.</value>
	public TypeSyntax? Item { get; init; }

	/// <summary>Gets the key type of a map.</summary>
	/// <value><see langword="null"/> for the other kinds.</value>
	public TypeSyntax? Key { get; init; }

	/// <summary>Gets the fields of a record.</summary>
	/// <value>In the order of their declaration.</value>
	public IReadOnlyList<FieldSyntax> Fields { get; init; } = [];
}
