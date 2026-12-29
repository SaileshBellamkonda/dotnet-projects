// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using GoldBull.Workflow.Attributes;

namespace GoldBull.Workflow.Steps.GitHub;

/// <summary>The input of <c>GitHub/GetFile</c>.</summary>
/// <param name="Connection">The name of a <c>github</c> connection.</param>
/// <param name="Owner">The user or organization that owns the repository.</param>
/// <param name="Repository">The name of the repository.</param>
/// <param name="Path">The path of the file in the repository.</param>
/// <param name="Ref">The branch, tag or commit to read, or <see langword="null"/> for the default branch.</param>
public sealed record GitHubGetFileRequestV1(
	[ConnectionName("github")] string Connection,
	string Owner,
	string Repository,
	string Path,
	string? Ref = null) : BaseInput;
