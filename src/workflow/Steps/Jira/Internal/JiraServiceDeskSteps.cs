// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Workflow.Steps.Jira.Internal;

/// <summary>Runs the steps of <see cref="IJiraServiceDeskSteps"/>.</summary>
/// <param name="client">Sends the requests.</param>
internal sealed class JiraServiceDeskSteps(JiraClient client) : IJiraServiceDeskSteps
{
	internal JiraClient Client { get; } = client;

	/// <inheritdoc />
	public Task<JiraServiceDeskCreateRequestResultV1> CreateRequestV1Async(
		JiraServiceDeskCreateRequestRequestV1 request, StepRunContext? context = null, CancellationToken cancellationToken = default)
		=> throw new NotImplementedException();

	/// <inheritdoc />
	public Task<JiraServiceDeskGetRequestResultV1> GetRequestV1Async(
		JiraServiceDeskGetRequestRequestV1 request, StepRunContext? context = null, CancellationToken cancellationToken = default)
		=> throw new NotImplementedException();

	/// <inheritdoc />
	public Task<JiraServiceDeskAddCommentResultV1> AddCommentV1Async(
		JiraServiceDeskAddCommentRequestV1 request, StepRunContext? context = null, CancellationToken cancellationToken = default)
		=> throw new NotImplementedException();

	/// <inheritdoc />
	public Task<JiraServiceDeskTransitionResultV1> TransitionV1Async(
		JiraServiceDeskTransitionRequestV1 request, StepRunContext? context = null, CancellationToken cancellationToken = default)
		=> throw new NotImplementedException();
}
