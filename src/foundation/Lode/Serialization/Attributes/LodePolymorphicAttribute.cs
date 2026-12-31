// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Lode.Serialization.Attributes;

/// <summary>
/// Declares that a base type has a closed registry, whose entries <see cref="LodeDerivedTypeAttribute"/> lists.
/// </summary>
[AttributeUsage(
	AttributeTargets.Class | AttributeTargets.Interface,
	Inherited = false)]
public sealed class LodePolymorphicAttribute : Attribute;
