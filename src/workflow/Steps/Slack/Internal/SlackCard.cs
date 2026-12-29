// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Text.Json.Nodes;

namespace GoldBull.Workflow.Steps.Slack.Internal;

/// <summary>A message that shows an approval.</summary>
/// <param name="Text">The fixed text of the message, which Slack shows in notifications.</param>
/// <param name="Blocks">The Block Kit blocks of the message.</param>
internal sealed record SlackCard(string Text, JsonArray Blocks);
