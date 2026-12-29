// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Workflow.Triggers;

/// <summary>How one subscription turns its messages into workflow starts or events.</summary>
/// <remarks>
/// Every expression is JMESPath and sees the message as a <see cref="WorkflowMessageEvent"/> with camel case member names,
/// for example <c>body.orderId</c> or <c>headers."x-tenant"</c>. The workflow and event names come only from here, never
/// from a message.
/// </remarks>
public sealed class WorkflowTriggerOptions
{
	/// <summary>Gets or sets what a message does. Defaults to <see cref="WorkflowTriggerAction.Start"/>.</summary>
	/// <value>The action of the subscription.</value>
	public WorkflowTriggerAction Action { get; set; }

	/// <summary>Gets or sets the name of the workflow that is started, or that receives the event.</summary>
	/// <value>The workflow name.</value>
	public string WorkflowName { get; set; } = "";

	/// <summary>Gets or sets the version of the workflow to start.</summary>
	/// <value>The version, or <see langword="null"/> for the unversioned registration.</value>
	public string? WorkflowVersion { get; set; }

	/// <summary>Gets or sets the name of the event to raise, for <see cref="WorkflowTriggerAction.RaiseEvent"/>.</summary>
	/// <value>The event name, or <see langword="null"/> for a subscription that starts workflows.</value>
	public string? EventName { get; set; }

	/// <summary>Gets or sets the expression that gives the key of a message, by which a repeated message is known.</summary>
	/// <value>
	/// The expression, or <see langword="null"/> to use the message id. A set expression decides alone: a message for which
	/// it gives no string or number, or a blank one, is rejected, whether it has an id or not.
	/// </value>
	public string? MessageKeyExpression { get; set; }

	/// <summary>Gets or sets the expression that addresses the instance.</summary>
	/// <value>
	/// The expression. For <see cref="WorkflowTriggerAction.Start"/> its value takes the place of the hash in the derived
	/// instance id, and <see langword="null"/> keeps the hash. For <see cref="WorkflowTriggerAction.RaiseEvent"/> it names
	/// the target instance and is required.
	/// </value>
	public string? InstanceIdExpression { get; set; }

	/// <summary>Gets or sets the expression a message has to make true to be handled.</summary>
	/// <value>The expression, or <see langword="null"/> to handle every message. Any result but <c>true</c> filters the message out.</value>
	public string? Filter { get; set; }

	/// <summary>Gets or sets the expression that gives the workflow input or the event data.</summary>
	/// <value>The expression, or <see langword="null"/> to pass the whole event.</value>
	public string? Input { get; set; }

	/// <summary>Gets the names of the message headers that are passed on. No other header is.</summary>
	/// <value>
	/// The header names; empty by default. A name is looked up as the consumer's headers compare names, and the event holds
	/// it as written here.
	/// </value>
	public IList<string> HeaderAllowList { get; } = [];

	/// <summary>Gets or sets the largest body that is parsed, in bytes. Defaults to 262,144.</summary>
	/// <value>The limit in bytes.</value>
	public int MaxBodyBytes { get; set; } = 262_144;

	/// <summary>Gets or sets how many messages a consumer holds unacknowledged at once. Defaults to eight.</summary>
	/// <value>The number of messages.</value>
	public int MaxConcurrency { get; set; } = 8;

	/// <summary>Gets or sets how often a message that keeps failing is tried before it is rejected. Defaults to ten.</summary>
	/// <value>The number of tries. A try that found the store unavailable does not count.</value>
	public int MaxDispatchAttempts { get; set; } = 10;

	/// <summary>Gets or sets how long a missing target instance is looked for again. Defaults to five minutes.</summary>
	/// <value>The time span.</value>
	public TimeSpan MissingTargetRetry { get; set; } = TimeSpan.FromMinutes(5);

	/// <summary>Gets the delays between repeated attempts.</summary>
	/// <value>The delays.</value>
	public WorkflowTriggerBackoff Backoff { get; } = new();

	/// <summary>Gets or sets the service key of the workflow client and store to use.</summary>
	/// <value>The key, or <see langword="null"/> for the unkeyed registrations.</value>
	public string? ClientServiceKey { get; set; }
}
