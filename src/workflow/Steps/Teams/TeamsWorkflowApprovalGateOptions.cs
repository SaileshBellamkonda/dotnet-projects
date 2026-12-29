// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Workflow.Steps.Teams;

/// <summary>Says which approvals of a task hub the Teams approval gate shows, and where.</summary>
public sealed class TeamsWorkflowApprovalGateOptions
{
	/// <summary>Gets or sets the task hub of the approvals, which the cards send back or link to.</summary>
	/// <value>The name of the hub of the store whose approvals the gate is given. It has no default.</value>
	public string TaskHub { get; set; } = string.Empty;

	/// <summary>Gets the route of each approval group.</summary>
	/// <value>
	/// The route under the name of the group. Group names compare ignoring case. An approval of a group without an entry is not shown, and its
	/// description does not leave the deployment.
	/// </value>
	public IDictionary<string, TeamsApprovalRoute> Routes { get; } = new Dictionary<string, TeamsApprovalRoute>(StringComparer.OrdinalIgnoreCase);

	/// <summary>Gets or sets the base address of the approvals screen, which the card of a webhook opens.</summary>
	/// <value>
	/// An HTTPS address without query or fragment, or <see langword="null"/> when no route is a webhook. The card opens
	/// <c>hubs/{hub}/approvals/{approvalId}</c> below it.
	/// </value>
	public Uri? ApprovalsScreenAddress { get; set; }
}
