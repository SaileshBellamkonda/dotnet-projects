// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Workflow.Steps.Slack;

/// <summary>The result of <c>Slack/FindUser</c>.</summary>
/// <param name="UserId">The id of the user.</param>
/// <param name="TeamId">The id of the workspace of the user, or <see langword="null"/> when Slack names none.</param>
/// <param name="Name">The name of the account, cut to a bounded length, or <see langword="null"/> when Slack names none.</param>
/// <param name="IsBot">Whether the user is a bot.</param>
/// <param name="IsDeleted">Whether the account is deactivated.</param>
public sealed record SlackFindUserResultV1(
	string UserId,
	string? TeamId,
	string? Name,
	bool IsBot,
	bool IsDeleted) : BaseResult;
