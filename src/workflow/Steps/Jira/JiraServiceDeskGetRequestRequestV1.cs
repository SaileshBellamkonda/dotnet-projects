// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using GoldBull.Workflow.Attributes;

namespace GoldBull.Workflow.Steps.Jira;

/// <summary>The input of <c>JiraServiceDesk/GetRequest</c>.</summary>
/// <param name="Connection">The name of a <c>jira</c> connection.</param>
/// <param name="IssueKey">The key or id of the issue of the request, such as <c>HELP-12</c>.</param>
public sealed record JiraServiceDeskGetRequestRequestV1(
	[ConnectionName("jira")] string Connection,
	string IssueKey) : BaseInput;
