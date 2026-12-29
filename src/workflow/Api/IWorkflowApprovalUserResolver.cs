// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Security.Claims;

namespace GoldBull.Workflow.Api;

/// <summary>
/// Says which signed-in user a caller of the approval decision route is, if it is one.
/// </summary>
/// <remarks>
/// Deciding an approval needs a person: the decision route accepts a bearer token only, and only one this resolves to a
/// user. An application's own token is a bearer token too, so the authentication scheme alone cannot tell them apart.
/// <para>
/// The default takes the token's <c>sub</c> claim, or the claims of
/// <see cref="WorkflowApiAuthenticationOptions.ApproverIdClaimTypes"/>, and refuses a token marked as an application's
/// (<c>idtyp</c> is <c>app</c>), one whose subject or listed claim is the client's own identifier (<c>client_id</c>,
/// <c>azp</c>, <c>appid</c> or <c>cid</c>) and one that lacks a claim of
/// <see cref="WorkflowApiAuthenticationOptions.RequiredUserClaimTypes"/>. Issuers differ in how they mark an
/// application's token: register another implementation in dependency injection, with any lifetime, where the default
/// would take one for a user. The same user id names who changes a schedule.
/// </para>
/// </remarks>
public interface IWorkflowApprovalUserResolver
{
	/// <summary>Gets the identifier of the signed-in user making a request.</summary>
	/// <param name="caller">The caller of the request, as it was authenticated.</param>
	/// <returns>The user's identifier, which is recorded as who decided; or <see langword="null"/> when the caller is not a signed-in user.</returns>
	string? GetUserId(ClaimsPrincipal caller);
}
