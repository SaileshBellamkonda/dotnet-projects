// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Workflow.Steps.Slack.Internal;

/// <summary>What every answer of the Slack Web API holds.</summary>
/// <param name="Ok">Whether Slack did what was asked.</param>
/// <param name="Error">The error code of a refused call.</param>
internal record SlackReply(bool Ok, string? Error);
