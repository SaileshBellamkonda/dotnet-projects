// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Text.Json.Nodes;

using GoldBull.Workflow.Attributes;

namespace GoldBull.Workflow.Steps.Teams;

/// <summary>The input of <c>Teams/UpdateMessage</c>.</summary>
/// <param name="Connection">The name of a <c>teamsbot</c> connection.</param>
/// <param name="ConversationId">The conversation that the message is in.</param>
/// <param name="ActivityId">The id of the message, as posting it returned it.</param>
/// <param name="Text">
/// The new text, which Teams is told to show as it is, without formatting. It may be empty when <paramref name="Card"/> is given.
/// </param>
/// <param name="Card">
/// The new Adaptive Card, or <see langword="null"/> for a message without one. It is sent as it is, so do not put data you do not trust into it.
/// </param>
public sealed record TeamsUpdateMessageRequestV1(
	[ConnectionName("teamsbot")] string Connection,
	string ConversationId,
	string ActivityId,
	string Text,
	JsonObject? Card = null) : BaseInput;
