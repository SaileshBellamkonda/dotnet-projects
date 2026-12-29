// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Text.Json.Nodes;

using GoldBull.Workflow.Steps.Teams.Internal;

namespace GoldBull.Workflow.Steps.Teams;

/// <summary>Shows approvals as cards in Teams and replaces the card of a bot when its approval ends.</summary>
/// <remarks>
/// <para>
/// An approval is shown where <see cref="TeamsWorkflowApprovalGateOptions.Routes"/> sends its group, once per approval. A bot posts a card with
/// Approve and Deny and replaces it at the end. A webhook posts a card that opens the approvals screen, which it cannot change afterwards.
/// </para>
/// <para>
/// A card of a bot is followed through the <see cref="IWorkflowChatMessageStore"/>. With the store in memory, a card stays open with its actions
/// after a restart and where another worker closes the approval; a click then answers with the current state.
/// </para>
/// <para>
/// A delivery that fails is made again. When the service accepts a card but its answer is lost, the next delivery posts a second one.
/// </para>
/// </remarks>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Matches this repo's UPPER_SNAKE_CASE convention for const fields.")]
public sealed partial class TeamsWorkflowApprovalGate : IWorkflowApprovalGate
{
	// The step name the connection is checked against
	private const string GATE_STEP = "Teams/ApprovalGate";

	// Kept for a card that cannot be changed later. A reference to a message of a bot holds line breaks, so it is never this
	private const string POSTED_ONLY = "posted";

	private readonly TeamsApi _api;
	private readonly IWorkflowChatMessageStore _messages;
	private readonly TeamsWorkflowApprovalGateOptions _options;
	private readonly string _provider;
	private readonly TimeProvider _clock;
	private readonly ILogger? _logger;

	internal TeamsWorkflowApprovalGate(
		TeamsApi api, IWorkflowChatMessageStore messages, TeamsWorkflowApprovalGateOptions options, string provider, TimeProvider clock, ILogger? logger)
	{
		_api = api;
		_messages = messages;
		_options = options;
		_provider = provider;
		_clock = clock;
		_logger = logger;
	}

	/// <summary>Posts the card of an approval, unless its group has no route or the card is posted already.</summary>
	/// <param name="approval">The approval.</param>
	/// <param name="cancellationToken">A <see cref="CancellationToken"/> to observe while waiting for the task to complete.</param>
	/// <returns>A <see cref="Task"/> that represents the asynchronous operation.</returns>
	/// <exception cref="ArgumentNullException">Thrown when <paramref name="approval"/> is <see langword="null"/>.</exception>
	/// <exception cref="InvalidOperationException">
	/// Another delivery is posting the card, so this one is to be made again, or the connection of the route is not of the type the route needs.
	/// </exception>
	/// <exception cref="StepFailureException">The service refuses the card.</exception>
	/// <exception cref="ConnectionException">The connection cannot be used, or the request fails.</exception>
	public async Task OpenAsync(WorkflowApprovalRequest approval, CancellationToken cancellationToken = default)
	{
		ArgumentNullException.ThrowIfNull(approval);
		if (!_options.Routes.TryGetValue(approval.GroupName, out TeamsApprovalRoute? route))
		{
			return;
		}

		if (!await _messages.TryReserveAsync(_provider, approval.ApprovalId, cancellationToken).ConfigureAwait(false))
		{
			// Completing here would acknowledge the delivery although the card may still fail, and it would never be posted.
			// The approval is not closed before this notice is acknowledged, so after its end there is nothing left to wait for.
			if (await _messages.ReadAsync(_provider, approval.ApprovalId, cancellationToken).ConfigureAwait(false) is null
				&& approval.ExpiresAt > _clock.GetUtcNow().UtcDateTime)
			{
				throw new InvalidOperationException($"The card of the approval '{approval.ApprovalId}' is being posted, so the delivery is made again.");
			}

			return;
		}

		string reference;
		try
		{
			reference = await PostAsync(approval, route, cancellationToken).ConfigureAwait(false);
		}
		catch
		{
			// Also after a cancellation, so that the next delivery can post
			await _messages.RemoveAsync(_provider, approval.ApprovalId, CancellationToken.None).ConfigureAwait(false);
			throw;
		}

		await KeepAsync(approval, reference, cancellationToken).ConfigureAwait(false);
	}

	/// <summary>Replaces the card of an approval that no longer needs a decision, when it is a card of a bot and this gate knows where it is.</summary>
	/// <param name="approval">The approval with what became of it.</param>
	/// <param name="cancellationToken">A <see cref="CancellationToken"/> to observe while waiting for the task to complete.</param>
	/// <returns>A <see cref="Task"/> that represents the asynchronous operation.</returns>
	/// <exception cref="ArgumentNullException">Thrown when <paramref name="approval"/> is <see langword="null"/>.</exception>
	/// <exception cref="StepFailureException">The service refuses the update for now.</exception>
	/// <exception cref="ConnectionException">The connection cannot be used, or the request fails.</exception>
	public async Task CloseAsync(WorkflowApproval approval, CancellationToken cancellationToken = default)
	{
		ArgumentNullException.ThrowIfNull(approval);
		string approvalId = approval.Request.ApprovalId;

		if (await _messages.ReadAsync(_provider, approvalId, cancellationToken).ConfigureAwait(false) is { } reference)
		{
			await UpdateAsync(reference, approval, cancellationToken).ConfigureAwait(false);
		}

		// Without a reference this drops the reservation of a post still under way, which then closes its card itself.
		await _messages.RemoveAsync(_provider, approvalId, cancellationToken).ConfigureAwait(false);
	}

