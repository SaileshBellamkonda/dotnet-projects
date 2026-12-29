// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Diagnostics.Metrics;

namespace GoldBull.Workflow.Steps.GitHub.Internal;

/// <summary>Runs the steps of <see cref="IGitHubSteps"/>.</summary>
/// <param name="client">Sends the requests.</param>
/// <param name="meterFactory">Makes the meter of the counters, or <see langword="null"/> for the shared one.</param>
internal sealed class GitHubSteps(GitHubClient client, IMeterFactory? meterFactory) : IGitHubSteps
{
	internal GitHubClient Client { get; } = client;

	internal IMeterFactory? MeterFactory { get; } = meterFactory;

	/// <inheritdoc />
	public Task<GitHubCreateIssueResultV1> CreateIssueV1Async(
		GitHubCreateIssueRequestV1 request, StepRunContext? context = null, CancellationToken cancellationToken = default)
		=> throw new NotImplementedException();

	/// <inheritdoc />
	public Task<GitHubGetIssueResultV1> GetIssueV1Async(
		GitHubGetIssueRequestV1 request, StepRunContext? context = null, CancellationToken cancellationToken = default)
		=> throw new NotImplementedException();

	/// <inheritdoc />
	public Task<GitHubUpdateIssueResultV1> UpdateIssueV1Async(
		GitHubUpdateIssueRequestV1 request, StepRunContext? context = null, CancellationToken cancellationToken = default)
		=> throw new NotImplementedException();

	/// <inheritdoc />
	public Task<GitHubAddCommentResultV1> AddCommentV1Async(
		GitHubAddCommentRequestV1 request, StepRunContext? context = null, CancellationToken cancellationToken = default)
		=> throw new NotImplementedException();

	/// <inheritdoc />
	public Task<GitHubCreatePullRequestResultV1> CreatePullRequestV1Async(
		GitHubCreatePullRequestRequestV1 request, StepRunContext? context = null, CancellationToken cancellationToken = default)
		=> throw new NotImplementedException();

	/// <inheritdoc />
	public Task<GitHubGetPullRequestResultV1> GetPullRequestV1Async(
		GitHubGetPullRequestRequestV1 request, StepRunContext? context = null, CancellationToken cancellationToken = default)
		=> throw new NotImplementedException();

	/// <inheritdoc />
	public Task<GitHubGetFileResultV1> GetFileV1Async(
		GitHubGetFileRequestV1 request, StepRunContext? context = null, CancellationToken cancellationToken = default)
		=> throw new NotImplementedException();

	/// <inheritdoc />
	public Task<GitHubPutFileResultV1> PutFileV1Async(
		GitHubPutFileRequestV1 request, StepRunContext? context = null, CancellationToken cancellationToken = default)
		=> throw new NotImplementedException();

	/// <inheritdoc />
	public Task<GitHubDispatchWorkflowResultV1> DispatchWorkflowV1Async(
		GitHubDispatchWorkflowRequestV1 request, StepRunContext? context = null, CancellationToken cancellationToken = default)
		=> throw new NotImplementedException();

	/// <inheritdoc />
	public Task<GitHubGetWorkflowRunResultV1> GetWorkflowRunV1Async(
		GitHubGetWorkflowRunRequestV1 request, StepRunContext? context = null, CancellationToken cancellationToken = default)
		=> throw new NotImplementedException();
}
