// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Workflow.Steps.Jira;

/// <summary>The result of <c>JiraServiceDesk/AddComment</c>.</summary>
/// <param name="CommentId">The id of the comment.</param>
/// <param name="Public">Whether the customer sees the comment.</param>
/// <param name="AlreadyExisted">Whether the step found one and created nothing.</param>
public sealed record JiraServiceDeskAddCommentResultV1(
	string CommentId,
	bool Public,
	bool AlreadyExisted) : BaseResult;