	private async Task<string> PostAsync(WorkflowApprovalRequest approval, TeamsApprovalRoute route, CancellationToken cancellationToken)
	{
		if (route.ConversationId is not { } conversation)
		{
			// The start check requires the address where a route is a webhook
			JsonObject link = TeamsApprovalCard.Link(approval, _options.TaskHub, _options.ApprovalsScreenAddress!);
			_ = await _api.SendAsync(
				GATE_STEP, GATE_STEP, route.Connection, HttpMethod.Post, string.Empty, TeamsActivity.OfWebhook(link), cancellationToken,
				TeamsConnectionTypes.WEBHOOK).ConfigureAwait(false);
			return POSTED_ONLY;
		}

		TeamsActivity card = TeamsActivity.OfBot(string.Empty, TeamsApprovalCard.Open(approval, _options.TaskHub));
		(_, byte[] answer, IConnectionRedaction redaction) = await _api.SendAsync(
			GATE_STEP, GATE_STEP, route.Connection, HttpMethod.Post, TeamsApi.ActivitiesPath(conversation), card, cancellationToken,
			TeamsConnectionTypes.BOT).ConfigureAwait(false);

		// The card is posted, so a missing id is no failure: the next delivery would post a second card. Ids hold no line break.
		if (TeamsReply.Read(answer)?.Id is not { Length: > 0 } activity)
		{
			LogNotFollowed(approval.ApprovalId, "no message id");
			return POSTED_ONLY;
		}

		return string.Join('\n', route.Connection, conversation, redaction.Redact(activity));
	}

	// The card is posted when this runs, so nothing here fails the delivery: the next one would post a second card.
	[SuppressMessage("Design", "CA1031:Do not catch general exception types", Justification = "Any failure here would repeat the post.")]
	private async Task KeepAsync(WorkflowApprovalRequest approval, string reference, CancellationToken cancellationToken)
	{
		try
		{
			if (!await _messages.SetAsync(_provider, approval.ApprovalId, reference, CancellationToken.None).ConfigureAwait(false))
			{
				// The entry is gone: the approval ended while the card was posted, or the store dropped it. No close will reach this card.
				await UpdateAsync(reference, new WorkflowApproval { Request = approval, Status = WorkflowApprovalStatus.Closed }, cancellationToken)
					.ConfigureAwait(false);
			}
		}
		catch (Exception exception) when (exception is not (OutOfMemoryException or StackOverflowException))
		{
			// Only the type: the message of a store can quote its connection string
			LogNotFollowed(approval.ApprovalId, exception.GetType().Name);
			await ForgetAsync(approval.ApprovalId).ConfigureAwait(false);
		}
	}

	// An entry without a reference would fail every further delivery of the approval, so it goes. One with a reference stays.
	[SuppressMessage("Design", "CA1031:Do not catch general exception types", Justification = "Any failure here would repeat the post.")]
	private async Task ForgetAsync(string approvalId)
	{
		try
		{
			if (await _messages.ReadAsync(_provider, approvalId, CancellationToken.None).ConfigureAwait(false) is null)
			{
				await _messages.RemoveAsync(_provider, approvalId, CancellationToken.None).ConfigureAwait(false);
			}
		}
		catch (Exception exception) when (exception is not (OutOfMemoryException or StackOverflowException))
		{
			LogNotFollowed(approvalId, exception.GetType().Name);
		}
	}

	private async Task UpdateAsync(string reference, WorkflowApproval approval, CancellationToken cancellationToken)
	{
		// A card of a webhook, or one whose message was not named, cannot be changed
		if (reference.Split('\n') is not [string connection, string conversation, string activity])
		{
			return;
		}

		TeamsActivity card = TeamsActivity.OfBot(string.Empty, TeamsApprovalCard.Closed(approval));
		try
		{
			_ = await _api.SendAsync(
				GATE_STEP, GATE_STEP, connection, HttpMethod.Put, TeamsApi.ActivityPath(conversation, activity), card, cancellationToken,
				TeamsConnectionTypes.BOT).ConfigureAwait(false);
		}
		catch (Exception exception) when (TeamsApi.RefusedStatus(exception) is 403 or 404 or 410)
		{
			// The message is gone, or the bot is no longer let into the conversation: trying again cannot change that
			if (_logger is not null)
			{
				LogCardGivenUp(_logger, approval.Request.ApprovalId, TeamsApi.RefusedStatus(exception)!.Value);
			}
		}
	}

	private void LogNotFollowed(string approvalId, string error)
	{
		if (_logger is not null)
		{
			LogCardNotFollowed(_logger, approvalId, error);
		}
	}

	[LoggerMessage(EventId = 2312, Level = LogLevel.Warning, Message = "The Teams card of the approval '{ApprovalId}' is posted but cannot be followed: {Error}")]
	private static partial void LogCardNotFollowed(ILogger logger, string approvalId, string error);

	[LoggerMessage(EventId = 2313, Level = LogLevel.Warning, Message = "The Teams card of the approval '{ApprovalId}' cannot be updated any more: status {Status}")]
	private static partial void LogCardGivenUp(ILogger logger, string approvalId, int status);
}
