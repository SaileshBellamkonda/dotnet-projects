// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Workflow.Steps.Ldap;

/// <summary>What a write did.</summary>
/// <param name="Dn">The distinguished name of the entry, after the write.</param>
/// <param name="Changed">Whether the step changed something; <see langword="false"/> when the wanted state already held.</param>
public sealed record LdapWriteResultV1(
	string Dn,
	bool Changed) : BaseResult;
