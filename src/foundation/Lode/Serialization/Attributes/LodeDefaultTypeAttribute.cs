// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Lode.Serialization.Attributes;

/// <summary>
/// Names the default derived type of a registry, which an untagged value takes.
/// </summary>
/// <param name="defaultType">One of the derived types of the registry.</param>
[AttributeUsage(
	AttributeTargets.Class | AttributeTargets.Interface,
	Inherited = false)]
public sealed class LodeDefaultTypeAttribute(Type defaultType) : Attribute
{
	/// <summary>Gets the default derived type.</summary>
	/// <value>The type.</value>
	public Type DefaultType { get; } = defaultType;
}
