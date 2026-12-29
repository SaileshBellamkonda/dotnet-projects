// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Workflow.Steps.Teams;

/// <summary>Workflow steps that post to Microsoft Teams through a bot or a Workflows webhook.</summary>
/// <remarks>
/// The bot steps name a connection of type <c>teamsbot</c>, whose address is the configured service address of the bot; no input changes it. The
/// webhook step names a connection of type <c>teamswebhook</c>, whose address is the webhook itself and is a secret. A step fails, and sends nothing,
/// when its connection is of another type. A write is sent again only when
/// the service refuses it for its rate, and a refusal that the step cannot wait out fails the step with the delay in
/// <see cref="WorkflowFailureProperties.RETRY_AFTER_SECONDS"/>. A repeated step run posts its message again.
/// </remarks>
public interface ITeamsSteps
{
	/// <summary>Posts a message to a conversation, or a reply to a message of it.</summary>
	/// <param name="request">The input of the step.</param>
	/// <param name="context">The context of the step run, whose step name the connection is checked against, or <see langword="null"/>.</param>
	/// <param name="cancellationToken">A <see cref="CancellationToken"/> that cancels the step.</param>
	/// <returns>A <see cref="Task{TResult}"/> that returns the conversation and the id of the message.</returns>
	/// <exception cref="StepFailureException">The connection cannot be used, or Teams refuses the request or does not answer it.</exception>
	[Step(Name = "Teams/PostMessage", Version = "V1", Label = "Post a Teams message",
		Description = "Posts a message or a card to a Teams conversation as a bot.", ConnectionsMarked = true)]
	Task<TeamsPostMessageResultV1> PostMessageV1Async(TeamsPostMessageRequestV1 request, StepRunContext? context = null, CancellationToken cancellationToken = default);

	/// <summary>Replaces the text and the card of a message that the bot posted before.</summary>
	/// <param name="request">The input of the step.</param>
	/// <param name="context">The context of the step run, whose step name the connection is checked against, or <see langword="null"/>.</param>
	/// <param name="cancellationToken">A <see cref="CancellationToken"/> that cancels the step.</param>
	/// <returns>A <see cref="Task{TResult}"/> that returns the conversation and the id of the message.</returns>
	/// <exception cref="StepFailureException">The connection cannot be used, or Teams refuses the request or does not answer it.</exception>
	[Step(Name = "Teams/UpdateMessage", Version = "V1", Label = "Update a Teams message",
		Description = "Changes a Teams message that the bot posted before.", ConnectionsMarked = true)]
	Task<TeamsUpdateMessageResultV1> UpdateMessageV1Async(TeamsUpdateMessageRequestV1 request, StepRunContext? context = null, CancellationToken cancellationToken = default);

	/// <summary>Posts a card or a text to a Workflows webhook.</summary>
	/// <param name="request">The input of the step.</param>
	/// <param name="context">The context of the step run, whose step name the connection is checked against, or <see langword="null"/>.</param>
	/// <param name="cancellationToken">A <see cref="CancellationToken"/> that cancels the step.</param>
	/// <returns>A <see cref="Task{TResult}"/> that returns the status that accepted the card.</returns>
	/// <exception cref="StepFailureException">The connection cannot be used, or the webhook refuses the request or does not answer it.</exception>
	[Step(Name = "Teams/PostWebhookCard", Version = "V1", Label = "Post a Teams webhook card",
		Description = "Posts a card or a text to a Teams channel through a Workflows webhook.", ConnectionsMarked = true)]
	Task<TeamsPostWebhookCardResultV1> PostWebhookCardV1Async(TeamsPostWebhookCardRequestV1 request, StepRunContext? context = null, CancellationToken cancellationToken = default);
}
