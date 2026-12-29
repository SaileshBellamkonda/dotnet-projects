// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Workflow.Steps.Slack.Internal;

/// <summary>The answer of <c>users.lookupByEmail</c>.</summary>
/// <param name="Ok">Whether Slack did what was asked.</param>
/// <param name="Error">The error code of a refused call.</param>
/// <param name="User">The user that was found.</param>
internal sealed record SlackUserReply(bool Ok, string? Error, SlackUser? User) : SlackReply(Ok, Error);
