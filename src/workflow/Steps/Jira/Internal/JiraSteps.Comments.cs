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
			if (await FindCommentAsync(comments, marker, call, cancellationToken).ConfigureAwait(false) is { } found)
			{
				return new JiraAddCommentResultV1(found, AlreadyExisted: true);
			}

			properties = [new JiraProperty(marker, marker)];
		}

		JiraReply<JiraCommentReply?> reply = await Client.SendAsync(
			call, HttpMethod.Post, comments, new JiraNewComment(JiraDocument.FromPlainText(request.Text), properties),
			JiraJsonContext.Default.JiraNewComment, JiraJsonContext.Default.JiraCommentReply, cancellationToken).ConfigureAwait(false);
		return new JiraAddCommentResultV1(Required(reply.Text(reply.Body?.Id), call), AlreadyExisted: false);
	}

	// The id of the comment among the newest of the issue that the account of the connection added with the property of a key, or null
	private async Task<string?> FindCommentAsync(string comments, string marker, JiraCall call, CancellationToken cancellationToken)
	{
		string account = await Identities.GetAsync(Client, call, cancellationToken).ConfigureAwait(false);
		bool Own(JiraCommentReply comment) => string.Equals(comment.Author?.AccountId, account, StringComparison.Ordinal);

		JiraReply<JiraCommentPage> newest = await Client.GetAsync(
			call, string.Create(CultureInfo.InvariantCulture, $"{comments}?orderBy=-created&maxResults={JiraLimits.MAX_ITEMS}"),
			JiraJsonContext.Default.JiraCommentPage, cancellationToken).ConfigureAwait(false);
		List<long> ids = [];
		foreach (JiraCommentReply comment in (newest.Body.Comments ?? throw JiraClient.NoResult(call)).Where(Own))
		{
			if (long.TryParse(comment.Id, NumberStyles.None, CultureInfo.InvariantCulture, out long id))
			{
				ids.Add(id);
			}
		}

		if (ids.Count == 0)
		{
			return null;
		}

		// Only this list gives the properties of the comments
		JiraReply<JiraCommentList?> listed = await Client.SendAsync(
			call, HttpMethod.Post, "rest/api/3/comment/list?expand=properties", new JiraCommentIds(ids), JiraJsonContext.Default.JiraCommentIds,
			JiraJsonContext.Default.JiraCommentList, cancellationToken).ConfigureAwait(false);
		JiraCommentReply? found = (listed.Body?.Values ?? throw JiraClient.NoResult(call)).FirstOrDefault(comment
			=> Own(comment) && comment.Properties?.Any(property => string.Equals(property.Key, marker, StringComparison.Ordinal)) == true);

		return found is null ? null : Required(listed.Text(found.Id), call);
	}
}
