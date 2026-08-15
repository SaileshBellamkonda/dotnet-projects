// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Security.Claims;

namespace GoldBull.Workflow.Api.Security;

/// <summary>
/// The default <see cref="IWorkflowApprovalUserResolver"/>: a user is whoever the <c>sub</c> claim names, unless the
/// token is an application's own.
/// </summary>
[SuppressMessage("Performance", "CA1812:Avoid uninstantiated internal classes",
	Justification = "This class is instantiated via dependency injection, so it is not actually unused.")]
internal sealed class SubjectWorkflowApprovalUserResolver : IWorkflowApprovalUserResolver
{
	/// <summary>The claims issuers name the client application with: OAuth's, OpenID Connect's, Microsoft Entra ID's and Okta's.</summary>
	private static readonly string[] _clientIdClaimTypes = ["client_id", "azp", "appid", "cid"];

	/// <inheritdoc/>
	public string? GetUserId(ClaimsPrincipal caller)
	{
		ArgumentNullException.ThrowIfNull(caller);

		string? subject = caller.FindFirst("sub")?.Value;

		// "idtyp: app" is how Microsoft Entra ID marks an application's own token, whose subject is not the client id.
		if (string.IsNullOrWhiteSpace(subject) || caller.HasClaim("idtyp", "app"))
		{
			return null;
		}

		return Array.Exists(_clientIdClaimTypes, claimType => caller.HasClaim(claimType, subject)) ? null : subject;
	}
}
