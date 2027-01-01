// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Lode.Serialization.Attributes;

/// <summary>
/// Declares one entry of the registry of a polymorphic base type.
/// </summary>
/// <param name="derivedType">The derived type, assignable to the base type.</param>
/// <param name="tag">The tag that writers emit.</param>
[AttributeUsage(
	AttributeTargets.Class | AttributeTargets.Interface,
	AllowMultiple = true,
	Inherited = false)]
public sealed class LodeDerivedTypeAttribute(Type derivedType, string tag) : Attribute
{
	/// <summary>Gets the derived type.</summary>
	/// <value>The type.</value>
	public Type DerivedType { get; } = derivedType;

	/// <summary>Gets the tag that writers emit.</summary>
	/// <value>The tag, without <c>@</c>.</value>
	public string Tag { get; } = tag;

	/// <summary>Gets or sets the further tags that readers accept.</summary>
	/// <value>Empty by default.</value>
	[SuppressMessage("Performance", "CA1819:Properties should not return arrays", Justification = "An attribute argument has to be an array.")]
	public string[] ReadAliases { get; set; } = [];

	/// <summary>Gets or sets a value indicating whether the payload is the value of the only member.</summary>
	/// <value><see langword="false"/> by default.</value>
	public bool IsNewtype { get; set; }
}
