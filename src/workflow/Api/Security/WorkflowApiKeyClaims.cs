// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Security.Claims;

namespace GoldBull.Workflow.Api.Security;

/// <summary>
/// How the workflow names of an API key travel on the principal it authenticates.
/// </summary>
/// <remarks>
/// A caller is an API key when the identity was authenticated as <see cref="AUTHENTICATION_TYPE"/>, which only
/// <c>ApiKeyAuthenticationHandler</c> sets: a bearer token cannot claim it, whatever claims it carries. Only then are the
/// pattern claims of that identity read, so a key with an empty list is told from a caller that is no key, and a token
/// that carries the claim type is read as no key at all.
/// </remarks>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "UPPER_SNAKE_CASE is this repository's mandated constant-field style (docs/dev/code-standards.md).")]
internal static class WorkflowApiKeyClaims
{
	/// <summary>The authentication type of the identity of an API key.</summary>
	public const string AUTHENTICATION_TYPE = "ApiKey";

	/// <summary>The claim type of each workflow name pattern of an API key.</summary>
	public const string NAME_CLAIM_TYPE = "goldbull_workflow_name";

	/// <summary>
	/// The claim type that says which key was used, for an audit log: <c>configured:{index}</c> for the key at that place of
	/// the configuration, or <c>issued</c> for a key of the hub's key store. Never any part of the key.
	/// </summary>
	public const string ID_CLAIM_TYPE = "goldbull_api_key_id";

	/// <summary>Builds the claims of an API key.</summary>
	/// <param name="workflowNames">The name patterns of the key.</param>
	/// <returns>One claim per pattern.</returns>
	public static IEnumerable<Claim> Create(IReadOnlyList<string> workflowNames)
		=> workflowNames.Select(static name => new Claim(NAME_CLAIM_TYPE, name));

	/// <summary>Reads the name patterns of an API key principal.</summary>
	/// <param name="caller">The caller.</param>
	/// <param name="workflowNames">The patterns, when the caller authenticated with an API key.</param>
	/// <returns><see langword="true"/> if the caller is an API key; otherwise <see langword="false"/>.</returns>
	public static bool TryRead(ClaimsPrincipal caller, out IReadOnlyList<string> workflowNames)
	{
		ClaimsIdentity? identity = caller.Identities.FirstOrDefault(static identity =>
			identity.IsAuthenticated && string.Equals(identity.AuthenticationType, AUTHENTICATION_TYPE, StringComparison.Ordinal));

		if (identity is null)
		{
			workflowNames = [];
			return false;
		}

		workflowNames = [.. identity.FindAll(NAME_CLAIM_TYPE).Select(static claim => claim.Value)];
		return true;
	}
}
