// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using GoldBull.Workflow.Attributes;

namespace GoldBull.Workflow.Steps.AzureDevOps;

/// <summary>The input of <c>AzureDevOps/GetPullRequest</c>.</summary>
/// <param name="Connection">The name of an <c>azuredevops</c> connection.</param>
/// <param name="Project">The name or id of the project.</param>
/// <param name="Repository">The name or id of the repository in the project.</param>
/// <param name="PullRequestId">The id of the pull request.</param>
public sealed record AzureDevOpsGetPullRequestRequestV1(
	[ConnectionName("azuredevops")] string Connection,
	string Project,
	string Repository,
	long PullRequestId) : BaseInput;
