// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Workflow.Steps.GitLab;

/// <summary>The result of <c>GitLab/CommitFile</c>.</summary>
/// <param name="Path">The path of the file from the root of the repository.</param>
/// <param name="CommitId">The commit that wrote the file.</param>
public sealed record GitLabCommitFileResultV1(
	string Path,
	string CommitId) : BaseResult;
