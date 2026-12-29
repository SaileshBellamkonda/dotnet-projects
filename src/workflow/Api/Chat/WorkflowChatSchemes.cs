// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Workflow.Api.Chat;

/// <summary>The authentication schemes of the chat callbacks.</summary>
internal static class WorkflowChatSchemes
{
	/// <summary>The scheme that validates the token the Bot Connector sends for a Teams activity.</summary>
	public const string TEAMS = "GoldBull.Workflow.Api.TeamsBot";
}
