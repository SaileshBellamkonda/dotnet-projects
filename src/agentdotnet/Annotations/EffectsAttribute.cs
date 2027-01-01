// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.AgentDotNet.Annotations;

/// <summary>
/// Declares the effects that a member, or the members of a type, may have.
/// </summary>
/// <remarks>The declaration is not inherited: an override declares its own effects.</remarks>
/// <param name="kinds">The kinds of effect that the code may have.</param>
[AttributeUsage(
	AttributeTargets.Class | AttributeTargets.Struct | AttributeTargets.Interface | AttributeTargets.Method | AttributeTargets.Constructor | AttributeTargets.Property,
	AllowMultiple = false,
	Inherited = false)]
public sealed class EffectsAttribute(EffectKinds kinds) : Attribute
{
	/// <summary>
	/// Gets the kinds of effect that the code may have.
	/// </summary>
	/// <value>The declared kinds; <see cref="EffectKinds.None"/> declares pure code.</value>
	public EffectKinds Kinds { get; } = kinds;
}
