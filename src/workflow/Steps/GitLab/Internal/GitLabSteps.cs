// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Workflow.Steps.GitLab.Internal;

/// <summary>Runs the steps of <see cref="IGitLabSteps"/>.</summary>
/// <param name="client">Sends the requests.</param>
internal sealed class GitLabSteps(GitLabClient client) : IGitLabSteps
{
	internal GitLabClient Client { get; } = client;

	/// <inheritdoc />
	public Task<GitLabCreateIssueResultV1> CreateIssueV1Async(
		GitLabCreateIssueRequestV1 request, StepRunContext? context = null, CancellationToken cancellationToken = default)
		=> throw new NotImplementedException();

	/// <inheritdoc />
	public Task<GitLabGetIssueResultV1> GetIssueV1Async(
		GitLabGetIssueRequestV1 request, StepRunContext? context = null, CancellationToken cancellationToken = default)
		=> throw new NotImplementedException();

	/// <inheritdoc />
	public Task<GitLabUpdateIssueResultV1> UpdateIssueV1Async(
		GitLabUpdateIssueRequestV1 request, StepRunContext? context = null, CancellationToken cancellationToken = default)
		=> throw new NotImplementedException();

	/// <inheritdoc />
	public Task<GitLabAddNoteResultV1> AddNoteV1Async(
		GitLabAddNoteRequestV1 request, StepRunContext? context = null, CancellationToken cancellationToken = default)
		=> throw new NotImplementedException();

	/// <inheritdoc />
	public Task<GitLabCreateMergeRequestResultV1> CreateMergeRequestV1Async(
		GitLabCreateMergeRequestRequestV1 request, StepRunContext? context = null, CancellationToken cancellationToken = default)
		=> throw new NotImplementedException();

	/// <inheritdoc />
	public Task<GitLabGetMergeRequestResultV1> GetMergeRequestV1Async(
		GitLabGetMergeRequestRequestV1 request, StepRunContext? context = null, CancellationToken cancellationToken = default)
		=> throw new NotImplementedException();

	/// <inheritdoc />
	public Task<GitLabGetFileResultV1> GetFileV1Async(
		GitLabGetFileRequestV1 request, StepRunContext? context = null, CancellationToken cancellationToken = default)
		=> throw new NotImplementedException();

	/// <inheritdoc />
	public Task<GitLabCommitFileResultV1> CommitFileV1Async(
		GitLabCommitFileRequestV1 request, StepRunContext? context = null, CancellationToken cancellationToken = default)
		=> throw new NotImplementedException();

	/// <inheritdoc />
	public Task<GitLabRunPipelineResultV1> RunPipelineV1Async(
		GitLabRunPipelineRequestV1 request, StepRunContext? context = null, CancellationToken cancellationToken = default)
		=> throw new NotImplementedException();

	/// <inheritdoc />
	public Task<GitLabGetPipelineResultV1> GetPipelineV1Async(
		GitLabGetPipelineRequestV1 request, StepRunContext? context = null, CancellationToken cancellationToken = default)
		=> throw new NotImplementedException();
}
