// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Text.RegularExpressions;

using GoldBull.Lode.Expressions.Syntax;
using GoldBull.Lode.Model;

namespace GoldBull.Lode.Schema;

/// <summary>
/// What the types of a loaded schema refer to.
/// </summary>
internal sealed class TypeModel
{
	/// <summary>Gets the declaration that each named term refers to; built-in names have none.</summary>
	/// <value>By term.</value>
	public Dictionary<TypeTerm, Declaration> Named { get; } = new(ReferenceEqualityComparer.Instance);

	/// <summary>Gets the compiled pattern of each pattern term, with its size.</summary>
	/// <value>By term.</value>
	public Dictionary<TypeTerm, (Regex Pattern, long Size)> Patterns { get; } = new(ReferenceEqualityComparer.Instance);

	/// <summary>Gets the fields of each record term by name.</summary>
	/// <value>By term.</value>
	public Dictionary<TypeTerm, Dictionary<string, FieldSyntax>> Records { get; } = new(ReferenceEqualityComparer.Instance);

	/// <summary>Gets the declaration that each field with a default stands in.</summary>
	/// <value>By field.</value>
	public Dictionary<FieldSyntax, Declaration> Fields { get; } = new(ReferenceEqualityComparer.Instance);

	/// <summary>Gets the defaults, completed with the defaults of their own types.</summary>
	/// <value>By field.</value>
	public Dictionary<FieldSyntax, LodeNode> Defaults { get; } = new(ReferenceEqualityComparer.Instance);
}
