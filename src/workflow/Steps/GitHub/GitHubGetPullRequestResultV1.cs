// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Workflow.Steps.GitHub;

/// <summary>The result of <c>GitHub/GetPullRequest</c>.</summary>
/// <param name="Number">The number of the pull request in the repository.</param>
/// <param name="Url">The address of the pull request in the browser.</param>
/// <param name="State">The state of the pull request, <c>open</c> or <c>closed</c>.</param>
/// <param name="Title">The title, cut to a bounded length, or <see langword="null"/> when GitHub names none.</param>
/// <param name="IsDraft">Whether the pull request is a draft.</param>
/// <param name="IsMerged">Whether the pull request is merged.</param>
/// <param name="HeadBranch">The branch that holds the changes, or <see langword="null"/> when GitHub names none.</param>
/// <param name="BaseBranch">The branch that the changes go into, or <see langword="null"/> when GitHub names none.</param>
[SuppressMessage("Design", "CA1056:URI-like properties should not be strings", Justification = "Text that GitHub sent, with secrets taken out, which need not parse.")]
[SuppressMessage("Design", "CA1054:URI-like parameters should not be strings", Justification = "Text that GitHub sent, with secrets taken out, which need not parse.")]
public sealed record GitHubGetPullRequestResultV1(
	long Number,
	string Url,
	string State,
	string? Title,
	bool IsDraft,
	bool IsMerged,
	string? HeadBranch,
	string? BaseBranch) : BaseResult;
