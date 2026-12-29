// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Text.Json.Nodes;

using GoldBull.Workflow.Attributes;

namespace GoldBull.Workflow.Steps.Teams;

/// <summary>The input of <c>Teams/PostMessage</c>.</summary>
/// <param name="Connection">The name of a <c>teamsbot</c> connection.</param>
/// <param name="ConversationId">The id of the conversation: a channel, a group chat or a person's chat with the bot.</param>
/// <param name="Text">
/// The text of the message, which Teams is told to show as it is, without formatting. It may be empty when <paramref name="Card"/> is given.
/// </param>
/// <param name="Card">
/// An Adaptive Card that the message shows, or <see langword="null"/> for none. It is sent as it is, so do not put data you do not trust into it.
/// </param>
/// <param name="ReplyToActivityId">The id of the message to reply to, or <see langword="null"/> for a message of its own.</param>
public sealed record TeamsPostMessageRequestV1(
	[ConnectionName("teamsbot")] string Connection,
	string ConversationId,
	string Text,
	JsonObject? Card = null,
	string? ReplyToActivityId = null) : BaseInput;
