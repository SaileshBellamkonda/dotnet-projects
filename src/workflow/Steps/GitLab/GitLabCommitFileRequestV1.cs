// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using GoldBull.Workflow.Attributes;

namespace GoldBull.Workflow.Steps.GitLab;

/// <summary>The input of <c>GitLab/CommitFile</c>.</summary>
/// <param name="Connection">The name of a <c>gitlab</c> connection.</param>
/// <param name="Project">The id of the project, or its path such as <c>group/project</c>.</param>
/// <param name="Path">The path of the file from the root of the repository.</param>
/// <param name="Content">The new content, which is written as UTF-8.</param>
/// <param name="Message">The message of the commit.</param>
/// <param name="Branch">The branch that gets the commit.</param>
/// <param name="LastCommitId">
/// For a file that exists, its <c>LastCommitId</c>, so that a later change is not overwritten; <see langword="null"/> for a new file.
/// </param>
public sealed record GitLabCommitFileRequestV1(
	[ConnectionName("gitlab")] string Connection,
	string Project,
	string Path,
	string Content,
	string Message,
	string Branch,
	string? LastCommitId = null) : BaseInput;
