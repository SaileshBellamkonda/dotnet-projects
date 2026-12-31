// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using GoldBull.Lode.Model;
using GoldBull.Lode.Reading;

namespace GoldBull.Lode.Expressions.Syntax;

/// <summary>
/// One field of a record type.
/// </summary>
/// <param name="name">The key.</param>
/// <param name="optional">Whether it has <c>?</c>.</param>
/// <param name="type">Its type.</param>
internal sealed class FieldSyntax(string name, bool optional, TypeSyntax type)
{
	/// <summary>Gets the key.</summary>
	/// <value>The name.</value>
	public string Name { get; } = name;

	/// <summary>Gets a value indicating whether the field may be absent.</summary>
	/// <value>Set for a field with <c>?</c>.</value>
	public bool Optional { get; } = optional;

	/// <summary>Gets the type.</summary>
	/// <value>What the value has to satisfy.</value>
	public TypeSyntax Type { get; } = type;

	/// <summary>Gets or sets the default as written.</summary>
	/// <value><see langword="null"/> without one.</value>
	public LodeNode? Default { get; set; }

	/// <summary>Gets or sets where the default stands.</summary>
	/// <value>Its first character.</value>
	public TextPosition DefaultAt { get; set; }
}
