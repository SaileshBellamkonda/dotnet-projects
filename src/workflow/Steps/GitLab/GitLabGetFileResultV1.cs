// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Workflow.Steps.GitLab;

/// <summary>The result of <c>GitLab/GetFile</c>.</summary>
/// <param name="Path">The path of the file from the root of the repository.</param>
/// <param name="LastCommitId">The last commit that changed the file, which <c>GitLab/CommitFile</c> takes to replace it.</param>
/// <param name="Content">The content as text.</param>
public sealed record GitLabGetFileResultV1(
	string Path,
	string LastCommitId,
	string Content) : BaseResult;
