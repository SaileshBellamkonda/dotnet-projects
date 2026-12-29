// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Workflow.Steps.Jira;

/// <summary>The result of <c>Jira/SearchIssues</c>.</summary>
/// <param name="Issues">The issues of this page.</param>
/// <param name="NextPageToken">What asks for the next page, or <see langword="null"/> when this is the last one.</param>
public sealed record JiraSearchIssuesResultV1(
	IReadOnlyList<JiraIssueSummaryV1> Issues,
	string? NextPageToken) : BaseResult;
