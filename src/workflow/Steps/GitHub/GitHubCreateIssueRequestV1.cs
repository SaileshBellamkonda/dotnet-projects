// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using GoldBull.Workflow.Attributes;

namespace GoldBull.Workflow.Steps.GitHub;

/// <summary>The input of <c>GitHub/CreateIssue</c>.</summary>
/// <param name="Connection">The name of a <c>github</c> connection.</param>
/// <param name="Owner">The user or organization that owns the repository.</param>
/// <param name="Repository">The name of the repository.</param>
/// <param name="Title">The title of the issue.</param>
/// <param name="Body">The text of the issue as Markdown, or <see langword="null"/> for none.</param>
/// <param name="Labels">The names of the labels of the issue, or <see langword="null"/> for none.</param>
/// <param name="IdempotencyKey">
/// A key that names this issue, or <see langword="null"/> for none. With one, a later run of the step finds the issue it created before and creates
/// no second one.
/// </param>
public sealed record GitHubCreateIssueRequestV1(
	[ConnectionName("github")] string Connection,
	string Owner,
	string Repository,
	string Title,
	string? Body = null,
	IReadOnlyList<string>? Labels = null,
	string? IdempotencyKey = null) : BaseInput;
