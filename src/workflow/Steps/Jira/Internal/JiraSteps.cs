// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Workflow.Steps.Jira.Internal;

/// <summary>Runs the steps of <see cref="IJiraSteps"/>.</summary>
/// <param name="client">Sends the requests.</param>
internal sealed class JiraSteps(JiraClient client) : IJiraSteps
{
	internal JiraClient Client { get; } = client;

	/// <inheritdoc />
	public Task<JiraCreateIssueResultV1> CreateIssueV1Async(
		JiraCreateIssueRequestV1 request, StepRunContext? context = null, CancellationToken cancellationToken = default)
		=> throw new NotImplementedException();

	/// <inheritdoc />
	public Task<JiraGetIssueResultV1> GetIssueV1Async(
		JiraGetIssueRequestV1 request, StepRunContext? context = null, CancellationToken cancellationToken = default)
		=> throw new NotImplementedException();

	/// <inheritdoc />
	public Task<JiraUpdateIssueResultV1> UpdateIssueV1Async(
		JiraUpdateIssueRequestV1 request, StepRunContext? context = null, CancellationToken cancellationToken = default)
		=> throw new NotImplementedException();

	/// <inheritdoc />
	public Task<JiraSearchIssuesResultV1> SearchIssuesV1Async(
		JiraSearchIssuesRequestV1 request, StepRunContext? context = null, CancellationToken cancellationToken = default)
		=> throw new NotImplementedException();

	/// <inheritdoc />
	public Task<JiraAddCommentResultV1> AddCommentV1Async(
		JiraAddCommentRequestV1 request, StepRunContext? context = null, CancellationToken cancellationToken = default)
		=> throw new NotImplementedException();

	/// <inheritdoc />
	public Task<JiraListTransitionsResultV1> ListTransitionsV1Async(
		JiraListTransitionsRequestV1 request, StepRunContext? context = null, CancellationToken cancellationToken = default)
		=> throw new NotImplementedException();

	/// <inheritdoc />
	public Task<JiraTransitionResultV1> TransitionV1Async(
		JiraTransitionRequestV1 request, StepRunContext? context = null, CancellationToken cancellationToken = default)
		=> throw new NotImplementedException();
}
