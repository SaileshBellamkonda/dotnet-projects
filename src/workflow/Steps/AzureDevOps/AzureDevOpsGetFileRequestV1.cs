// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using GoldBull.Workflow.Attributes;

namespace GoldBull.Workflow.Steps.AzureDevOps;

/// <summary>The input of <c>AzureDevOps/GetFile</c>.</summary>
/// <param name="Connection">The name of an <c>azuredevops</c> connection.</param>
/// <param name="Project">The name or id of the project.</param>
/// <param name="Repository">The name or id of the repository in the project.</param>
/// <param name="Path">The path of the file from the root of the repository, with or without the first <c>/</c>.</param>
/// <param name="Branch">The name of the branch, or <see langword="null"/> for the default branch.</param>
public sealed record AzureDevOpsGetFileRequestV1(
	[ConnectionName("azuredevops")] string Connection,
	string Project,
	string Repository,
	string Path,
	string? Branch = null) : BaseInput;
