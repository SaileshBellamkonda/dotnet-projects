// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Workflow.Steps.Ldap;

/// <summary>An entry and where it goes.</summary>
/// <param name="Connection">The connection of type <c>ldap</c>.</param>
/// <param name="Dn">The entry, below an allowed base.</param>
/// <param name="NewParentDn">The new parent: an allowed base or an entry below one.</param>
public sealed record LdapMoveRequestV1(
	[property: ConnectionName("ldap")] string Connection,
	string Dn,
	string NewParentDn) : BaseInput;
