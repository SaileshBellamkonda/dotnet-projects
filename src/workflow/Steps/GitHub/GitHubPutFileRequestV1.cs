// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using GoldBull.Workflow.Attributes;

namespace GoldBull.Workflow.Steps.GitHub;

/// <summary>The input of <c>GitHub/PutFile</c>.</summary>
/// <param name="Connection">The name of a <c>github</c> connection.</param>
/// <param name="Owner">The user or organization that owns the repository.</param>
/// <param name="Repository">The name of the repository.</param>
/// <param name="Path">The path of the file in the repository.</param>
/// <param name="Content">The new content of the file as text.</param>
/// <param name="Message">The message of the commit.</param>
/// <param name="Branch">The branch to commit to, or <see langword="null"/> for the default branch.</param>
/// <param name="Sha">The blob id of the file that is replaced, or <see langword="null"/> to create a file.</param>
public sealed record GitHubPutFileRequestV1(
	[ConnectionName("github")] string Connection,
	string Owner,
	string Repository,
	string Path,
	string Content,
	string Message,
	string? Branch = null,
	string? Sha = null) : BaseInput;
