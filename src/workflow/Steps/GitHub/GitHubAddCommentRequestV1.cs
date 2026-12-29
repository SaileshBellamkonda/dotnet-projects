// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using GoldBull.Workflow.Attributes;

namespace GoldBull.Workflow.Steps.GitHub;

/// <summary>The input of <c>GitHub/AddComment</c>.</summary>
/// <param name="Connection">The name of a <c>github</c> connection.</param>
/// <param name="Owner">The user or organization that owns the repository.</param>
/// <param name="Repository">The name of the repository.</param>
/// <param name="Number">The number of the issue or pull request in the repository.</param>
/// <param name="Body">The text of the comment as Markdown.</param>
/// <param name="IdempotencyKey">
/// A key that names this comment, or <see langword="null"/> for none. With one, a later run of the step finds the comment it created before and
/// creates no second one.
/// </param>
public sealed record GitHubAddCommentRequestV1(
	[ConnectionName("github")] string Connection,
	string Owner,
	string Repository,
	long Number,
	string Body,
	string? IdempotencyKey = null) : BaseInput;
