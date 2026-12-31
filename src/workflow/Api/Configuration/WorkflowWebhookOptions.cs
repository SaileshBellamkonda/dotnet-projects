// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Workflow.Api.Configuration;

/// <summary>
/// Configures one webhook: how its deliveries are verified and what a verified delivery does.
/// </summary>
/// <remarks>
/// Bound from <c>WorkflowApi:Webhooks:{name}</c>; the name is part of the route, of the secret definition and of the instance
/// id, so it follows the rule of a connection name. The host refuses to start with an invalid hook.
/// <para>
/// Settable properties, not <c>init</c>, see <see cref="WorkflowApiOptions"/>'s remarks on the configuration binder.
/// </para>
/// </remarks>
public sealed class WorkflowWebhookOptions
{
	/// <summary>The largest body any hook may accept, in bytes.</summary>
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores",
		Justification = "Matches this repo's UPPER_SNAKE_CASE convention for const fields.")]
	public const int HARD_MAX_BODY_BYTES = 4 * 1024 * 1024;

	/// <summary>Gets or sets the task hub the hook starts workflows in or raises events in.</summary>
	/// <value>A name of <see cref="WorkflowApiOptions.TaskHubs"/>. Required.</value>
	public string TaskHub { get; set; } = string.Empty;

	/// <summary>Gets or sets the name of the scheme that verifies a delivery.</summary>
	/// <value>
	/// <c>GitHub</c>, <c>Slack</c>, <c>Stripe</c>, <c>StandardWebhooks</c>, <c>HmacHeader</c>, <c>Bearer</c>, <c>Basic</c> or the
	/// name of a registered <see cref="IWorkflowWebhookSignatureScheme"/>. Required, with no default.
	/// </value>
	public string Scheme { get; set; } = string.Empty;

	/// <summary>Gets or sets the reference to the secret of the sender.</summary>
	/// <value>
	/// A <c>secret:</c> reference such as <c>secret:env:GITHUB_HOOK</c>; a literal value is refused. Required. A built-in signed
	/// scheme ignores a key under 16 bytes, and a token scheme a token under 32 characters.
	/// </value>
	public string Secret { get; set; } = string.Empty;

	/// <summary>Gets or sets the reference to the secret being rotated out, which is accepted as well.</summary>
	/// <value>A <c>secret:</c> reference, or <see langword="null"/> for none.</value>
	public string? PreviousSecret { get; set; }

	/// <summary>Gets or sets what a verified delivery does.</summary>
	/// <value>Defaults to <see cref="WorkflowWebhookAction.Start"/>.</value>
	public WorkflowWebhookAction Action { get; set; } = WorkflowWebhookAction.Start;

	/// <summary>Gets or sets the workflow the delivery starts, or the workflow the target of an event must run.</summary>
	/// <value>Required. The event relay and the entity call are refused.</value>
	public string WorkflowName { get; set; } = string.Empty;

	/// <summary>Gets or sets the version of the workflow to start.</summary>
	/// <value>The unversioned registration when <see langword="null"/>.</value>
	public string? WorkflowVersion { get; set; }

	/// <summary>Gets or sets the fairness key of the instances the hook starts.</summary>
	/// <value>
	/// The key, at most 200 characters, or <see langword="null"/> for none. It comes only from the configuration, never from
	/// the delivery. An instance that relays an event carries it too.
	/// </value>
	public string? FairnessKey { get; set; }

	/// <summary>Gets or sets the name of the event a <see cref="WorkflowWebhookAction.RaiseEvent"/> hook raises.</summary>
	public string? EventName { get; set; }

	/// <summary>Gets or sets the JMESPath expression that names the instance a <see cref="WorkflowWebhookAction.RaiseEvent"/> hook raises the event on.</summary>
	/// <value>Required for <see cref="WorkflowWebhookAction.RaiseEvent"/> and refused for <see cref="WorkflowWebhookAction.Start"/>.</value>
	public string? InstanceIdExpression { get; set; }

	/// <summary>Gets or sets a JMESPath expression over the delivery; a delivery for which it is not true is accepted and ignored.</summary>
	public string? Filter { get; set; }

	/// <summary>Gets or sets a JMESPath expression over the delivery that builds the input of the workflow or the data of the event.</summary>
	/// <value>The whole delivery, a <see cref="WorkflowWebhookEvent"/>, when <see langword="null"/>.</value>
	public string? Input { get; set; }

	/// <summary>Gets or sets how far the timestamp of a signed delivery may be from the clock of the server, either way.</summary>
	/// <value>Defaults to five minutes; at most one hour.</value>
	public TimeSpan Tolerance { get; set; } = TimeSpan.FromMinutes(5);

	/// <summary>Gets or sets the largest body the hook accepts, in bytes.</summary>
	/// <value>Defaults to 1 MiB; at most <see cref="HARD_MAX_BODY_BYTES"/>, because the body goes into history.</value>
	public int MaxBodyBytes { get; set; } = 1024 * 1024;

	/// <summary>Gets or sets how often a delivery whose instances all failed may be started again.</summary>
	/// <value>Defaults to 3, from 1 to 10. 1 never starts a failed delivery again.</value>
	public int MaxStartAttempts { get; set; } = 3;

	/// <summary>Gets or sets the window after which the same content counts as a new delivery.</summary>
	/// <value>No window when <see langword="null"/>: the same content is one delivery for as long as its instance is retained.</value>
	public TimeSpan? DeduplicationWindow { get; set; }

	/// <summary>Gets or sets the user name of the <c>Basic</c> scheme.</summary>
	public string? UserName { get; set; }

	/// <summary>Gets or sets a value indicating whether a token scheme is accepted over plain HTTP.</summary>
	/// <value>Defaults to <see langword="false"/>.</value>
	public bool AllowInsecureTransport { get; set; }

	/// <summary>Gets or sets the settings of the <c>HmacHeader</c> scheme.</summary>
	public WorkflowWebhookHmacOptions? Hmac { get; set; }

	/// <summary>Gets or sets the request headers copied into the delivery.</summary>
	/// <value>
	/// Empty by default. <c>Authorization</c>, <c>Proxy-Authorization</c>, <c>Cookie</c> and the headers that carry the secrets or
	/// signatures of the scheme are refused.
	/// </value>
	public IReadOnlyList<string> AllowedHeaders { get; set; } = [];
}
