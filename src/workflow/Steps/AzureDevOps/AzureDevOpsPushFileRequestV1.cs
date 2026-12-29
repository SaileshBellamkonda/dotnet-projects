// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using GoldBull.Workflow.Attributes;

namespace GoldBull.Workflow.Steps.AzureDevOps;

/// <summary>The input of <c>AzureDevOps/PushFile</c>.</summary>
/// <param name="Connection">The name of an <c>azuredevops</c> connection.</param>
/// <param name="Project">The name or id of the project.</param>
/// <param name="Repository">The name or id of the repository in the project.</param>
/// <param name="Path">The path of the file from the root of the repository, with or without the first <c>/</c>.</param>
/// <param name="Content">The new content, which is written as UTF-8 and is at most 1 MiB.</param>
/// <param name="Message">
/// The message of the commit. It is sent as written, so Azure DevOps acts on what it holds, such as <c>#123</c> or <c>[skip ci]</c>.
/// </param>
/// <param name="Branch">The name of the branch that gets the commit, with or without <c>refs/heads/</c>.</param>
/// <param name="OldObjectId">
/// The commit that the branch is expected to be at, so that a later change is not overwritten; <see langword="null"/> for the commit it is at now.
/// </param>
public sealed record AzureDevOpsPushFileRequestV1(
	[ConnectionName("azuredevops")] string Connection,
	string Project,
	string Repository,
	string Path,
	string Content,
	string Message,
	string Branch,
	string? OldObjectId = null) : BaseInput;
