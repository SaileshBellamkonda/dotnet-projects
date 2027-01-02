// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Workflow.Steps.Ldap;

/// <summary>The entry that was read.</summary>
/// <param name="Found">Whether the entry is there.</param>
/// <param name="Entry">The entry, or <see langword="null"/>.</param>
/// <param name="Truncated">Whether a limit left values out.</param>
public sealed record LdapGetEntryResultV1(
	bool Found,
	LdapEntryV1? Entry,
	bool Truncated) : BaseResult;
