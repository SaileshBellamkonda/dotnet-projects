// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Workflow.Steps.Jira;

/// <summary>The result of <c>Jira/GetIssue</c>.</summary>
/// <param name="IssueKey">The key of the issue.</param>
/// <param name="Url">The address of the issue in the browser, or <see langword="null"/> for a connection through <c>api.atlassian.com</c>.</param>
/// <param name="Summary">The summary.</param>
/// <param name="Description">The description as plain text, or <see langword="null"/> for none. Anyone who can edit the issue wrote it.</param>
/// <param name="IssueType">The name of the issue type, or <see langword="null"/> when Jira does not say it.</param>
/// <param name="Status">The name of the status, such as <c>To Do</c>, or <see langword="null"/> when Jira does not say it.</param>
/// <param name="Labels">The labels, at most 100 of them, without the label that an idempotency key adds.</param>
[SuppressMessage("Design", "CA1056:URI-like properties should not be strings", Justification = "Text that Jira sent, with secrets taken out, which need not parse.")]
[SuppressMessage("Design", "CA1054:URI-like parameters should not be strings", Justification = "Text that Jira sent, with secrets taken out, which need not parse.")]
public sealed record JiraGetIssueResultV1(
	string IssueKey,
	string? Url,
	string Summary,
	string? Description,
	string? IssueType,
	string? Status,
	IReadOnlyList<string> Labels) : BaseResult;
