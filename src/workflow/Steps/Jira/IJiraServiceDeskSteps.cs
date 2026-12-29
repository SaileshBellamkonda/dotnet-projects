// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Workflow.Steps.Jira;

/// <summary>Workflow steps that work with Jira Service Management requests through named connections of type <c>jira</c>.</summary>
/// <remarks>
/// A write is sent again only when Jira refuses it for its rate. A refusal that the step cannot wait out fails the step with the delay in
/// <see cref="WorkflowFailureProperties.RETRY_AFTER_SECONDS"/>.
/// </remarks>
public interface IJiraServiceDeskSteps
{
	/// <summary>Creates a customer request.</summary>
	/// <param name="request">The input of the step.</param>
	/// <param name="context">The context of the step run, whose step name the connection is checked against, or <see langword="null"/>.</param>
	/// <param name="cancellationToken">A <see cref="CancellationToken"/> that cancels the step.</param>
	/// <returns>A <see cref="Task{TResult}"/> that returns the request.</returns>
	/// <exception cref="StepFailureException">The connection cannot be used, or Jira refuses the request or does not answer it.</exception>
	[Step(Name = "JiraServiceDesk/CreateRequest", Version = "V1", Label = "Create a service desk request",
		Description = "Creates a customer request in a service desk.", ConnectionsMarked = true)]
	Task<JiraServiceDeskCreateRequestResultV1> CreateRequestV1Async(
		JiraServiceDeskCreateRequestRequestV1 request, StepRunContext? context = null, CancellationToken cancellationToken = default);

	/// <summary>Reads a customer request.</summary>
	/// <param name="request">The input of the step.</param>
	/// <param name="context">The context of the step run, whose step name the connection is checked against, or <see langword="null"/>.</param>
	/// <param name="cancellationToken">A <see cref="CancellationToken"/> that cancels the step.</param>
	/// <returns>A <see cref="Task{TResult}"/> that returns the request.</returns>
	/// <exception cref="StepFailureException">The connection cannot be used, or Jira refuses the request or does not answer it.</exception>
	[Step(Name = "JiraServiceDesk/GetRequest", Version = "V1", Label = "Get a service desk request",
		Description = "Reads a customer request.", ConnectionsMarked = true)]
	Task<JiraServiceDeskGetRequestResultV1> GetRequestV1Async(
		JiraServiceDeskGetRequestRequestV1 request, StepRunContext? context = null, CancellationToken cancellationToken = default);

	/// <summary>Adds a comment to a customer request, which only agents see unless the input says otherwise.</summary>
	/// <param name="request">The input of the step.</param>
	/// <param name="context">The context of the step run, whose step name the connection is checked against, or <see langword="null"/>.</param>
	/// <param name="cancellationToken">A <see cref="CancellationToken"/> that cancels the step.</param>
	/// <returns>A <see cref="Task{TResult}"/> that returns the comment.</returns>
	/// <exception cref="StepFailureException">The connection cannot be used, or Jira refuses the request or does not answer it.</exception>
	[Step(Name = "JiraServiceDesk/AddComment", Version = "V1", Label = "Comment on a service desk request",
		Description = "Adds a comment to a customer request, which only agents see unless it is public.", ConnectionsMarked = true)]
	Task<JiraServiceDeskAddCommentResultV1> AddCommentV1Async(
		JiraServiceDeskAddCommentRequestV1 request, StepRunContext? context = null, CancellationToken cancellationToken = default);

	/// <summary>Moves a customer request through one of its customer transitions.</summary>
	/// <param name="request">The input of the step.</param>
	/// <param name="context">The context of the step run, whose step name the connection is checked against, or <see langword="null"/>.</param>
	/// <param name="cancellationToken">A <see cref="CancellationToken"/> that cancels the step.</param>
	/// <returns>A <see cref="Task{TResult}"/> that returns the request.</returns>
	/// <exception cref="StepFailureException">The connection cannot be used, or Jira refuses the request or does not answer it.</exception>
	[Step(Name = "JiraServiceDesk/Transition", Version = "V1", Label = "Move a service desk request",
		Description = "Moves a customer request through one of its transitions.", ConnectionsMarked = true)]
	Task<JiraServiceDeskTransitionResultV1> TransitionV1Async(
		JiraServiceDeskTransitionRequestV1 request, StepRunContext? context = null, CancellationToken cancellationToken = default);
}
