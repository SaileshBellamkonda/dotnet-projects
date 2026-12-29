// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Workflow.Steps.GitHub;

/// <summary>The result of <c>GitHub/CreatePullRequest</c>.</summary>
/// <param name="Number">The number of the pull request in the repository.</param>
/// <param name="Url">The address of the pull request in the browser.</param>
/// <param name="State">The state of the pull request, <c>open</c> or <c>closed</c>.</param>
/// <param name="AlreadyExisted">Whether the pull request was there before the step ran, so that the step created nothing.</param>
[SuppressMessage("Design", "CA1056:URI-like properties should not be strings", Justification = "Text that GitHub sent, with secrets taken out, which need not parse.")]
[SuppressMessage("Design", "CA1054:URI-like parameters should not be strings", Justification = "Text that GitHub sent, with secrets taken out, which need not parse.")]
public sealed record GitHubCreatePullRequestResultV1(
	long Number,
	string Url,
	string State,
	bool AlreadyExisted) : BaseResult;
