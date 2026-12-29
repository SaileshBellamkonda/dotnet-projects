// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using GoldBull.Workflow.Attributes;

namespace GoldBull.Workflow.Steps.Jira;

/// <summary>The input of <c>JiraServiceDesk/Transition</c>.</summary>
/// <param name="Connection">The name of a <c>jira</c> connection.</param>
/// <param name="IssueKey">The key or id of the issue of the request, such as <c>HELP-12</c>.</param>
/// <param name="Transition">The id or the name of the transition.</param>
public sealed record JiraServiceDeskTransitionRequestV1(
	[ConnectionName("jira")] string Connection,
	string IssueKey,
	string Transition) : BaseInput;
