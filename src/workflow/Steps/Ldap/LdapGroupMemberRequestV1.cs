// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Workflow.Steps.Ldap;

/// <summary>A group and an entry that is or is not its member.</summary>
/// <param name="Connection">The connection of type <c>ldap</c>.</param>
/// <param name="GroupDn">The group, one of the allowed groups.</param>
/// <param name="MemberDn">The member, below an allowed base.</param>
public sealed record LdapGroupMemberRequestV1(
	[property: ConnectionName("ldap")] string Connection,
	string GroupDn,
	string MemberDn) : BaseInput;
