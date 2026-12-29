// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Workflow.Steps.Jira.Internal;

/// <summary>The comment step.</summary>
internal sealed partial class JiraSteps
{
	private const string ADD_COMMENT_STEP = "Jira/AddComment";

	/// <inheritdoc />
	public Task<JiraAddCommentResultV1> AddCommentV1Async(
		JiraAddCommentRequestV1 request, StepRunContext? context = null, CancellationToken cancellationToken = default)
	{
		ArgumentNullException.ThrowIfNull(request);
		JiraCall call = new(ADD_COMMENT_STEP, request.Connection, context?.StepName);
		return RunAsync(call, "step.jira_add_comment", () => CommentAsync(request, call, cancellationToken), cancellationToken);
	}

	private async Task<JiraAddCommentResultV1> CommentAsync(
		JiraAddCommentRequestV1 request, JiraCall call, CancellationToken cancellationToken)
	{
		ArgumentException.ThrowIfNullOrWhiteSpace(request.Text);
		string comments = IssuePath(request.IssueKey) + "/comment";
		IReadOnlyList<JiraProperty>? properties = null;

		if (request.IdempotencyKey is { } key)
		{
			string marker = JiraMarker.Label(key);
			if (await FindCommentAsync(IssuePath(request.IssueKey), marker, call, cancellationToken).ConfigureAwait(false) is { } found)
			{
				return new JiraAddCommentResultV1(found.Id!, AlreadyExisted: true);
			}

			properties = [new JiraProperty(marker, marker)];
		}

		JiraReply<JiraCommentReply?> reply = await Client.SendAsync(
			call, HttpMethod.Post, comments, new JiraNewComment(JiraDocument.FromPlainText(request.Text), properties),
			JiraJsonContext.Default.JiraNewComment, JiraJsonContext.Default.JiraCommentReply, cancellationToken).ConfigureAwait(false);
		return new JiraAddCommentResultV1(Required(reply.Text(reply.Body?.Id), call), AlreadyExisted: false);
	}
}
