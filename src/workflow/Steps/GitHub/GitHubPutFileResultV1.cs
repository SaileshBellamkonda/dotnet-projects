// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Workflow.Steps.GitHub;

/// <summary>The result of <c>GitHub/PutFile</c>.</summary>
/// <param name="Path">The path of the file.</param>
/// <param name="Sha">The blob id of the file as written.</param>
/// <param name="CommitSha">The id of the commit.</param>
public sealed record GitHubPutFileResultV1(
	string Path,
	string Sha,
	string CommitSha) : BaseResult;
