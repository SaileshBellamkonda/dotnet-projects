// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using GoldBull.Workflow.Attributes;

namespace GoldBull.Workflow.Steps.GitLab;

/// <summary>The input of <c>GitLab/CreateIssue</c>.</summary>
/// <param name="Connection">The name of a <c>gitlab</c> connection.</param>
/// <param name="Project">The id of the project, or its path such as <c>group/project</c>.</param>
/// <param name="Title">The title.</param>
/// <param name="Description">The text of the issue as Markdown.</param>
/// <param name="Labels">The labels of the issue.</param>
/// <param name="IdempotencyKey">
/// A key that names this issue, or <see langword="null"/> for none. With one, a later run of the step finds what it created before and creates nothing.
/// </param>
public sealed record GitLabCreateIssueRequestV1(
	[ConnectionName("gitlab")] string Connection,
	string Project,
	string Title,
	string? Description = null,
	IReadOnlyList<string>? Labels = null,
	string? IdempotencyKey = null) : BaseInput;
