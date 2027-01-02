// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Workflow.Steps.Entra;

/// <summary>The user to create. The step makes the password. The values are kept in the workflow history.</summary>
/// <param name="Connection">The connection of type <c>entra</c> to Microsoft Graph v1.0.</param>
/// <param name="UserPrincipalName">The sign-in name, in an allowed domain.</param>
/// <param name="DisplayName">The name shown.</param>
/// <param name="MailNickname">The mail alias.</param>
/// <param name="AccountEnabled">Whether the account can sign in.</param>
/// <param name="Properties">Further properties, each in <c>WritableProperties</c>.</param>
public sealed record EntraCreateUserRequestV1(
	[property: ConnectionName("entra")] string Connection,
	string UserPrincipalName,
	string DisplayName,
	string MailNickname,
	bool AccountEnabled = true,
	IReadOnlyDictionary<string, JsonElement>? Properties = null) : BaseInput;
