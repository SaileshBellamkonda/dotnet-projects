// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Text.Json.Nodes;

using GoldBull.Workflow.Attributes;

namespace GoldBull.Workflow.Steps.Slack;

/// <summary>The input of <c>Slack/UpdateMessage</c>.</summary>
/// <param name="Connection">The name of a <c>slack</c> connection.</param>
/// <param name="Channel">The id of the channel the message is in.</param>
/// <param name="Timestamp">The timestamp of the message, as <c>Slack/PostMessage</c> returned it.</param>
/// <param name="Text">
/// The new text of the message, which Slack also shows in notifications when there are blocks. <c>&amp;</c>, <c>&lt;</c> and <c>&gt;</c> are escaped,
/// so it holds no mention and no labelled link. <c>chat.update</c> cannot switch formatting off, so <c>*bold*</c> and the like still apply, and
/// Slack can still show a bare address as a link.
/// </param>
/// <param name="Blocks">
/// The new Block Kit blocks of the message, or <see langword="null"/> for none, which removes the blocks the message had. They are sent as they are,
/// so do not put data you do not trust into them.
/// </param>
public sealed record SlackUpdateMessageRequestV1(
	[ConnectionName("slack")] string Connection,
	string Channel,
	string Timestamp,
	string Text,
	JsonArray? Blocks = null) : BaseInput;
