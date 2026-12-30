// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Workflow.Steps.Ldap;

/// <summary>The entries a search found.</summary>
/// <param name="Entries">The entries.</param>
/// <param name="Truncated">Whether a limit left entries or values out.</param>
public sealed record LdapSearchResultV1(
	IReadOnlyList<LdapEntryV1> Entries,
	bool Truncated) : BaseResult;
