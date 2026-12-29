// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Workflow.Steps.Slack.Internal;

/// <summary>The answer of <c>chat.postMessage</c> and of <c>chat.update</c>.</summary>
/// <param name="Ok">Whether Slack did what was asked.</param>
/// <param name="Error">The error code of a refused call.</param>
/// <param name="Channel">The id of the channel of the message.</param>
/// <param name="Ts">The timestamp of the message.</param>
internal sealed record SlackMessageReply(bool Ok, string? Error, string? Channel, string? Ts) : SlackReply(Ok, Error);
