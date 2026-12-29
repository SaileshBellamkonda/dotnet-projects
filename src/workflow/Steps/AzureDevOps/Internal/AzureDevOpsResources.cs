// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Workflow.Steps.AzureDevOps.Internal;

/// <summary>An identity, as Azure DevOps names who a connection is and who made an item.</summary>
/// <param name="Id">The id of the identity.</param>
internal sealed record AzureDevOpsIdentityReply(string? Id);

/// <summary>The data of a connection.</summary>
/// <param name="AuthenticatedUser">The identity that the request was signed in as.</param>
internal sealed record AzureDevOpsConnectionDataReply(AzureDevOpsIdentityReply? AuthenticatedUser);

/// <summary>A link of an item.</summary>
/// <param name="Href">The address.</param>
internal sealed record AzureDevOpsLinkReply(string? Href);

/// <summary>The links of a work item.</summary>
/// <param name="Html">The page in the browser.</param>
internal sealed record AzureDevOpsLinksReply(AzureDevOpsLinkReply? Html);

/// <summary>The fields of a work item that the steps read.</summary>
/// <param name="WorkItemType">The type.</param>
/// <param name="State">The state.</param>
/// <param name="Title">The title.</param>
/// <param name="Description">The description.</param>
/// <param name="Tags">The tags, with <c>;</c> between them.</param>
/// <param name="CreatedBy">Who made it.</param>
internal sealed record AzureDevOpsWorkItemFields(
	[property: JsonPropertyName("System.WorkItemType")] string? WorkItemType,
	[property: JsonPropertyName("System.State")] string? State,
	[property: JsonPropertyName("System.Title")] string? Title,
	[property: JsonPropertyName("System.Description")] string? Description,
	[property: JsonPropertyName("System.Tags")] string? Tags,
	[property: JsonPropertyName("System.CreatedBy")] AzureDevOpsIdentityReply? CreatedBy);

/// <summary>A work item.</summary>
/// <param name="Id">The id.</param>
/// <param name="Rev">The revision.</param>
/// <param name="Fields">The fields.</param>
/// <param name="Links">The links, which the request asks for with <c>$expand=links</c>.</param>
internal sealed record AzureDevOpsWorkItemReply(
	long Id,
	long Rev,
	AzureDevOpsWorkItemFields? Fields,
	[property: JsonPropertyName("_links")] AzureDevOpsLinksReply? Links);

/// <summary>The body of a WIQL query.</summary>
/// <param name="Query">The query.</param>
internal sealed record AzureDevOpsWiqlQuery(string Query);

/// <summary>A work item that a query found.</summary>
/// <param name="Id">The id.</param>
internal sealed record AzureDevOpsWorkItemReference(long Id);

/// <summary>What a WIQL query found.</summary>
/// <param name="WorkItems">The work items.</param>
internal sealed record AzureDevOpsWiqlReply(List<AzureDevOpsWorkItemReference>? WorkItems);

/// <summary>The body of a request that adds a comment to a work item.</summary>
/// <param name="Text">The text, as HTML.</param>
internal sealed record AzureDevOpsNewComment(string Text);

/// <summary>A comment of a work item. The documentation names its number both ways.</summary>
/// <param name="Id">The number.</param>
/// <param name="CommentId">The number, under the other name.</param>
/// <param name="Text">The text.</param>
/// <param name="CreatedBy">Who made it.</param>
internal sealed record AzureDevOpsCommentReply(long Id, long CommentId, string? Text, AzureDevOpsIdentityReply? CreatedBy)
{
	/// <summary>Gets the number of the comment.</summary>
	/// <value>The number, or zero when the answer holds none.</value>
	public long Number => Id > 0 ? Id : CommentId;
}

/// <summary>One page of the comments of a work item, which names the next page in the body.</summary>
/// <param name="Comments">The comments.</param>
/// <param name="ContinuationToken">Names the next page, or <see langword="null"/> on the last.</param>
internal sealed record AzureDevOpsCommentList(List<AzureDevOpsCommentReply>? Comments, string? ContinuationToken);
