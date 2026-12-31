// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Lode.Serialization.Attributes;

/// <summary>
/// Lists a root type of a <see cref="LodeSerializerContext"/>, for which the source generator writes metadata.
/// </summary>
/// <param name="type">The root type.</param>
[AttributeUsage(
	AttributeTargets.Class,
	AllowMultiple = true,
	Inherited = false)]
public sealed class LodeSerializableAttribute(Type type) : Attribute
{
	/// <summary>Gets the root type.</summary>
	/// <value>The type.</value>
	public Type Type { get; } = type;
}
