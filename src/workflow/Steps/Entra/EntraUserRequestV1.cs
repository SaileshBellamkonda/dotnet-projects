// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Workflow.Steps.Entra;

/// <summary>A user.</summary>
/// <param name="Connection">The connection of type <c>entra</c> to Microsoft Graph v1.0.</param>
/// <param name="User">The object id or the user principal name.</param>
public sealed record EntraUserRequestV1(
	[property: ConnectionName("entra")] string Connection,
	string User) : BaseInput;
