// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Workflow.Steps.AzureDevOps;

/// <summary>The result of <c>AzureDevOps/GetFile</c>.</summary>
/// <param name="Path">The path of the file from the root of the repository, which starts with <c>/</c>.</param>
/// <param name="CommitId">The commit that the file was read at, which <c>AzureDevOps/PushFile</c> takes as <c>OldObjectId</c>.</param>
/// <param name="Content">The content as text. A file that is not text or is larger than 1 MiB is refused.</param>
public sealed record AzureDevOpsGetFileResultV1(
	string Path,
	string CommitId,
	string Content) : BaseResult;
