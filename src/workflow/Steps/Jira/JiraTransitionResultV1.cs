// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Workflow.Steps.Jira;

/// <summary>The result of <c>Jira/Transition</c>.</summary>
/// <param name="IssueKey">The key or id of the issue, as the input names it.</param>
/// <param name="Status">The name of the status the transition leads to, or <see langword="null"/> when Jira does not say it.</param>
public sealed record JiraTransitionResultV1(
	string IssueKey,
	string? Status) : BaseResult;
