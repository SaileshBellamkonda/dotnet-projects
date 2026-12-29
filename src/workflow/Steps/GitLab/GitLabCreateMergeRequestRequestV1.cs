// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using GoldBull.Workflow.Attributes;

namespace GoldBull.Workflow.Steps.GitLab;

/// <summary>The input of <c>GitLab/CreateMergeRequest</c>.</summary>
/// <param name="Connection">The name of a <c>gitlab</c> connection.</param>
/// <param name="Project">The id of the project, or its path such as <c>group/project</c>.</param>
/// <param name="Title">The title. A title that starts with <c>Draft:</c> makes a draft.</param>
/// <param name="SourceBranch">The branch with the changes.</param>
/// <param name="TargetBranch">The branch that the changes go into.</param>
/// <param name="Description">The text of the merge request as Markdown.</param>
/// <param name="AllowQuickActions">
/// Whether a line of the text that starts with <c>/</c> is sent as it is, so that GitLab runs it as a quick action with the rights of the token.
/// Without it such a line is sent with <c>\</c> before the <c>/</c> and shows as text.
/// </param>
public sealed record GitLabCreateMergeRequestRequestV1(
	[ConnectionName("gitlab")] string Connection,
	string Project,
	string Title,
	string SourceBranch,
	string TargetBranch,
	string? Description = null,
	bool AllowQuickActions = false) : BaseInput;
