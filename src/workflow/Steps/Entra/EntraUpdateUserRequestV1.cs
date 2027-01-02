// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Workflow.Steps.Entra;

/// <summary>The properties to set. The values are kept in the workflow history.</summary>
/// <param name="Connection">The connection of type <c>entra</c> to Microsoft Graph v1.0.</param>
/// <param name="User">The object id or the user principal name.</param>
/// <param name="Properties">The properties, each in <c>WritableProperties</c>.</param>
public sealed record EntraUpdateUserRequestV1(
	[property: ConnectionName("entra")] string Connection,
	string User,
	IReadOnlyDictionary<string, JsonElement> Properties) : BaseInput;
