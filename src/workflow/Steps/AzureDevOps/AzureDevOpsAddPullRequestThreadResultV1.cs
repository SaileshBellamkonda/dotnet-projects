// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Workflow.Steps.AzureDevOps;

/// <summary>The result of <c>AzureDevOps/AddPullRequestThread</c>.</summary>
/// <param name="ThreadId">The id of the thread.</param>
/// <param name="AlreadyExisted">Whether the step found one and created nothing.</param>
public sealed record AzureDevOpsAddPullRequestThreadResultV1(
	long ThreadId,
	bool AlreadyExisted) : BaseResult;
