// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Workflow.Steps.Jira;

/// <summary>The result of <c>JiraServiceDesk/Transition</c>.</summary>
/// <param name="IssueKey">The key of the issue.</param>
/// <param name="Status">The name of the status, such as <c>To Do</c>, or <see langword="null"/> when it cannot be read after the transition.</param>
public sealed record JiraServiceDeskTransitionResultV1(
	string IssueKey,
	string? Status) : BaseResult;
