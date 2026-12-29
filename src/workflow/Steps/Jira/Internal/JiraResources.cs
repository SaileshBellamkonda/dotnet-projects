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

/// <summary>A property of a comment, by its key.</summary>
/// <param name="Key">The key.</param>
internal sealed record JiraPropertyReply(string? Key);

/// <summary>A comment as Jira answers with it, also a new one.</summary>
/// <param name="Id">The id.</param>
/// <param name="Author">The account that added it.</param>
/// <param name="Properties">Its properties, which only <c>comment/list</c> gives.</param>
/// <param name="JsdPublic">Whether a customer of a service desk sees it.</param>
internal sealed record JiraCommentReply(string? Id, JiraUserReply? Author, List<JiraPropertyReply>? Properties, bool? JsdPublic);

/// <summary>A page of the comments of an issue.</summary>
/// <param name="Comments">The comments.</param>
internal sealed record JiraCommentPage(List<JiraCommentReply>? Comments);

/// <summary>The body of a request that asks for comments by their ids.</summary>
/// <param name="Ids">The ids.</param>
internal sealed record JiraCommentIds(IReadOnlyList<long> Ids);

/// <summary>The comments that were asked for by their ids.</summary>
/// <param name="Values">The comments.</param>
internal sealed record JiraCommentList(List<JiraCommentReply>? Values);

/// <summary>A property that a new comment is given.</summary>
/// <param name="Key">The key.</param>
/// <param name="Value">The value.</param>
internal sealed record JiraProperty(string Key, string Value);

/// <summary>The body of a request that adds a comment.</summary>
/// <param name="Body">The text of the comment.</param>
/// <param name="Properties">The properties, or <see langword="null"/> for none.</param>
internal sealed record JiraNewComment(JiraNode Body, IReadOnlyList<JiraProperty>? Properties);

/// <summary>A transition that an issue can make.</summary>
/// <param name="Id">The id.</param>
/// <param name="Name">The name.</param>
/// <param name="To">The status it leads to.</param>
/// <param name="IsAvailable">Whether it can be made; a missing value counts as yes.</param>
internal sealed record JiraTransitionReply(string? Id, string? Name, JiraNamed? To, bool? IsAvailable);

/// <summary>The transitions of an issue.</summary>
/// <param name="Transitions">The transitions.</param>
internal sealed record JiraTransitionList(List<JiraTransitionReply>? Transitions);

/// <summary>Names a transition by its id.</summary>
/// <param name="Id">The id.</param>
internal sealed record JiraTransitionRef(string Id);

/// <summary>The body of a request that moves an issue.</summary>
/// <param name="Transition">The transition.</param>
internal sealed record JiraTransitionWrite(JiraTransitionRef Transition);
