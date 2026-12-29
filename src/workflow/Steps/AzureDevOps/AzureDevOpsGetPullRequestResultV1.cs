// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Workflow.Steps.AzureDevOps;

/// <summary>The result of <c>AzureDevOps/GetPullRequest</c>.</summary>
/// <param name="PullRequestId">The id of the pull request.</param>
/// <param name="Url">The address of the pull request in the browser.</param>
/// <param name="Status">The status: <c>active</c>, <c>abandoned</c> or <c>completed</c>, which is merged.</param>
/// <param name="Title">The title.</param>
/// <param name="IsDraft">Whether it is a draft.</param>
/// <param name="SourceBranch">The name of the branch with the changes, without <c>refs/heads/</c>.</param>
/// <param name="TargetBranch">The name of the branch that the changes go into, without <c>refs/heads/</c>.</param>
[SuppressMessage("Design", "CA1056:URI-like properties should not be strings", Justification = "Text that Azure DevOps sent, with secrets taken out, which need not parse.")]
[SuppressMessage("Design", "CA1054:URI-like parameters should not be strings", Justification = "Text that Azure DevOps sent, with secrets taken out, which need not parse.")]
public sealed record AzureDevOpsGetPullRequestResultV1(
	long PullRequestId,
	string Url,
	string Status,
	string? Title,
	bool IsDraft,
	string? SourceBranch,
	string? TargetBranch) : BaseResult;
