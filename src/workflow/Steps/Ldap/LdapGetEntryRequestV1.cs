// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Workflow.Steps.Ldap;

/// <summary>Which entry to read.</summary>
/// <param name="Connection">The connection of type <c>ldap</c>.</param>
/// <param name="Dn">The distinguished name.</param>
/// <param name="Attributes">The attributes to return; all readable ones when none is named.</param>
public sealed record LdapGetEntryRequestV1(
	[property: ConnectionName("ldap")] string Connection,
	string Dn,
	IReadOnlyList<string>? Attributes = null) : BaseInput;
