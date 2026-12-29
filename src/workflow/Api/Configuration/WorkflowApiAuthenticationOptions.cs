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

	/// <summary>Gets or sets the claim types whose values together name a person, for approval decisions and schedule changes.</summary>
	/// <value>Empty by default, with which the <c>sub</c> claim names the person.</value>
	/// <remarks>
	/// <para>
	/// Set it where <c>sub</c> does not name a person the same way for every application, as with Microsoft Entra ID, whose
	/// <c>tid</c> and <c>oid</c> do. Every listed claim has to be on the caller exactly once, not blank and without a
	/// <c>/</c>; the values are joined with <c>/</c> in the listed order. There is no fallback to <c>sub</c>, which is not
	/// needed then. A caller whose client id claim equals <c>sub</c> or one of the values is an application and stays
	/// refused, as does one with <c>idtyp</c> of <c>app</c>, so no client id claim belongs in this list.
	/// </para>
	/// <para>
	/// The default <see cref="IWorkflowApprovalUserResolver"/> reads it; a resolver of the host does as it likes. A chat
	/// user's principal needs the same claims. The claims together have to name one person, and the host fails at start on a
	/// blank or repeated claim type and on <c>oid</c> without <c>tid</c>, as an object id means something only inside its
	/// tenant.
	/// </para>
	/// <para>
	/// Recorded decisions keep the form they were recorded in. Changing this list changes what a person is called from then
	/// on, so that the same person no longer matches an earlier record where two people are compared.
	/// </para>
	/// </remarks>
	public IReadOnlyList<string> ApproverIdClaimTypes { get; set; } = [];

	/// <summary>Gets or sets the claims a caller needs to count as a person, as the principal holds them.</summary>
	/// <value>Empty by default.</value>
	/// <remarks>
	/// <para>
	/// A caller that lacks one, or holds it blank, is given no approver id, with or without
	/// <see cref="ApproverIdClaimTypes"/>. With Microsoft Entra ID list <c>scp</c>, which only user tokens carry: an
	/// application's token without the optional claim <c>idtyp</c> otherwise counts as a person. A chat user's principal
	/// needs these claims too.
	/// </para>
	/// </remarks>
	public IReadOnlyList<string> RequiredUserClaimTypes { get; set; } = [];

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
