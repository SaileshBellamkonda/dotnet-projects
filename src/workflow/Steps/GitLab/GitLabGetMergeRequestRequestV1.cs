// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using GoldBull.Workflow.Attributes;

namespace GoldBull.Workflow.Steps.GitLab;

/// <summary>The input of <c>GitLab/GetMergeRequest</c>.</summary>
/// <param name="Connection">The name of a <c>gitlab</c> connection.</param>
/// <param name="Project">The id of the project, or its path such as <c>group/project</c>.</param>
/// <param name="Iid">The number of the merge request in the project, which GitLab calls <c>iid</c>.</param>
public sealed record GitLabGetMergeRequestRequestV1(
	[ConnectionName("gitlab")] string Connection,
	string Project,
	long Iid) : BaseInput;
