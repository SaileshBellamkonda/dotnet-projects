// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Workflow.Steps.Jira;

/// <summary>Workflow steps that work with Jira issues through named connections of type <c>jira</c>.</summary>
/// <remarks>
/// A write is sent again only when Jira refuses it for its rate. A refusal that the step cannot wait out fails the step with the delay in
/// <see cref="WorkflowFailureProperties.RETRY_AFTER_SECONDS"/>.
/// </remarks>
public interface IJiraSteps
{
	/// <summary>Creates an issue.</summary>
	/// <param name="request">The input of the step.</param>
	/// <param name="context">The context of the step run, whose step name the connection is checked against, or <see langword="null"/>.</param>
	/// <param name="cancellationToken">A <see cref="CancellationToken"/> that cancels the step.</param>
	/// <returns>A <see cref="Task{TResult}"/> that returns the issue.</returns>
	/// <exception cref="StepFailureException">The connection cannot be used, or Jira refuses the request or does not answer it.</exception>
	[Step(Name = "Jira/CreateIssue", Version = "V1", Label = "Create a Jira issue",
		Description = "Creates an issue in a project.", ConnectionsMarked = true)]
	Task<JiraCreateIssueResultV1> CreateIssueV1Async(
		JiraCreateIssueRequestV1 request, StepRunContext? context = null, CancellationToken cancellationToken = default);

	/// <summary>Reads an issue.</summary>
	/// <param name="request">The input of the step.</param>
	/// <param name="context">The context of the step run, whose step name the connection is checked against, or <see langword="null"/>.</param>
	/// <param name="cancellationToken">A <see cref="CancellationToken"/> that cancels the step.</param>
	/// <returns>A <see cref="Task{TResult}"/> that returns the issue.</returns>
	/// <exception cref="StepFailureException">The connection cannot be used, or Jira refuses the request or does not answer it.</exception>
	[Step(Name = "Jira/GetIssue", Version = "V1", Label = "Get a Jira issue",
		Description = "Reads an issue.", ConnectionsMarked = true)]
	Task<JiraGetIssueResultV1> GetIssueV1Async(
		JiraGetIssueRequestV1 request, StepRunContext? context = null, CancellationToken cancellationToken = default);

	/// <summary>Changes the summary, the description or the labels of an issue.</summary>
	/// <param name="request">The input of the step.</param>
	/// <param name="context">The context of the step run, whose step name the connection is checked against, or <see langword="null"/>.</param>
	/// <param name="cancellationToken">A <see cref="CancellationToken"/> that cancels the step.</param>
	/// <returns>A <see cref="Task{TResult}"/> that returns the issue.</returns>
	/// <exception cref="StepFailureException">The connection cannot be used, or Jira refuses the request or does not answer it.</exception>
	[Step(Name = "Jira/UpdateIssue", Version = "V1", Label = "Update a Jira issue",
		Description = "Changes the summary, the description or the labels of an issue.", ConnectionsMarked = true)]
	Task<JiraUpdateIssueResultV1> UpdateIssueV1Async(
		JiraUpdateIssueRequestV1 request, StepRunContext? context = null, CancellationToken cancellationToken = default);

	/// <summary>Searches issues with a JQL query, one page at a time.</summary>
	/// <param name="request">The input of the step.</param>
	/// <param name="context">The context of the step run, whose step name the connection is checked against, or <see langword="null"/>.</param>
	/// <param name="cancellationToken">A <see cref="CancellationToken"/> that cancels the step.</param>
	/// <returns>A <see cref="Task{TResult}"/> that returns a page of issues.</returns>
	/// <exception cref="StepFailureException">The connection cannot be used, or Jira refuses the request or does not answer it.</exception>
	[Step(Name = "Jira/SearchIssues", Version = "V1", Label = "Search Jira issues",
		Description = "Searches issues with a JQL query, one page at a time.", ConnectionsMarked = true)]
	Task<JiraSearchIssuesResultV1> SearchIssuesV1Async(
		JiraSearchIssuesRequestV1 request, StepRunContext? context = null, CancellationToken cancellationToken = default);

	/// <summary>Adds a comment to an issue.</summary>
	/// <param name="request">The input of the step.</param>
	/// <param name="context">The context of the step run, whose step name the connection is checked against, or <see langword="null"/>.</param>
	/// <param name="cancellationToken">A <see cref="CancellationToken"/> that cancels the step.</param>
	/// <returns>A <see cref="Task{TResult}"/> that returns the comment.</returns>
	/// <exception cref="StepFailureException">The connection cannot be used, or Jira refuses the request or does not answer it.</exception>
	/// <remarks>
	/// On an issue of a service management project, the customer can see such a comment. <c>JiraServiceDesk/AddComment</c> adds one that only agents see.
	/// </remarks>
	[Step(Name = "Jira/AddComment", Version = "V1", Label = "Comment on a Jira issue",
		Description = "Adds a comment to an issue. On a service desk issue the customer can see it.", ConnectionsMarked = true)]
	Task<JiraAddCommentResultV1> AddCommentV1Async(
		JiraAddCommentRequestV1 request, StepRunContext? context = null, CancellationToken cancellationToken = default);

	/// <summary>Lists the transitions that an issue can make from its status.</summary>
	/// <param name="request">The input of the step.</param>
	/// <param name="context">The context of the step run, whose step name the connection is checked against, or <see langword="null"/>.</param>
	/// <param name="cancellationToken">A <see cref="CancellationToken"/> that cancels the step.</param>
	/// <returns>A <see cref="Task{TResult}"/> that returns the transitions.</returns>
	/// <exception cref="StepFailureException">The connection cannot be used, or Jira refuses the request or does not answer it.</exception>
	[Step(Name = "Jira/ListTransitions", Version = "V1", Label = "List Jira transitions",
		Description = "Lists the transitions that an issue can make from its status.", ConnectionsMarked = true)]
	Task<JiraListTransitionsResultV1> ListTransitionsV1Async(
		JiraListTransitionsRequestV1 request, StepRunContext? context = null, CancellationToken cancellationToken = default);

	/// <summary>Moves an issue through one of its transitions.</summary>
	/// <param name="request">The input of the step.</param>
	/// <param name="context">The context of the step run, whose step name the connection is checked against, or <see langword="null"/>.</param>
	/// <param name="cancellationToken">A <see cref="CancellationToken"/> that cancels the step.</param>
	/// <returns>A <see cref="Task{TResult}"/> that returns the issue.</returns>
	/// <exception cref="StepFailureException">The connection cannot be used, or Jira refuses the request or does not answer it.</exception>
	[Step(Name = "Jira/Transition", Version = "V1", Label = "Move a Jira issue",
		Description = "Moves an issue through one of its transitions.", ConnectionsMarked = true)]
	Task<JiraTransitionResultV1> TransitionV1Async(
		JiraTransitionRequestV1 request, StepRunContext? context = null, CancellationToken cancellationToken = default);
}
