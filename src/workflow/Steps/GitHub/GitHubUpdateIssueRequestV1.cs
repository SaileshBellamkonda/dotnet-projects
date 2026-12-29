// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using GoldBull.Workflow.Attributes;

namespace GoldBull.Workflow.Steps.GitHub;

/// <summary>The input of <c>GitHub/UpdateIssue</c>.</summary>
/// <param name="Connection">The name of a <c>github</c> connection.</param>
/// <param name="Owner">The user or organization that owns the repository.</param>
/// <param name="Repository">The name of the repository.</param>
/// <param name="Number">The number of the issue in the repository.</param>
/// <param name="Title">The new title, or <see langword="null"/> to keep the title.</param>
/// <param name="State">The new state, <c>open</c> or <c>closed</c>, or <see langword="null"/> to keep the state.</param>
/// <param name="Labels">The labels that replace those of the issue, or <see langword="null"/> to keep them. An empty list removes all.</param>
public sealed record GitHubUpdateIssueRequestV1(
	[ConnectionName("github")] string Connection,
	string Owner,
	string Repository,
	long Number,
	string? Title = null,
	string? State = null,
	IReadOnlyList<string>? Labels = null) : BaseInput;
