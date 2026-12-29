// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Workflow.Steps.Teams.Internal;

/// <summary>The connection types of the Teams steps.</summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Matches this repo's UPPER_SNAKE_CASE convention for const fields.")]
internal static class TeamsConnectionTypes
{
	/// <summary>The value of the <c>Type</c> setting of the connection of a bot.</summary>
	public const string BOT = "teamsbot";

	/// <summary>The value of the <c>Type</c> setting of the connection of a Workflows webhook.</summary>
	public const string WEBHOOK = "teamswebhook";
}
