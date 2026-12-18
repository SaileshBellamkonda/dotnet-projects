// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Workflow.Api.Configuration;

/// <summary>
/// Configures JWT bearer authentication for the workflow REST API.
/// </summary>
/// <remarks>
/// <strong>Provider-agnostic by decision, and only as agnostic as this type stays.</strong> Everything here is
/// standard OIDC: an authority to discover from, an audience to validate against, and the scopes operations
/// require. No identity provider was chosen, so no provider-specific package or claim shape belongs in this API —
/// introducing one is a decision to re-open, not an implementation detail to settle in passing.
/// </remarks>
public sealed class WorkflowApiAuthenticationOptions
{
	/// <summary>Gets the OIDC authority whose discovery document describes the token issuer.</summary>
	public string? Authority { get; set; }

	/// <summary>Gets the audience every accepted token must carry.</summary>
	public string? Audience { get; set; }

	/// <summary>Gets whether the authority's metadata must be fetched over HTTPS.</summary>
	/// <value>Defaults to <see langword="true"/>.</value>
	/// <remarks>Only ever set to <see langword="false"/> against a local development issuer.</remarks>
	public bool RequireHttpsMetadata { get; set; } = true;

	/// <summary>Gets whether authorization is disabled entirely.</summary>
	/// <remarks>
	/// <strong>A development-only escape hatch that refuses to load outside Development.</strong> The check is a
	/// startup failure rather than a warning, because the failure mode it guards is an API deployed with every
	/// endpoint anonymous — which produces no error, no log line, and no symptom until someone notices the data is
	/// public. See <c>WorkflowApiSecurityExtensions.AddWorkflowApiSecurity</c>.
	/// </remarks>
	public bool DisableAuthorization { get; set; }

	/// <summary>Gets whether the OpenAPI document needs an authorized caller.</summary>
	/// <value>Defaults to <see langword="false"/>: the document is served without a credential.</value>
	/// <remarks>
	/// <para>
	/// The document describes the operations and their shapes and carries no data, and the clients generated from it and the
	/// tools that read it fetch it without a credential, which is why it is open by default.
	/// </para>
	/// <para>
	/// When <see langword="true"/>, the document is served under the policy of the hub list
	/// (<c>WorkflowApiPolicies.HUBS_LIST</c>): a bearer token holding that scope. An API key does not satisfy it. It has no
	/// effect while <see cref="DisableAuthorization"/> is set.
	/// </para>
	/// </remarks>
	public bool RequireAuthorizationForOpenApi { get; set; }

	/// <summary>Gets the configured API keys, each mapped to the scopes it grants.</summary>
	/// <remarks>
	/// Empty by default. The <c>ApiKey</c> authentication scheme is registered unconditionally — the store plane's
	/// policy is pinned to it (see <c>WorkflowApiSecurityExtensions.AddPolicies</c>) and must be able to resolve it
	/// even before any key, static or admin-issued, is configured — so an empty list means every <c>ApiKey</c>-scheme
	/// authentication attempt fails, not that the scheme is absent. A caller that never sends <c>X-API-Key</c> is
	/// unaffected either way: the policy-scheme selector only ever dispatches to <c>ApiKey</c> when that header is
	/// present. A first-party mechanism, not tied to any OIDC vendor — it does not reopen this type's
	/// provider-agnostic decision above.
	/// </remarks>
	public IReadOnlyList<WorkflowApiKeyOptions> ApiKeys { get; set; } = [];

	/// <summary>Gets the throttle on the guessing of API keys.</summary>
	/// <value>The throttle options; on by default (<c>WorkflowApi:Authentication:ApiKeyFailureThrottle</c>).</value>
	public ApiKeyFailureThrottleOptions ApiKeyFailureThrottle { get; set; } = new();
}
