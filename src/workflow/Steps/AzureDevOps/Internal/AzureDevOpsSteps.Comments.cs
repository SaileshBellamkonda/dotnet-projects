// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Workflow.Steps.AzureDevOps.Internal;

/// <summary>The work item comment step.</summary>
internal sealed partial class AzureDevOpsSteps
{
	private const string ADD_COMMENT_STEP = "AzureDevOps/AddWorkItemComment";

	/// <inheritdoc />
	public Task<AzureDevOpsAddWorkItemCommentResultV1> AddWorkItemCommentV1Async(
		AzureDevOpsAddWorkItemCommentRequestV1 request, StepRunContext? context = null, CancellationToken cancellationToken = default)
	{
		ArgumentNullException.ThrowIfNull(request);
		AzureDevOpsCall call = new(ADD_COMMENT_STEP, request.Connection, context?.StepName);
		return RunAsync(call, "step.azuredevops_add_work_item_comment", () => CommentAsync(request, call, cancellationToken), cancellationToken);
	}

	private async Task<AzureDevOpsAddWorkItemCommentResultV1> CommentAsync(
		AzureDevOpsAddWorkItemCommentRequestV1 request, AzureDevOpsCall call, CancellationToken cancellationToken)
	{
		ArgumentException.ThrowIfNullOrWhiteSpace(request.Text);
		ArgumentOutOfRangeException.ThrowIfNegativeOrZero(request.WorkItemId, nameof(request));
		string comments = string.Create(CultureInfo.InvariantCulture, $"{WorkTracking(request.Project)}/workItems/{request.WorkItemId}/comments");
		string text = AzureDevOpsHtml.Encode(AzureDevOpsMarker.Break(request.Text));

		if (request.IdempotencyKey is { } key)
		{
			string marker = IdempotencyMarker.For(key);
			if (await FindCommentAsync(comments, marker, call, cancellationToken).ConfigureAwait(false) is { } found)
			{
				return new AzureDevOpsAddWorkItemCommentResultV1(found, AlreadyExisted: true);
			}

			// A line that readers see: the service does not say that it keeps what it does not show
			text = $"{text}<br><br>{marker}";
		}

		AzureDevOpsReply<AzureDevOpsCommentReply?> reply = await Client.SendAsync(
			call, HttpMethod.Post, $"{comments}?format=html&api-version={AzureDevOpsApiVersions.COMMENTS}", new AzureDevOpsNewComment(text),
			AzureDevOpsJsonContext.Default.AzureDevOpsNewComment, AzureDevOpsJsonContext.Default.AzureDevOpsCommentReply, cancellationToken)
			.ConfigureAwait(false);
		return reply.Body is { Number: > 0 } added
			? new AzureDevOpsAddWorkItemCommentResultV1(added.Number, AlreadyExisted: false)
			: throw AzureDevOpsClient.NoResult(call);
	}

	// The number of the newest comment that the identity of the connection made with a marker, or null. The list names its next page in the
	// body, not in the header that the other lists use.
	private async Task<long?> FindCommentAsync(string comments, string marker, AzureDevOpsCall call, CancellationToken cancellationToken)
	{
		Guid me = await AzureDevOpsIdentities.GetAsync(Client, call, cancellationToken).ConfigureAwait(false);
		string newest = string.Create(
			CultureInfo.InvariantCulture,
			$"{comments}?$top={AzureDevOpsLimits.COMMENT_PAGE_SIZE}&order=desc&api-version={AzureDevOpsApiVersions.COMMENTS}");
		HashSet<string> requested = new(StringComparer.Ordinal);
		string page = newest;

		for (int pages = 1; ; pages++)
		{
			AzureDevOpsReply<AzureDevOpsCommentList> reply = await Client.GetAsync(
				call, page, AzureDevOpsJsonContext.Default.AzureDevOpsCommentList, cancellationToken).ConfigureAwait(false);
			AzureDevOpsCommentReply? found = (reply.Body.Comments ?? throw AzureDevOpsClient.NoResult(call)).FirstOrDefault(
				comment => comment.Number > 0
					&& Guid.TryParse(comment.CreatedBy?.Id, out Guid creator)
					&& creator == me
					&& comment.Text?.Contains(marker, StringComparison.OrdinalIgnoreCase) == true);
			if (found is not null)
			{
				return found.Number;
			}

			// A service that names a page again would be read for ever
			if (reply.Body.ContinuationToken is not { Length: > 0 } token || pages >= AzureDevOpsLimits.MAX_PAGES || !requested.Add(token))
			{
				return null;
			}

			page = $"{newest}&continuationToken={Uri.EscapeDataString(token)}";
		}
	}
}
