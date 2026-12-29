// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Workflow.Steps.Slack.Internal;

/// <summary>The connection type of the Slack steps.</summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Matches this repo's UPPER_SNAKE_CASE convention for const fields.")]
internal static class SlackConnectionType
{
	/// <summary>The value of the <c>Type</c> setting of a Slack connection.</summary>
	public const string NAME = "slack";
}
