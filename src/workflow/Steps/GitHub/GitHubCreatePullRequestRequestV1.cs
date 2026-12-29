// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using GoldBull.Workflow.Attributes;

namespace GoldBull.Workflow.Steps.GitHub;

/// <summary>The input of <c>GitHub/CreatePullRequest</c>.</summary>
/// <param name="Connection">The name of a <c>github</c> connection.</param>
/// <param name="Owner">The user or organization that owns the repository.</param>
/// <param name="Repository">The name of the repository.</param>
/// <param name="Title">The title of the pull request.</param>
/// <param name="HeadBranch">The branch that holds the changes. A branch of a fork is written as <c>owner:branch</c>.</param>
/// <param name="BaseBranch">The branch that the changes go into.</param>
/// <param name="Body">The text of the pull request as Markdown, or <see langword="null"/> for none.</param>
/// <param name="Draft">Whether the pull request is opened as a draft.</param>
public sealed record GitHubCreatePullRequestRequestV1(
	[ConnectionName("github")] string Connection,
	string Owner,
	string Repository,
	string Title,
	string HeadBranch,
	string BaseBranch,
	string? Body = null,
	bool Draft = false) : BaseInput;
