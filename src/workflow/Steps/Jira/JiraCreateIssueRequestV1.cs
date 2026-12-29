// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using GoldBull.Workflow.Attributes;

namespace GoldBull.Workflow.Steps.Jira;

/// <summary>The input of <c>Jira/CreateIssue</c>.</summary>
/// <param name="Connection">The name of a <c>jira</c> connection.</param>
/// <param name="Project">The key of the project, such as <c>OPS</c>.</param>
/// <param name="IssueType">The name of the issue type, such as <c>Task</c> or <c>Bug</c>.</param>
/// <param name="Summary">The summary, of one line.</param>
/// <param name="Description">The description as plain text, or <see langword="null"/> for none. Jira shows it as it is written.</param>
/// <param name="Labels">The labels of the issue. A label holds no space and does not start with <c>gb-idem-</c>.</param>
/// <param name="IdempotencyKey">
/// A key that names this issue, or <see langword="null"/> for none. With one, the issue gets the label of the key, and a later run of the step
/// returns the issue of the project that the account of the connection created with that label, and creates nothing. The search of Jira can lag
/// behind a new issue; the step asks it to reconcile the issues that this process created, which narrows but does not close that gap. Runs at
/// the same time can each create one.
/// </param>
public sealed record JiraCreateIssueRequestV1(
	[ConnectionName("jira")] string Connection,
	string Project,
	string IssueType,
	string Summary,
	string? Description = null,
	IReadOnlyList<string>? Labels = null,
	string? IdempotencyKey = null) : BaseInput;
