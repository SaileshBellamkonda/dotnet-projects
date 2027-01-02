// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Workflow.Steps.Ldap;

/// <summary>An Active Directory account.</summary>
/// <param name="Connection">The connection of type <c>ldap</c>.</param>
/// <param name="Dn">The distinguished name of the account.</param>
public sealed record LdapAccountRequestV1(
	[property: ConnectionName("ldap")] string Connection,
	string Dn) : BaseInput;
