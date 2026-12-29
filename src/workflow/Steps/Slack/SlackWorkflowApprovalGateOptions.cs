// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Workflow.Steps.Slack;

/// <summary>Says which approvals of a task hub the Slack approval gate shows, and where.</summary>
public sealed class SlackWorkflowApprovalGateOptions
{
	/// <summary>Gets or sets the task hub of the approvals, which the buttons of a card send back.</summary>
	/// <value>The name of the hub of the store whose approvals the gate is given. It has no default.</value>
	public string TaskHub { get; set; } = string.Empty;

	/// <summary>Gets or sets the name of the <c>slack</c> connection that posts the cards.</summary>
	/// <value>The default is <c>slack</c>.</value>
	public string Connection { get; set; } = "slack";

	/// <summary>Gets the channel of each approval group.</summary>
	/// <value>
	/// The channel, as its id or its name, under the name of the group. Group names compare ignoring case. An approval of a group without an entry
	/// is not shown, and its description does not leave the deployment.
	/// </value>
	public IDictionary<string, string> Routes { get; } = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
}
