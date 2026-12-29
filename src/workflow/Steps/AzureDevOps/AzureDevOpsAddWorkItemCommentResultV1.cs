// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Workflow.Steps.AzureDevOps;

/// <summary>The result of <c>AzureDevOps/AddWorkItemComment</c>.</summary>
/// <param name="CommentId">The id of the comment.</param>
/// <param name="AlreadyExisted">Whether the step found one and created nothing.</param>
public sealed record AzureDevOpsAddWorkItemCommentResultV1(
	long CommentId,
	bool AlreadyExisted) : BaseResult;
