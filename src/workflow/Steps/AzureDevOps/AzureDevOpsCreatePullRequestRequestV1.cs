// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using GoldBull.Workflow.Attributes;

namespace GoldBull.Workflow.Steps.AzureDevOps;

/// <summary>The input of <c>AzureDevOps/CreatePullRequest</c>.</summary>
/// <param name="Connection">The name of an <c>azuredevops</c> connection.</param>
/// <param name="Project">The name or id of the project.</param>
/// <param name="Repository">The name or id of the repository in the project.</param>
/// <param name="Title">The title.</param>
/// <param name="SourceBranch">The name of the branch with the changes, with or without <c>refs/heads/</c>.</param>
/// <param name="TargetBranch">The name of the branch that the changes go into, with or without <c>refs/heads/</c>.</param>
/// <param name="Description">
/// The description, or <see langword="null"/> for none. It is Markdown and is sent as written, so Azure DevOps acts on what it holds, such as a
/// mention or <c>Fixes #123</c>.
/// </param>
public sealed record AzureDevOpsCreatePullRequestRequestV1(
	[ConnectionName("azuredevops")] string Connection,
	string Project,
	string Repository,
	string Title,
	string SourceBranch,
	string TargetBranch,
	string? Description = null) : BaseInput;
