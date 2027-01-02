// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Workflow.Steps.Ldap;

/// <summary>What to search for.</summary>
/// <param name="Connection">The connection of type <c>ldap</c>.</param>
/// <param name="BaseDn">Where to search: an allowed base or an entry below one.</param>
/// <param name="Filter">An RFC 4515 filter. A value of the workflow goes in a placeholder such as <c>{0}</c>, never into the text.</param>
/// <param name="Values">The values of the placeholders, which are escaped.</param>
/// <param name="Scope">How far below the base to look.</param>
/// <param name="Attributes">The attributes to return; all readable ones when none is named.</param>
public sealed record LdapSearchRequestV1(
	[property: ConnectionName("ldap")] string Connection,
	string BaseDn,
	string Filter,
	IReadOnlyList<string>? Values = null,
	LdapSearchScopeV1 Scope = LdapSearchScopeV1.Subtree,
	IReadOnlyList<string>? Attributes = null) : BaseInput;
