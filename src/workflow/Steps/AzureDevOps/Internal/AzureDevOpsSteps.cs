// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Workflow.Steps.AzureDevOps.Internal;

/// <summary>Runs the steps of <see cref="IAzureDevOpsSteps"/>.</summary>
/// <param name="client">Sends the requests.</param>
internal sealed class AzureDevOpsSteps(AzureDevOpsClient client) : IAzureDevOpsSteps
{
	internal AzureDevOpsClient Client { get; } = client;

	/// <inheritdoc />
	public Task<AzureDevOpsCreateWorkItemResultV1> CreateWorkItemV1Async(
		AzureDevOpsCreateWorkItemRequestV1 request, StepRunContext? context = null, CancellationToken cancellationToken = default)
		=> throw new NotImplementedException();

	/// <inheritdoc />
	public Task<AzureDevOpsGetWorkItemResultV1> GetWorkItemV1Async(
		AzureDevOpsGetWorkItemRequestV1 request, StepRunContext? context = null, CancellationToken cancellationToken = default)
		=> throw new NotImplementedException();

	/// <inheritdoc />
	public Task<AzureDevOpsUpdateWorkItemResultV1> UpdateWorkItemV1Async(
		AzureDevOpsUpdateWorkItemRequestV1 request, StepRunContext? context = null, CancellationToken cancellationToken = default)
		=> throw new NotImplementedException();

	/// <inheritdoc />
	public Task<AzureDevOpsAddWorkItemCommentResultV1> AddWorkItemCommentV1Async(
		AzureDevOpsAddWorkItemCommentRequestV1 request, StepRunContext? context = null, CancellationToken cancellationToken = default)
		=> throw new NotImplementedException();

	/// <inheritdoc />
	public Task<AzureDevOpsCreatePullRequestResultV1> CreatePullRequestV1Async(
		AzureDevOpsCreatePullRequestRequestV1 request, StepRunContext? context = null, CancellationToken cancellationToken = default)
		=> throw new NotImplementedException();

	/// <inheritdoc />
	public Task<AzureDevOpsGetPullRequestResultV1> GetPullRequestV1Async(
		AzureDevOpsGetPullRequestRequestV1 request, StepRunContext? context = null, CancellationToken cancellationToken = default)
		=> throw new NotImplementedException();

	/// <inheritdoc />
	public Task<AzureDevOpsAddPullRequestThreadResultV1> AddPullRequestThreadV1Async(
		AzureDevOpsAddPullRequestThreadRequestV1 request, StepRunContext? context = null, CancellationToken cancellationToken = default)
		=> throw new NotImplementedException();

	/// <inheritdoc />
	public Task<AzureDevOpsGetFileResultV1> GetFileV1Async(
		AzureDevOpsGetFileRequestV1 request, StepRunContext? context = null, CancellationToken cancellationToken = default)
		=> throw new NotImplementedException();

	/// <inheritdoc />
	public Task<AzureDevOpsPushFileResultV1> PushFileV1Async(
		AzureDevOpsPushFileRequestV1 request, StepRunContext? context = null, CancellationToken cancellationToken = default)
		=> throw new NotImplementedException();

	/// <inheritdoc />
	public Task<AzureDevOpsRunPipelineResultV1> RunPipelineV1Async(
		AzureDevOpsRunPipelineRequestV1 request, StepRunContext? context = null, CancellationToken cancellationToken = default)
		=> throw new NotImplementedException();

	/// <inheritdoc />
	public Task<AzureDevOpsGetPipelineRunResultV1> GetPipelineRunV1Async(
		AzureDevOpsGetPipelineRunRequestV1 request, StepRunContext? context = null, CancellationToken cancellationToken = default)
		=> throw new NotImplementedException();
}
