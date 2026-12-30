// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Workflow.Steps.Ldap;

/// <summary>The attributes to set. Their values are kept in the workflow history.</summary>
/// <param name="Connection">The connection of type <c>ldap</c>.</param>
/// <param name="Dn">The distinguished name.</param>
/// <param name="Attributes">The writable attributes; the values replace the old ones, and an empty list removes the attribute.</param>
public sealed record LdapSetAttributesRequestV1(
	[property: ConnectionName("ldap")] string Connection,
	string Dn,
	IReadOnlyDictionary<string, IReadOnlyList<string>> Attributes) : BaseInput;
