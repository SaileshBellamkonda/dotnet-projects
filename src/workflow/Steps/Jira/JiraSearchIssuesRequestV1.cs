// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using GoldBull.Workflow.Attributes;

namespace GoldBull.Workflow.Steps.Jira;

/// <summary>The input of <c>Jira/SearchIssues</c>.</summary>
/// <param name="Connection">The name of a <c>jira</c> connection.</param>
/// <param name="Jql">The query in JQL. A value from workflow data that is put into it can change what it asks for.</param>
/// <param name="MaxResults">The most issues of one page; never more than 100 are returned.</param>
/// <param name="NextPageToken">The <c>NextPageToken</c> of the page before, or <see langword="null"/> for the first page.</param>
public sealed record JiraSearchIssuesRequestV1(
	[ConnectionName("jira")] string Connection,
	string Jql,
	int MaxResults = 50,
	string? NextPageToken = null) : BaseInput;
