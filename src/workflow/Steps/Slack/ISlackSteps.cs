// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Workflow.Steps.Slack;

/// <summary>Workflow steps that work with Slack through named connections of type <c>slack</c>.</summary>
/// <remarks>
/// A write is sent again only when Slack refuses it for its rate. A refusal that the step cannot wait out fails the step with the delay in
/// <see cref="WorkflowFailureProperties.RETRY_AFTER_SECONDS"/>. A repeated step run posts its message again. The text of a message is escaped, so
/// that workflow data in it mentions nobody; blocks are sent as they are.
/// </remarks>
public interface ISlackSteps
{
	/// <summary>Posts a message to a channel.</summary>
	/// <param name="request">The input of the step.</param>
	/// <param name="context">The context of the step run, whose step name the connection is checked against, or <see langword="null"/>.</param>
	/// <param name="cancellationToken">A <see cref="CancellationToken"/> that cancels the step.</param>
	/// <returns>A <see cref="Task{TResult}"/> that returns the channel and the timestamp of the message.</returns>
	/// <exception cref="StepFailureException">The connection cannot be used, or Slack refuses the request or does not answer it.</exception>
	[Step(Name = "Slack/PostMessage", Version = "V1", Label = "Post a Slack message",
		Description = "Posts a message to a Slack channel through a named connection.", ConnectionsMarked = true)]
	Task<SlackPostMessageResultV1> PostMessageV1Async(SlackPostMessageRequestV1 request, StepRunContext? context = null, CancellationToken cancellationToken = default);

	/// <summary>Replaces the text and the blocks of a message that was posted before.</summary>
	/// <param name="request">The input of the step.</param>
	/// <param name="context">The context of the step run, whose step name the connection is checked against, or <see langword="null"/>.</param>
	/// <param name="cancellationToken">A <see cref="CancellationToken"/> that cancels the step.</param>
	/// <returns>A <see cref="Task{TResult}"/> that returns the channel and the timestamp of the message.</returns>
	/// <exception cref="StepFailureException">The connection cannot be used, or Slack refuses the request or does not answer it.</exception>
	[Step(Name = "Slack/UpdateMessage", Version = "V1", Label = "Update a Slack message",
		Description = "Changes a Slack message that was posted before.", ConnectionsMarked = true)]
	Task<SlackUpdateMessageResultV1> UpdateMessageV1Async(SlackUpdateMessageRequestV1 request, StepRunContext? context = null, CancellationToken cancellationToken = default);

	/// <summary>Finds the user who has an e-mail address.</summary>
	/// <param name="request">The input of the step.</param>
	/// <param name="context">The context of the step run, whose step name the connection is checked against, or <see langword="null"/>.</param>
	/// <param name="cancellationToken">A <see cref="CancellationToken"/> that cancels the step.</param>
	/// <returns>A <see cref="Task{TResult}"/> that returns the user.</returns>
	/// <exception cref="StepFailureException">
	/// The connection cannot be used, no user has the address, or Slack refuses the request or does not answer it.
	/// </exception>
	[Step(Name = "Slack/FindUser", Version = "V1", Label = "Find a Slack user",
		Description = "Finds a Slack user by e-mail address.", ConnectionsMarked = true)]
	Task<SlackFindUserResultV1> FindUserV1Async(SlackFindUserRequestV1 request, StepRunContext? context = null, CancellationToken cancellationToken = default);
}
