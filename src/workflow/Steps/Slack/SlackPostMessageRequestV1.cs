// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Text.Json.Nodes;

using GoldBull.Workflow.Attributes;

namespace GoldBull.Workflow.Steps.Slack;

/// <summary>The input of <c>Slack/PostMessage</c>.</summary>
/// <param name="Connection">The name of a <c>slack</c> connection.</param>
/// <param name="Channel">The channel, as its id or its name, or the id of a user for a direct message.</param>
/// <param name="Text">
/// The text of the message, which Slack also shows in notifications when there are blocks. <c>&amp;</c>, <c>&lt;</c> and <c>&gt;</c> are escaped,
/// so it holds no mention and no labelled link, and Slack is told not to format it and not to make links. Slack can still show a bare address
/// as a link.
/// </param>
/// <param name="Blocks">
/// The Block Kit blocks of the message, or <see langword="null"/> for none. They are sent as they are, so do not put data you do not trust into them.
/// </param>
/// <param name="ThreadTimestamp">The timestamp of the message to answer in its thread, or <see langword="null"/> for a message of its own.</param>
public sealed record SlackPostMessageRequestV1(
	[ConnectionName("slack")] string Connection,
	string Channel,
	string Text,
	JsonArray? Blocks = null,
	string? ThreadTimestamp = null) : BaseInput;
