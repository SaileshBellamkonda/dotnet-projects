// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Workflow.Steps.Teams;

/// <summary>The result of <c>Teams/PostMessage</c>.</summary>
/// <param name="ConversationId">The conversation that the message is in.</param>
/// <param name="ActivityId">The id of the message, which changes it later.</param>
public sealed record TeamsPostMessageResultV1(
	string ConversationId,
	string ActivityId) : BaseResult;
