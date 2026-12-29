// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using GoldBull.Workflow.Attributes;

namespace GoldBull.Workflow.Steps.GitLab;

/// <summary>The input of <c>GitLab/GetFile</c>.</summary>
/// <param name="Connection">The name of a <c>gitlab</c> connection.</param>
/// <param name="Project">The id of the project, or its path such as <c>group/project</c>.</param>
/// <param name="Path">The path of the file from the root of the repository.</param>
/// <param name="Ref">A branch, tag or commit, or <see langword="null"/> for the default branch.</param>
public sealed record GitLabGetFileRequestV1(
	[ConnectionName("gitlab")] string Connection,
	string Project,
	string Path,
	string? Ref = null) : BaseInput;
