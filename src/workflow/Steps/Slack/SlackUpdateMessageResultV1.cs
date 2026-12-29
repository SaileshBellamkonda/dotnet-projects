// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Workflow.Steps.Slack;

/// <summary>The result of <c>Slack/UpdateMessage</c>.</summary>
/// <param name="Channel">The id of the channel the message is in.</param>
/// <param name="Timestamp">The timestamp of the message, which names it within the channel.</param>
public sealed record SlackUpdateMessageResultV1(
	string Channel,
	string Timestamp) : BaseResult;
