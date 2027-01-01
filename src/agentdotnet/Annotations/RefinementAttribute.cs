// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.AgentDotNet.Annotations;

/// <summary>
/// Declares a type as a refinement: a value of it satisfies a predicate.
/// </summary>
/// <remarks>Apply it to a partial class, record or struct, and name a static predicate method with <see langword="nameof"/>.</remarks>
/// <param name="predicate">The name of the static predicate method.</param>
[AttributeUsage(AttributeTargets.Class | AttributeTargets.Struct, AllowMultiple = false, Inherited = false)]
public sealed class RefinementAttribute(string predicate) : Attribute
{
	/// <summary>
	/// Gets the name of the predicate method.
	/// </summary>
	/// <value>The method name as written in the declaration.</value>
	public string Predicate { get; } = predicate;
}
