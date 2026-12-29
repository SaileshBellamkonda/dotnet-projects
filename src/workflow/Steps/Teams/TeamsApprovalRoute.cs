// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Workflow.Steps.Teams;

/// <summary>Where the Teams approval gate shows the approvals of one group: a conversation of a bot, or a webhook.</summary>
public sealed class TeamsApprovalRoute
{
	/// <summary>Gets or sets the name of the connection that posts the cards.</summary>
	/// <value>A <c>teamsbot</c> connection when <see cref="ConversationId"/> is set, and a <c>teamswebhook</c> connection when it is not.</value>
	public string Connection { get; set; } = string.Empty;

	/// <summary>Gets or sets the conversation that the bot posts to.</summary>
	/// <value>The id of the conversation, or <see langword="null"/> for a webhook, whose channel is part of its address.</value>
	public string? ConversationId { get; set; }
}
