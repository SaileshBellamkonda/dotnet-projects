// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Security.Claims;

namespace GoldBull.Workflow.Api.Security;

/// <summary>
/// The default <see cref="IWorkflowApprovalUserResolver"/>: a user is whoever the <c>sub</c> claim names, or the claims of
/// <see cref="WorkflowApiAuthenticationOptions.ApproverIdClaimTypes"/> when any are set, unless the token is an
/// application's own or lacks one of <see cref="WorkflowApiAuthenticationOptions.RequiredUserClaimTypes"/>.
/// </summary>
/// <param name="options">The authentication settings.</param>
internal sealed class SubjectWorkflowApprovalUserResolver(WorkflowApiAuthenticationOptions options) : IWorkflowApprovalUserResolver
{
	// Between the values of several claims, so no value may hold it
	private const char SEPARATOR = '/';

	/// <summary>The claims issuers name the client application with: OAuth's, OpenID Connect's, Microsoft Entra ID's and Okta's.</summary>
	private static readonly string[] _clientIdClaimTypes = ["client_id", "azp", "appid", "cid"];

	/// <inheritdoc/>
	public string? GetUserId(ClaimsPrincipal caller)
	{
		ArgumentNullException.ThrowIfNull(caller);

		// "idtyp: app" is how Microsoft Entra ID marks an application's own token, whose subject is not the client id.
		if (caller.HasClaim("idtyp", "app") || !HasRequiredClaims(caller))
		{
			return null;
		}

		string? subject = caller.FindFirst("sub")?.Value;
		if (!string.IsNullOrWhiteSpace(subject) && IsClientId(caller, subject))
		{
			return null;
		}

		if (options.ApproverIdClaimTypes.Count == 0)
		{
			return string.IsNullOrWhiteSpace(subject) ? null : subject;
		}

		// No fallback to the subject: a person recorded under two forms would not match themselves.
		string[] values = new string[options.ApproverIdClaimTypes.Count];
		for (int index = 0; index < values.Length; index++)
		{
			if (caller.FindAll(options.ApproverIdClaimTypes[index]).ToArray() is not [{ Value: { } value }]
				|| string.IsNullOrWhiteSpace(value)
				|| value.Contains(SEPARATOR, StringComparison.Ordinal)
				|| IsClientId(caller, value))
			{
				return null;
			}

			values[index] = value;
		}

		return string.Join(SEPARATOR, values);
	}

	private static bool IsClientId(ClaimsPrincipal caller, string value)
		=> Array.Exists(_clientIdClaimTypes, claimType => caller.HasClaim(claimType, value));

	private bool HasRequiredClaims(ClaimsPrincipal caller)
	{
		foreach (string claimType in options.RequiredUserClaimTypes)
		{
			Claim[] held = [.. caller.FindAll(claimType)];
			if (held.Length == 0 || Array.Exists(held, static claim => string.IsNullOrWhiteSpace(claim.Value)))
			{
				return false;
			}
		}

		return true;
	}
}
