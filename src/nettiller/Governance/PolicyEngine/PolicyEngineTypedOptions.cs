// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Governance.PolicyEngine;

/// <summary>
/// The rules on typed operations that are read from configuration: the section <c>NetTiller:Governance:PolicyEngine:TypedRules</c>.
/// </summary>
/// <remarks>
/// <para>
/// <see cref="PolicyEngineBuilderExtensions.AddPolicyEngine"/> binds them and adds them after the rules of <see cref="PolicyEngineOptions.Rules"/>, in one list: they are validated and judged as those are, and a failure names a rule by its place in that list.
/// </para>
/// </remarks>
[Experimental("GBNP0003", Message = "The endpoint model is experimental: it has no protocol package yet and may change in a minor release.")]
public sealed class PolicyEngineTypedOptions
{
	/// <summary>Gets the rules on typed operations.</summary>
	/// <value>A list of rules, empty by default; never <see langword="null"/>.</value>
	[SuppressMessage("Design", "CA1002:Do not expose generic lists", Justification = "Options classes expose a mutable list so configuration binding and callers can append rules.")]
	public List<TypedOperationRule> TypedRules { get; } = [];
}
