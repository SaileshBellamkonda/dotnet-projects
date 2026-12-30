// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Workflow.Steps.Entra;

/// <summary>A user.</summary>
/// <param name="Id">The object id.</param>
/// <param name="UserPrincipalName">The sign-in name.</param>
/// <param name="DisplayName">The name shown.</param>
/// <param name="GivenName">The first name.</param>
/// <param name="Surname">The last name.</param>
/// <param name="Mail">The mail address.</param>
/// <param name="JobTitle">The job title.</param>
/// <param name="Department">The department.</param>
/// <param name="AccountEnabled">Whether the account can sign in.</param>
public sealed record EntraUserV1(
	string Id,
	string UserPrincipalName,
	string? DisplayName,
	string? GivenName,
	string? Surname,
	string? Mail,
	string? JobTitle,
	string? Department,
	bool? AccountEnabled);
