// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Workflow.Steps.Ldap;

/// <summary>An entry, with its readable attributes only.</summary>
/// <param name="Dn">The distinguished name.</param>
/// <param name="Attributes">The text values by attribute name.</param>
/// <param name="BinaryAttributes">The values that are not text, in base64.</param>
public sealed record LdapEntryV1(
	string Dn,
	IReadOnlyDictionary<string, IReadOnlyList<string>> Attributes,
	IReadOnlyDictionary<string, IReadOnlyList<string>> BinaryAttributes);
