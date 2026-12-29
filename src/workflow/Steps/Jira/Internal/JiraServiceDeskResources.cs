// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Text.Json;
using System.Text.Json.Serialization;

namespace GoldBull.Workflow.Steps.Jira.Internal;

/// <summary>The field values of a new customer request, by the ids of the fields.</summary>
/// <param name="Summary">The summary.</param>
/// <param name="Description">The description as a document, or <see langword="null"/> for none.</param>
/// <param name="Labels">The labels, or <see langword="null"/> for none.</param>
internal sealed record JiraRequestFields(string Summary, JiraNode? Description, IReadOnlyList<string>? Labels);

/// <summary>The body of a request that creates a customer request.</summary>
/// <param name="ServiceDeskId">The id of the service desk.</param>
/// <param name="RequestTypeId">The id of the request type.</param>
/// <param name="RequestFieldValues">The field values.</param>
/// <param name="IsAdfRequest">Whether rich text fields are documents, or <see langword="null"/> when none is sent.</param>
internal sealed record JiraNewRequest(string ServiceDeskId, string RequestTypeId, JiraRequestFields RequestFieldValues, bool? IsAdfRequest);

/// <summary>The status of a customer request, as the customer is shown it.</summary>
/// <param name="Status">The name.</param>
internal sealed record JiraRequestStatus(string? Status);

/// <summary>The value of one field of a customer request.</summary>
/// <param name="FieldId">The id of the field.</param>
/// <param name="Value">The value, whose shape depends on the field.</param>
internal sealed record JiraRequestFieldValue(string? FieldId, JsonElement Value);

/// <summary>The addresses of a customer request.</summary>
/// <param name="Agent">The address of the issue for an agent.</param>
internal sealed record JiraRequestLinks(string? Agent);

/// <summary>A customer request as Jira answers with it, also a new one.</summary>
/// <param name="IssueId">The id of its issue.</param>
/// <param name="IssueKey">The key of its issue.</param>
/// <param name="Summary">The summary.</param>
/// <param name="RequestTypeId">The id of the request type.</param>
/// <param name="CurrentStatus">The status.</param>
/// <param name="RequestFieldValues">The values of the fields that the account can see.</param>
/// <param name="Links">The addresses.</param>
internal sealed record JiraRequestReply(
	string? IssueId,
	string? IssueKey,
	string? Summary,
	string? RequestTypeId,
	JiraRequestStatus? CurrentStatus,
	List<JiraRequestFieldValue?>? RequestFieldValues,
	[property: JsonPropertyName("_links")] JiraRequestLinks? Links);

/// <summary>A field of a request type.</summary>
/// <param name="FieldId">The id of the field.</param>
internal sealed record JiraRequestTypeField(string? FieldId);

/// <summary>The fields of a request type.</summary>
/// <param name="RequestTypeFields">The fields that a new request can be given.</param>
internal sealed record JiraRequestTypeFields(List<JiraRequestTypeField?>? RequestTypeFields);

/// <summary>The body of a request that adds a comment to a customer request.</summary>
/// <param name="Body">The text as wiki markup.</param>
/// <param name="Public">Whether the customer sees it.</param>
internal sealed record JiraNewRequestComment(string Body, bool Public);

/// <summary>A comment of a customer request.</summary>
/// <param name="Id">The id.</param>
/// <param name="Public">Whether the customer sees it.</param>
internal sealed record JiraRequestCommentReply(string? Id, bool? Public);

/// <summary>A page of the transitions of a customer request.</summary>
/// <param name="Values">The transitions.</param>
/// <param name="IsLastPage">Whether this is the last page.</param>
internal sealed record JiraTransitionPage(List<JiraTransitionReply>? Values, bool IsLastPage);

/// <summary>An answer of which nothing is read.</summary>
internal sealed record JiraEmptyReply;
