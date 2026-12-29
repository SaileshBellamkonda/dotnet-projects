// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Workflow.Steps.Slack.Internal;

/// <summary>The members of a Slack user that the steps read.</summary>
/// <param name="Id">The id of the user.</param>
/// <param name="TeamId">The id of the workspace of the user.</param>
/// <param name="Name">The name of the account.</param>
/// <param name="IsBot">Whether the user is a bot.</param>
/// <param name="Deleted">Whether the account is deactivated.</param>
internal sealed record SlackUser(string? Id, string? TeamId, string? Name, bool IsBot, bool Deleted);
