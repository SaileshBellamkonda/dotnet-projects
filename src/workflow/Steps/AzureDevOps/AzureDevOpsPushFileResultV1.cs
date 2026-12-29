// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Workflow.Steps.AzureDevOps;

/// <summary>The result of <c>AzureDevOps/PushFile</c>.</summary>
/// <param name="Path">The path of the file from the root of the repository, which starts with <c>/</c>.</param>
/// <param name="CommitId">The commit that wrote the file.</param>
public sealed record AzureDevOpsPushFileResultV1(
	string Path,
	string CommitId) : BaseResult;
