// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Workflow.Steps.Entra;

/// <summary>Which users to find.</summary>
/// <param name="Connection">The connection of type <c>entra</c> to Microsoft Graph v1.0.</param>
/// <param name="Property">The property that is compared.</param>
/// <param name="Value">The value, which is escaped.</param>
/// <param name="StartsWith">Whether the property only has to begin with the value.</param>
public sealed record EntraFindUsersRequestV1(
	[property: ConnectionName("entra")] string Connection,
	EntraUserPropertyV1 Property,
	string Value,
	bool StartsWith = false) : BaseInput;
