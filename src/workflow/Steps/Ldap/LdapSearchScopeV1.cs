// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Workflow.Steps.Ldap;

/// <summary>How far below the base a search looks.</summary>
public enum LdapSearchScopeV1
{
	/// <summary>The base and everything below it.</summary>
	Subtree,

	/// <summary>The entries directly below the base.</summary>
	OneLevel,

	/// <summary>The base only.</summary>
	Base,
}
