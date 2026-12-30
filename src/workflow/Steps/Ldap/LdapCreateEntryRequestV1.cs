// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Workflow.Steps.Ldap;

/// <summary>The entry to create. Its values are kept in the workflow history.</summary>
/// <param name="Connection">The connection of type <c>ldap</c>.</param>
/// <param name="Dn">The distinguished name of the new entry.</param>
/// <param name="ObjectClasses">The object classes.</param>
/// <param name="Attributes">The writable attributes and their values.</param>
public sealed record LdapCreateEntryRequestV1(
	[property: ConnectionName("ldap")] string Connection,
	string Dn,
	IReadOnlyList<string> ObjectClasses,
	IReadOnlyDictionary<string, IReadOnlyList<string>> Attributes) : BaseInput;
