// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Workflow.Steps.Entra;

/// <summary>The properties that users can be found by.</summary>
public enum EntraUserPropertyV1
{
	/// <summary>The sign-in name.</summary>
	UserPrincipalName,

	/// <summary>The name shown.</summary>
	DisplayName,

	/// <summary>The mail address.</summary>
	Mail,

	/// <summary>The first name.</summary>
	GivenName,

	/// <summary>The last name.</summary>
	Surname,
}
