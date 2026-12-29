// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using GoldBull.Workflow.Steps.Slack.Internal;

namespace GoldBull.Workflow.Steps.Slack;

/// <summary>Shows approvals as cards in Slack channels and replaces a card when its approval ends.</summary>
/// <remarks>
/// <para>
/// An approval is shown in the channel that <see cref="SlackWorkflowApprovalGateOptions.Routes"/> gives its group, once per approval. A card is
/// followed through the <see cref="IWorkflowChatMessageStore"/>. With the store in memory, a card stays open with its buttons after a restart and
/// where another worker closes the approval; a click then answers with the current state.
/// </para>
/// <para>
/// A delivery that fails is made again. When Slack accepts a card but its answer is lost, the next delivery posts a second one.
/// </para>
/// </remarks>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Matches this repo's UPPER_SNAKE_CASE convention for const fields.")]
public sealed partial class SlackWorkflowApprovalGate : IWorkflowApprovalGate
{
	// The step name the connection is checked against
	private const string GATE_STEP = "Slack/ApprovalGate";

	private readonly SlackApi _api;
	private readonly IWorkflowChatMessageStore _messages;
	private readonly SlackWorkflowApprovalGateOptions _options;
	private readonly string _provider;
	private readonly TimeProvider _clock;
	private readonly ILogger? _logger;

	internal SlackWorkflowApprovalGate(
		SlackApi api, IWorkflowChatMessageStore messages, SlackWorkflowApprovalGateOptions options, string provider, TimeProvider clock, ILogger? logger)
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
	/// <exception cref="InvalidOperationException">Another delivery is posting the card, so this one is to be made again.</exception>
	/// <exception cref="StepFailureException">Slack refuses the card.</exception>
	/// <exception cref="ConnectionException">The connection cannot be used, or the request fails.</exception>
	public async Task OpenAsync(WorkflowApprovalRequest approval, CancellationToken cancellationToken = default)
	{
		ArgumentNullException.ThrowIfNull(approval);
		if (!_options.Routes.TryGetValue(approval.GroupName, out string? channel))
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
			reference = await PostAsync(approval, channel, cancellationToken).ConfigureAwait(false);
		}
		catch
		{
			// Also after a cancellation, so that the next delivery can post
			await _messages.RemoveAsync(_provider, approval.ApprovalId, CancellationToken.None).ConfigureAwait(false);
			throw;
		}

		await KeepAsync(approval, reference, cancellationToken).ConfigureAwait(false);
	}

	/// <summary>Replaces the card of an approval that no longer needs a decision, when this gate knows where it is.</summary>
	/// <param name="approval">The approval with what became of it.</param>
	/// <param name="cancellationToken">A <see cref="CancellationToken"/> to observe while waiting for the task to complete.</param>
	/// <returns>A <see cref="Task"/> that represents the asynchronous operation.</returns>
	/// <exception cref="ArgumentNullException">Thrown when <paramref name="approval"/> is <see langword="null"/>.</exception>
	/// <exception cref="StepFailureException">Slack refuses the update for now.</exception>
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

	private async Task<string> PostAsync(WorkflowApprovalRequest approval, string channel, CancellationToken cancellationToken)
	{
		SlackCard card = SlackApprovalCard.Open(approval, _options.TaskHub);
		(SlackMessageReply reply, IConnectionRedaction redaction) = await _api.CallAsync(
			GATE_STEP, GATE_STEP, _options.Connection, "chat.postMessage", SlackMessageBody.Post(channel, card.Text, card.Blocks, threadTs: null),
			SlackJsonContext.Default.SlackMessageReply, cancellationToken).ConfigureAwait(false);

		// Neither the id of a channel nor a timestamp holds a space
		return SlackApi.Required(reply.Channel, GATE_STEP, _options.Connection, redaction) + " "
			+ SlackApi.Required(reply.Ts, GATE_STEP, _options.Connection, redaction);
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
			LogNotFollowed(approval.ApprovalId, exception);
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
			LogNotFollowed(approvalId, exception);
		}
	}

	// Only the type: the message of a store can quote its connection string
	private void LogNotFollowed(string approvalId, Exception exception)
	{
		if (_logger is not null)
		{
			LogCardNotFollowed(_logger, approvalId, exception.GetType().Name);
		}
	}

	private async Task UpdateAsync(string reference, WorkflowApproval approval, CancellationToken cancellationToken)
	{
		int space = reference.IndexOf(' ', StringComparison.Ordinal);
		SlackCard card = SlackApprovalCard.Closed(approval);
		SlackMessageBody body = SlackMessageBody.Update(reference[..space], reference[(space + 1)..], card.Text, card.Blocks);
		try
		{
			_ = await _api.CallAsync(
				GATE_STEP, GATE_STEP, _options.Connection, "chat.update", body, SlackJsonContext.Default.SlackMessageReply, cancellationToken)
				.ConfigureAwait(false);
		}
		catch (StepFailureException failure)
			when (SlackApi.ErrorCode(failure) is "message_not_found" or "channel_not_found" or "cant_update_message" or "is_archived" or "edit_window_closed")
		{
			// Trying again cannot change the answer
			if (_logger is not null)
			{
				LogCardGivenUp(_logger, approval.Request.ApprovalId, SlackApi.ErrorCode(failure)!);
			}
		}
	}

	[LoggerMessage(EventId = 2302, Level = LogLevel.Warning, Message = "The Slack card of the approval '{ApprovalId}' is posted but cannot be followed: {Error}")]
	private static partial void LogCardNotFollowed(ILogger logger, string approvalId, string error);

	[LoggerMessage(EventId = 2303, Level = LogLevel.Warning, Message = "The Slack card of the approval '{ApprovalId}' cannot be updated any more: {Error}")]
	private static partial void LogCardGivenUp(ILogger logger, string approvalId, string error);
}
