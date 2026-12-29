// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Workflow.Steps.Jira.Internal;

/// <summary>The comment and transition steps.</summary>
internal sealed partial class JiraServiceDeskSteps
{
	private const string ADD_COMMENT_STEP = "JiraServiceDesk/AddComment";

	private const string TRANSITION_STEP = "JiraServiceDesk/Transition";

	/// <inheritdoc />
	public Task<JiraServiceDeskAddCommentResultV1> AddCommentV1Async(
		JiraServiceDeskAddCommentRequestV1 request, StepRunContext? context = null, CancellationToken cancellationToken = default)
	{
		ArgumentNullException.ThrowIfNull(request);
		JiraCall call = new(ADD_COMMENT_STEP, request.Connection, context?.StepName);
		return RunAsync(call, "step.jira_service_desk_add_comment", () => CommentAsync(request, call, cancellationToken), cancellationToken);
	}

	/// <inheritdoc />
	public Task<JiraServiceDeskTransitionResultV1> TransitionV1Async(
		JiraServiceDeskTransitionRequestV1 request, StepRunContext? context = null, CancellationToken cancellationToken = default)
	{
		ArgumentNullException.ThrowIfNull(request);
		JiraCall call = new(TRANSITION_STEP, request.Connection, context?.StepName);
		return RunAsync(call, "step.jira_service_desk_transition", () => MoveAsync(request, call, cancellationToken), cancellationToken);
	}

	private async Task<JiraServiceDeskAddCommentResultV1> CommentAsync(
		JiraServiceDeskAddCommentRequestV1 request, JiraCall call, CancellationToken cancellationToken)
	{
		ArgumentException.ThrowIfNullOrWhiteSpace(request.Text);
		string comments = RequestPath(request.IssueKey) + "/comment";
		string? marker = request.IdempotencyKey is { } key ? JiraMarker.Label(key) : null;

		if (marker is not null
			&& await FindCommentAsync(IssuePath(request.IssueKey), marker, call, cancellationToken).ConfigureAwait(false) is { } found)
		{
			// When Jira does not say who sees it, the result says what was asked for
			return new JiraServiceDeskAddCommentResultV1(found.Id!, found.JsdPublic ?? request.Public, AlreadyExisted: true);
		}

		JiraReply<JiraRequestCommentReply?> reply = await Client.SendAsync(
			call, HttpMethod.Post, comments, new JiraNewRequestComment(JiraWikiText.Escape(request.Text), request.Public),
			JiraJsonContext.Default.JiraNewRequestComment, JiraJsonContext.Default.JiraRequestCommentReply, cancellationToken)
			.ConfigureAwait(false);
		string commentId = Required(reply.Text(reply.Body?.Id), call);
		if (marker is not null)
		{
			await MarkAsync(commentId, marker, call, cancellationToken).ConfigureAwait(false);
		}

		bool isPublic = reply.Body?.Public ?? request.Public;
		if (isPublic && !request.Public)
		{
			throw new StepFailureException(
				$"{call.Step} through the connection '{call.Connection}' added the comment '{commentId}', which was to be internal, "
					+ "but Jira shows it to the customer.",
				(FailureDetails?)null);
		}

		return new JiraServiceDeskAddCommentResultV1(commentId, isPublic, AlreadyExisted: false);
	}

	// The service desk API takes no property with a new comment, so the label of the key is written onto it afterwards
	private async Task MarkAsync(string commentId, string marker, JiraCall call, CancellationToken cancellationToken)
	{
		try
		{
			_ = await Client.SendAsync(
				call, HttpMethod.Put, $"rest/api/3/comment/{JiraPaths.Segment(commentId)}/properties/{JiraPaths.Segment(marker)}", marker,
				JiraJsonContext.Default.String, JiraJsonContext.Default.JiraEmptyReply, cancellationToken).ConfigureAwait(false);
		}
		catch (StepFailureException)
		{
			// The comment is added and the client has logged why; a failure would add it a second time on a retry
		}
	}

	private async Task<JiraServiceDeskTransitionResultV1> MoveAsync(
		JiraServiceDeskTransitionRequestV1 request, JiraCall call, CancellationToken cancellationToken)
	{
		ArgumentException.ThrowIfNullOrWhiteSpace(request.Transition);
		string path = RequestPath(request.IssueKey) + "/transition";
		JiraReply<IReadOnlyList<JiraTransitionReply>> available = await TransitionsAsync(path, call, cancellationToken).ConfigureAwait(false);
		JiraTransitionReply transition = Picked(available.Body, request.Transition, call, available.Redaction);

		// Jira answers without a body
		_ = await Client.SendAsync(
			call, HttpMethod.Post, path, new JiraTransitionRef(transition.Id!), JiraJsonContext.Default.JiraTransitionRef,
			JiraJsonContext.Default.JiraEmptyReply, cancellationToken).ConfigureAwait(false);

		return new JiraServiceDeskTransitionResultV1(
			request.IssueKey, await StatusAsync(request.IssueKey, call, cancellationToken).ConfigureAwait(false));
	}

	// The transitions that the account of the connection can make, from as many pages as hold them
	private async Task<JiraReply<IReadOnlyList<JiraTransitionReply>>> TransitionsAsync(
		string path, JiraCall call, CancellationToken cancellationToken)
	{
		List<JiraTransitionReply> transitions = [];
		while (true)
		{
			JiraReply<JiraTransitionPage> page = await Client.GetAsync(
				call, string.Create(CultureInfo.InvariantCulture, $"{path}?start={transitions.Count}&limit={JiraLimits.MAX_ITEMS}"),
				JiraJsonContext.Default.JiraTransitionPage, cancellationToken).ConfigureAwait(false);
			List<JiraTransitionReply> values = page.Body.Values ?? throw JiraClient.NoResult(call);
			if (values.Any(static transition => string.IsNullOrEmpty(transition?.Id)))
			{
				throw JiraClient.NoResult(call);
			}

			transitions.AddRange(values);
			if (page.Body.IsLastPage || values.Count == 0 || transitions.Count >= JiraLimits.MAX_ITEMS)
			{
				return new JiraReply<IReadOnlyList<JiraTransitionReply>>(transitions, page.Redaction, page.BaseAddress);
			}
		}
	}

	// The status after a transition, or null when it cannot be read: the request has moved either way
	private async Task<string?> StatusAsync(string issueKey, JiraCall call, CancellationToken cancellationToken)
	{
		try
		{
			JiraReply<JiraRequestReply> reply = await Client
				.GetAsync(call, RequestPath(issueKey), JiraJsonContext.Default.JiraRequestReply, cancellationToken)
				.ConfigureAwait(false);
			return reply.Text(reply.Body.CurrentStatus?.Status);
		}
		catch (StepFailureException)
		{
			return null;
		}
	}
}
