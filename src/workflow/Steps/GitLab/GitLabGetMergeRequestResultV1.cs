// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Workflow.Steps.GitLab;

/// <summary>The result of <c>GitLab/GetMergeRequest</c>.</summary>
/// <param name="Iid">The number of the merge request in the project, which GitLab calls <c>iid</c>.</param>
/// <param name="Url">The address of the merge request in the browser.</param>
/// <param name="State">The state: <c>opened</c>, <c>closed</c>, <c>locked</c> or <c>merged</c>.</param>
/// <param name="Title">The title.</param>
/// <param name="IsDraft">Whether it is a draft.</param>
/// <param name="IsMerged">Whether it is merged.</param>
/// <param name="SourceBranch">The branch with the changes.</param>
/// <param name="TargetBranch">The branch that the changes go into.</param>
[SuppressMessage("Design", "CA1056:URI-like properties should not be strings", Justification = "Text that GitLab sent, with secrets taken out, which need not parse.")]
[SuppressMessage("Design", "CA1054:URI-like parameters should not be strings", Justification = "Text that GitLab sent, with secrets taken out, which need not parse.")]
public sealed record GitLabGetMergeRequestResultV1(
	long Iid,
	string Url,
	string State,
	string? Title,
	bool IsDraft,
	bool IsMerged,
	string? SourceBranch,
	string? TargetBranch) : BaseResult;
