// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Governance.PolicyEngine;

/// <summary>
/// A rule with two more conditions, on the protocol and the name of a typed operation of an endpoint.
/// </summary>
/// <remarks>
/// <para>
/// It is a <see cref="PolicyRule"/> in every other way, and can be added to <see cref="PolicyEngineOptions.Rules"/> from code; from configuration it is written under <see cref="PolicyEngineTypedOptions.TypedRules"/>. A call of the command line has no protocol and no operation
/// name, so it matches no rule that has one of these conditions. The conditions are a type of their own so that a host which binds <see cref="PolicyRule"/> from configuration does not meet the experimental diagnostic.
/// </para>
/// </remarks>
[Experimental("GBNP0003", Message = "The endpoint model is experimental: it has no protocol package yet and may change in a minor release.")]
public sealed class TypedOperationRule : PolicyRule
{
	/// <summary>Gets the endpoint protocols of which the operation must use one.</summary>
	/// <value>A list of protocol keys, empty by default (no condition); never <see langword="null"/>. Keys are compared without regard to case.</value>
	[SuppressMessage("Design", "CA1002:Do not expose generic lists", Justification = "Options classes expose a mutable list so configuration binding and callers can append values.")]
	public List<string> Protocols { get; } = [];

	/// <summary>Gets the patterns of which the name of the operation must match one.</summary>
	/// <value>A list of globs of at most 64 characters, empty by default (no condition); never <see langword="null"/>.</value>
	/// <remarks><c>*</c> stands for any characters inside one segment of a name, which a dot separates, a trailing <c>.*</c> for one segment or more, and every other character for itself, case included.</remarks>
	[SuppressMessage("Design", "CA1002:Do not expose generic lists", Justification = "Options classes expose a mutable list so configuration binding and callers can append values.")]
	public List<string> OperationNames { get; } = [];
}
