// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using GoldBull.Workflow.Attributes;

namespace GoldBull.Workflow.Steps.GitLab;

/// <summary>The input of <c>GitLab/UpdateIssue</c>.</summary>
/// <param name="Connection">The name of a <c>gitlab</c> connection.</param>
/// <param name="Project">The id of the project, or its path such as <c>group/project</c>.</param>
/// <param name="Iid">The number of the issue in the project, which GitLab calls <c>iid</c>.</param>
/// <param name="Title">The new title, or <see langword="null"/> to keep the title.</param>
/// <param name="State">The new state, <c>opened</c> or <c>closed</c>, or <see langword="null"/> to keep the state.</param>
/// <param name="Labels">The labels that replace those of the issue, or <see langword="null"/> to keep them. An empty list removes all.</param>
public sealed record GitLabUpdateIssueRequestV1(
	[ConnectionName("gitlab")] string Connection,
	string Project,
	long Iid,
	string? Title = null,
	string? State = null,
	IReadOnlyList<string>? Labels = null) : BaseInput;
