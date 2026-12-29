// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Workflow.Steps.Jira;

/// <summary>The result of <c>JiraServiceDesk/GetRequest</c>.</summary>
/// <param name="IssueKey">The key of the issue.</param>
/// <param name="Url">The address of the issue in the browser, or <see langword="null"/> when Jira does not say it.</param>
/// <param name="Summary">The summary, or <see langword="null"/> when the request shows none.</param>
/// <param name="Description">The description, or <see langword="null"/> for none. The customer can have written it.</param>
/// <param name="Status">The name of the status, such as <c>To Do</c>, or <see langword="null"/> when Jira does not say it.</param>
/// <param name="RequestTypeId">The id of the request type, or <see langword="null"/> when Jira does not say it.</param>
[SuppressMessage("Design", "CA1056:URI-like properties should not be strings", Justification = "Text that Jira sent, with secrets taken out, which need not parse.")]
[SuppressMessage("Design", "CA1054:URI-like parameters should not be strings", Justification = "Text that Jira sent, with secrets taken out, which need not parse.")]
public sealed record JiraServiceDeskGetRequestResultV1(
	string IssueKey,
	string? Url,
	string? Summary,
	string? Description,
	string? Status,
	string? RequestTypeId) : BaseResult;
