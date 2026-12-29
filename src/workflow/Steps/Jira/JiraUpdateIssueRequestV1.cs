// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using GoldBull.Workflow.Attributes;

namespace GoldBull.Workflow.Steps.Jira;

/// <summary>The input of <c>Jira/UpdateIssue</c>.</summary>
/// <param name="Connection">The name of a <c>jira</c> connection.</param>
/// <param name="IssueKey">The key or id of the issue, such as <c>OPS-12</c>.</param>
/// <param name="Summary">The new summary, or <see langword="null"/> to keep the one there is.</param>
/// <param name="Description">The new description as plain text, or <see langword="null"/> to keep the one there is.</param>
/// <param name="Labels">
/// The new labels, which replace those of the issue, or <see langword="null"/> to keep them. The label of an idempotency key stays. A label
/// holds no space and does not start with <c>gb-idem-</c>.
/// </param>
public sealed record JiraUpdateIssueRequestV1(
	[ConnectionName("jira")] string Connection,
	string IssueKey,
	string? Summary = null,
	string? Description = null,
	IReadOnlyList<string>? Labels = null) : BaseInput;
