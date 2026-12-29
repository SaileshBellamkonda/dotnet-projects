// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Text.Json;
using System.Text.Json.Serialization;

namespace GoldBull.Workflow.Steps.Jira.Internal;

/// <summary>A user as Jira names one.</summary>
/// <param name="AccountId">The id of the account.</param>
internal sealed record JiraUserReply(string? AccountId);

/// <summary>Something that Jira names, such as a status or an issue type.</summary>
/// <param name="Name">The name.</param>
internal sealed record JiraNamed(string? Name);

/// <summary>The fields of an issue that the steps read.</summary>
/// <param name="Summary">The summary.</param>
/// <param name="Description">The description, a document of the Atlassian Document Format.</param>
/// <param name="IssueType">The issue type.</param>
/// <param name="Status">The status.</param>
/// <param name="Labels">The labels.</param>
/// <param name="Creator">The account that created the issue.</param>
internal sealed record JiraIssueFieldsReply(
	string? Summary,
	JsonElement Description,
	[property: JsonPropertyName("issuetype")] JiraNamed? IssueType,
	JiraNamed? Status,
	List<string?>? Labels,
	JiraUserReply? Creator);

/// <summary>An issue as Jira answers with it, also a new one.</summary>
/// <param name="Id">The id.</param>
/// <param name="Key">The key.</param>
/// <param name="Fields">The fields that were asked for.</param>
internal sealed record JiraIssueReply(string? Id, string? Key, JiraIssueFieldsReply? Fields);

/// <summary>A page of a search.</summary>
/// <param name="Issues">The issues.</param>
/// <param name="NextPageToken">What asks for the next page.</param>
/// <param name="IsLast">Whether this is the last page.</param>
internal sealed record JiraSearchReply(List<JiraIssueReply>? Issues, string? NextPageToken, bool IsLast);

/// <summary>A project that a new issue is put into.</summary>
/// <param name="Key">The key of the project.</param>
internal sealed record JiraKeyed(string Key);

/// <summary>The fields of an issue that the steps write; a field that is not set is left as it is.</summary>
internal sealed record JiraIssueInput
{
	/// <summary>Gets the project of a new issue.</summary>
	public JiraKeyed? Project { get; init; }

	/// <summary>Gets the type of a new issue.</summary>
	[JsonPropertyName("issuetype")]
	public JiraNamed? IssueType { get; init; }

	/// <summary>Gets the summary.</summary>
	public string? Summary { get; init; }

	/// <summary>Gets the description.</summary>
	public JiraNode? Description { get; init; }

	/// <summary>Gets the labels.</summary>
	public IReadOnlyList<string>? Labels { get; init; }
}

/// <summary>The body of a request that creates or changes an issue.</summary>
/// <param name="Fields">The fields.</param>
internal sealed record JiraIssueWrite(JiraIssueInput Fields);
