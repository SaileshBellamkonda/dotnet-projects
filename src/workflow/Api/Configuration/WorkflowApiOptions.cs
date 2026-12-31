// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Workflow.Api.Configuration;

/// <summary>
/// Configures the workflow REST API: its route prefix, the task hubs it serves, and how callers authenticate.
/// </summary>
/// <remarks>
/// Bound from the <c>WorkflowApi</c> configuration section at startup.
/// <para>
/// <strong>Settable properties, not <c>init</c>, and that is forced rather than sloppy.</strong> The
/// configuration binder populates a nested object by binding <em>into the instance the parent already exposes</em>,
/// and an <c>init</c> accessor is only callable from an object initializer — so an <c>init</c>-only nested option
/// binds to nothing and silently keeps its default. That failure is invisible: the app starts, the setting is
/// simply ignored, and in this type the ignored setting decides whether authorization is enforced.
/// </para>
/// <para>
/// <strong>Public, unlike its siblings.</strong> A host must bind this before <c>Build()</c> and read
/// <see cref="TaskHubs"/> to select a storage provider per hub — see
/// <c>WorkflowApiServiceCollectionExtensions.AddWorkflowApi</c> — so the type crosses the library boundary.
/// <see cref="TaskHubOptions"/>, <see cref="WorkflowApiAuthenticationOptions"/> and <see cref="WorkflowApiCorsOptions"/>
/// are public for the same reason: they appear on this type's public properties.
/// </para>
/// </remarks>
public sealed class WorkflowApiOptions
{
	/// <summary>The configuration section this binds from.</summary>
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores",
		Justification = "Matches this repo's UPPER_SNAKE_CASE convention for const fields; only enforced by CA1707 now that the type became public to cross the library/host boundary.")]
	public const string SECTION_NAME = "WorkflowApi";

	/// <summary>Gets the prefix every route sits under.</summary>
	/// <value>Defaults to <c>/v1/api</c>.</value>
	public string RoutePrefix { get; set; } = "/v1/api";

	/// <summary>Gets the task hubs this API serves, keyed by the name that appears in the <c>{taskHub}</c> route segment.</summary>
	/// <remarks>
	/// <strong>The route surface is multi-tenant from the first commit, deliberately.</strong> Adding a
	/// <c>{taskHub}</c> segment later would break every generated client, so it is present even for a deployment
	/// that only ever configures one hub. Each entry becomes a keyed store registration, which is the seam
	/// <c>AddPostgreSqlWorkflowStore</c> already offers — no new multi-tenancy machinery is introduced here.
	/// </remarks>
	public IReadOnlyDictionary<string, TaskHubOptions> TaskHubs { get; set; } = new Dictionary<string, TaskHubOptions>(StringComparer.OrdinalIgnoreCase);

	/// <summary>Gets the webhooks the API receives, keyed by the name that appears in the <c>webhooks/{hook}</c> route segment.</summary>
	/// <remarks>Empty by default. A host that maps them calls <c>MapWorkflowWebhookApi</c> and registers the connection services, which read the secrets.</remarks>
	public IReadOnlyDictionary<string, WorkflowWebhookOptions> Webhooks { get; set; } = new Dictionary<string, WorkflowWebhookOptions>(StringComparer.OrdinalIgnoreCase);

	/// <summary>Gets how callers authenticate.</summary>
	public WorkflowApiAuthenticationOptions Authentication { get; set; } = new();

	/// <summary>Gets which browser origins may call the control and admin planes and the approval routes directly.</summary>
	/// <remarks>Opt-in: with no origin listed the API configures no CORS at all.</remarks>
	public WorkflowApiCorsOptions Cors { get; set; } = new();

	/// <summary>Gets whether a host should map the store-plane endpoints alongside the control plane.</summary>
	/// <value>Defaults to <see langword="false"/>.</value>
	/// <remarks>
	/// Opt-in and read by the host, not by <c>AddWorkflowApi</c>/<c>MapWorkflowApi</c> themselves — mapping the
	/// store plane is a separate call (<c>MapWorkflowStoreApi</c>) a host makes explicitly, the same way this
	/// type never decides which storage provider to register. This flag only spares a host the trouble of reading
	/// its own ad-hoc config key for that decision.
	/// </remarks>
	public bool EnableStore { get; set; }

	/// <summary>Gets whether a host should map the admin-plane endpoints alongside the control plane.</summary>
	/// <value>Defaults to <see langword="false"/>.</value>
	/// <remarks>
	/// Opt-in for the same reason as <see cref="EnableStore"/>, and independent of it: a deployment may run
	/// worker dispatch without ever exposing hub creation/deletion over HTTP, or vice versa during provisioning.
	/// See <c>MapWorkflowAdminApi</c>.
	/// </remarks>
	public bool EnableAdmin { get; set; }

	/// <summary>Gets whether a host should map the approval endpoints alongside the control plane.</summary>
	/// <value>Defaults to <see langword="false"/>.</value>
	/// <remarks>
	/// Opt-in and read by the host, like <see cref="EnableStore"/>: nothing about approvals is served until a host calls
	/// <c>MapWorkflowApprovalApi</c>. A host that does also registers an <see cref="IWorkflowApprovalAuthorizer"/>, without
	/// which every caller belongs to no approval group.
	/// </remarks>
	public bool EnableApprovals { get; set; }

	/// <summary>Gets or sets a value indicating whether the host serves the schedule routes. Off by default.</summary>
	/// <remarks>
	/// The host reads this to decide whether to call <c>MapWorkflowScheduleApi</c>. The routes only manage schedules; a
	/// scheduler (<c>AddWorkflowScheduler</c>) has to run for them to start anything.
	/// </remarks>
	public bool EnableSchedules { get; set; }

	/// <summary>Gets or sets a value indicating whether the host serves the limit and fairness routes. Off by default.</summary>
	/// <remarks>
	/// The host reads this to decide whether to call <c>MapWorkflowLimitApi</c>. The routes cover a whole hub and name
	/// tenants, so a caller restricted to some workflow names is refused them.
	/// </remarks>
	public bool EnableLimits { get; set; }

	/// <summary>Gets or sets a value indicating whether a caller may choose the fairness key of what it starts. Off by default.</summary>
	/// <value>
	/// Where it is off, the <c>fairnessKey</c> of a start or a schedule is ignored and the key comes from the registered
	/// <see cref="IWorkflowFairnessKeyResolver"/>. Where it is on, a key in the body wins over the resolver.
	/// </value>
	/// <remarks>Turn it on only where every caller is trusted to say which tenant its work counts against.</remarks>
	public bool AllowCallerFairnessKey { get; set; }

	/// <summary>Gets or sets whether the API serves the connectors published to a task hub. Off by default.</summary>
	/// <value>
	/// See <c>MapWorkflowConnectorApi</c>. The host reads this to decide whether to call it, and a route answers only while it is set.
	/// On its own it opens the list and the view, both of which need the <c>workflow.connectors.read</c> scope.
	/// </value>
	public bool EnableConnectors { get; set; }

	/// <summary>Gets or sets whether connectors can be validated, imported, published, retired, blocked and tested. Off by default.</summary>
	/// <value>
	/// Needs <see cref="EnableConnectors"/> as well. A published connector is code that runs with the credentials of a connection,
	/// so this is a choice of its own, and each of these routes also needs the <c>workflow.connectors.publish</c> scope.
	/// </value>
	public bool EnableConnectorPublishing { get; set; }

	/// <summary>Gets how long an events stream may be quiet before the API writes a comment line to it.</summary>
	/// <value>Defaults to 15 seconds. Must be above zero and at most 60 seconds, or <c>AddWorkflowApi</c> refuses it.</value>
	/// <remarks>
	/// The comment (<c>: keepalive</c>) is no event: a reader skips it. It is there for what stands between the reader and the
	/// API, a forwarder or a proxy that cuts a connection that carries nothing, which a UI forwarder does after 100 seconds
	/// unless the request asks for <c>text/event-stream</c>. A quiet stream is normal here, since a change is only signalled
	/// when something happens, so the interval is kept well under that limit. A shorter one costs a few bytes per stream per
	/// interval; it also tells the API sooner that a reader has gone away.
	/// </remarks>
	public TimeSpan EventHeartbeatInterval { get; set; } = TimeSpan.FromSeconds(15);
}
