// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Text.Json.Nodes;

namespace GoldBull.Workflow.Steps.Slack.Internal;

/// <summary>The body of <c>chat.postMessage</c> and of <c>chat.update</c>; a <see langword="null"/> member is left out.</summary>
/// <param name="Channel">The channel.</param>
/// <param name="Text">The text, already escaped.</param>
/// <param name="Ts">The timestamp of the message that is changed.</param>
/// <param name="Blocks">The blocks, as the author of the workflow wrote them.</param>
/// <param name="ThreadTs">The timestamp of the message that is answered.</param>
/// <param name="Parse">How Slack treats names and addresses in the text.</param>
/// <param name="Mrkdwn">Whether Slack formats the text; only <c>chat.postMessage</c> takes it.</param>
internal sealed record SlackMessageBody(string Channel, string Text, string? Ts, JsonArray? Blocks, string? ThreadTs, string? Parse, bool? Mrkdwn);
