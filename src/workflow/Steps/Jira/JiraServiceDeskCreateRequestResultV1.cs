// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Workflow.Steps.Jira;

/// <summary>The result of <c>JiraServiceDesk/CreateRequest</c>.</summary>
/// <param name="IssueKey">The key of the issue.</param>
/// <param name="Url">The address of the issue in the browser, or <see langword="null"/> when Jira does not say it.</param>
/// <param name="Status">The name of the status, such as <c>To Do</c>, or <see langword="null"/> when Jira does not say it.</param>
/// <param name="AlreadyExisted">Whether the step found one and created nothing.</param>
[SuppressMessage("Design", "CA1056:URI-like properties should not be strings", Justification = "Text that Jira sent, with secrets taken out, which need not parse.")]
[SuppressMessage("Design", "CA1054:URI-like parameters should not be strings", Justification = "Text that Jira sent, with secrets taken out, which need not parse.")]
public sealed record JiraServiceDeskCreateRequestResultV1(
	string IssueKey,
	string? Url,
	string? Status,
	bool AlreadyExisted) : BaseResult;
