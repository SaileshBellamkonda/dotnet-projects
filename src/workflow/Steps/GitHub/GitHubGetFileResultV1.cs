// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Workflow.Steps.GitHub;

/// <summary>The result of <c>GitHub/GetFile</c>.</summary>
/// <param name="Path">The path of the file.</param>
/// <param name="Sha">The blob id of the file, which <c>GitHub/PutFile</c> needs to replace it.</param>
/// <param name="Content">The content of the file as text.</param>
public sealed record GitHubGetFileResultV1(
	string Path,
	string Sha,
	string Content) : BaseResult;
