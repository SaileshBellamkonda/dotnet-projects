// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Workflow.Steps.AzureDevOps;

/// <summary>Workflow steps that work with Azure DevOps through named connections of type <c>azuredevops</c>.</summary>
/// <remarks>
/// A write is sent again only when Azure DevOps refuses it for its rate. A refusal that the step cannot wait out fails the step with the delay in
/// <see cref="WorkflowFailureProperties.RETRY_AFTER_SECONDS"/>.
/// </remarks>
public interface IAzureDevOpsSteps
{
	/// <summary>Creates a work item.</summary>
	/// <param name="request">The input of the step.</param>
	/// <param name="context">The context of the step run, whose step name the connection is checked against, or <see langword="null"/>.</param>
	/// <param name="cancellationToken">A <see cref="CancellationToken"/> that cancels the step.</param>
	/// <returns>A <see cref="Task{TResult}"/> that returns the work item.</returns>
	/// <exception cref="StepFailureException">The connection cannot be used, or Azure DevOps refuses the request or does not answer it.</exception>
	[Step(Name = "AzureDevOps/CreateWorkItem", Version = "V1", Label = "Create an Azure DevOps work item",
		Description = "Creates a work item in a project.", ConnectionsMarked = true)]
	Task<AzureDevOpsCreateWorkItemResultV1> CreateWorkItemV1Async(
		AzureDevOpsCreateWorkItemRequestV1 request, StepRunContext? context = null, CancellationToken cancellationToken = default);

	/// <summary>Reads a work item.</summary>
	/// <param name="request">The input of the step.</param>
	/// <param name="context">The context of the step run, whose step name the connection is checked against, or <see langword="null"/>.</param>
	/// <param name="cancellationToken">A <see cref="CancellationToken"/> that cancels the step.</param>
	/// <returns>A <see cref="Task{TResult}"/> that returns the work item.</returns>
	/// <exception cref="StepFailureException">The connection cannot be used, or Azure DevOps refuses the request or does not answer it.</exception>
	[Step(Name = "AzureDevOps/GetWorkItem", Version = "V1", Label = "Get an Azure DevOps work item",
		Description = "Reads a work item of a project.", ConnectionsMarked = true)]
	Task<AzureDevOpsGetWorkItemResultV1> GetWorkItemV1Async(
		AzureDevOpsGetWorkItemRequestV1 request, StepRunContext? context = null, CancellationToken cancellationToken = default);

	/// <summary>Changes the title, the state or the tags of a work item.</summary>
	/// <param name="request">The input of the step.</param>
	/// <param name="context">The context of the step run, whose step name the connection is checked against, or <see langword="null"/>.</param>
	/// <param name="cancellationToken">A <see cref="CancellationToken"/> that cancels the step.</param>
	/// <returns>A <see cref="Task{TResult}"/> that returns the work item.</returns>
	/// <exception cref="StepFailureException">The connection cannot be used, or Azure DevOps refuses the request or does not answer it.</exception>
	[Step(Name = "AzureDevOps/UpdateWorkItem", Version = "V1", Label = "Update an Azure DevOps work item",
		Description = "Changes the title, the state or the tags of a work item.", ConnectionsMarked = true)]
	Task<AzureDevOpsUpdateWorkItemResultV1> UpdateWorkItemV1Async(
		AzureDevOpsUpdateWorkItemRequestV1 request, StepRunContext? context = null, CancellationToken cancellationToken = default);

	/// <summary>Adds a comment to a work item.</summary>
	/// <param name="request">The input of the step.</param>
	/// <param name="context">The context of the step run, whose step name the connection is checked against, or <see langword="null"/>.</param>
	/// <param name="cancellationToken">A <see cref="CancellationToken"/> that cancels the step.</param>
	/// <returns>A <see cref="Task{TResult}"/> that returns the comment.</returns>
	/// <exception cref="StepFailureException">The connection cannot be used, or Azure DevOps refuses the request or does not answer it.</exception>
	[Step(Name = "AzureDevOps/AddWorkItemComment", Version = "V1", Label = "Comment on an Azure DevOps work item",
		Description = "Adds a comment to a work item.", ConnectionsMarked = true)]
	Task<AzureDevOpsAddWorkItemCommentResultV1> AddWorkItemCommentV1Async(
		AzureDevOpsAddWorkItemCommentRequestV1 request, StepRunContext? context = null, CancellationToken cancellationToken = default);

	/// <summary>Opens a pull request.</summary>
	/// <param name="request">The input of the step.</param>
	/// <param name="context">The context of the step run, whose step name the connection is checked against, or <see langword="null"/>.</param>
	/// <param name="cancellationToken">A <see cref="CancellationToken"/> that cancels the step.</param>
	/// <returns>A <see cref="Task{TResult}"/> that returns the pull request.</returns>
	/// <exception cref="StepFailureException">The connection cannot be used, or Azure DevOps refuses the request or does not answer it.</exception>
	[Step(Name = "AzureDevOps/CreatePullRequest", Version = "V1", Label = "Create an Azure DevOps pull request",
		Description = "Opens a pull request from one branch into another.", ConnectionsMarked = true)]
	Task<AzureDevOpsCreatePullRequestResultV1> CreatePullRequestV1Async(
		AzureDevOpsCreatePullRequestRequestV1 request, StepRunContext? context = null, CancellationToken cancellationToken = default);

	/// <summary>Reads a pull request.</summary>
	/// <param name="request">The input of the step.</param>
	/// <param name="context">The context of the step run, whose step name the connection is checked against, or <see langword="null"/>.</param>
	/// <param name="cancellationToken">A <see cref="CancellationToken"/> that cancels the step.</param>
	/// <returns>A <see cref="Task{TResult}"/> that returns the pull request.</returns>
	/// <exception cref="StepFailureException">The connection cannot be used, or Azure DevOps refuses the request or does not answer it.</exception>
	[Step(Name = "AzureDevOps/GetPullRequest", Version = "V1", Label = "Get an Azure DevOps pull request",
		Description = "Reads a pull request of a repository.", ConnectionsMarked = true)]
	Task<AzureDevOpsGetPullRequestResultV1> GetPullRequestV1Async(
		AzureDevOpsGetPullRequestRequestV1 request, StepRunContext? context = null, CancellationToken cancellationToken = default);

	/// <summary>Starts a thread of comments on a pull request.</summary>
	/// <param name="request">The input of the step.</param>
	/// <param name="context">The context of the step run, whose step name the connection is checked against, or <see langword="null"/>.</param>
	/// <param name="cancellationToken">A <see cref="CancellationToken"/> that cancels the step.</param>
	/// <returns>A <see cref="Task{TResult}"/> that returns the thread.</returns>
	/// <exception cref="StepFailureException">The connection cannot be used, or Azure DevOps refuses the request or does not answer it.</exception>
	[Step(Name = "AzureDevOps/AddPullRequestThread", Version = "V1", Label = "Comment on an Azure DevOps pull request",
		Description = "Starts a thread of comments on a pull request.", ConnectionsMarked = true)]
	Task<AzureDevOpsAddPullRequestThreadResultV1> AddPullRequestThreadV1Async(
		AzureDevOpsAddPullRequestThreadRequestV1 request, StepRunContext? context = null, CancellationToken cancellationToken = default);

	/// <summary>Reads a file of a repository.</summary>
	/// <param name="request">The input of the step.</param>
	/// <param name="context">The context of the step run, whose step name the connection is checked against, or <see langword="null"/>.</param>
	/// <param name="cancellationToken">A <see cref="CancellationToken"/> that cancels the step.</param>
	/// <returns>A <see cref="Task{TResult}"/> that returns the file.</returns>
	/// <exception cref="StepFailureException">The connection cannot be used, or Azure DevOps refuses the request or does not answer it.</exception>
	[Step(Name = "AzureDevOps/GetFile", Version = "V1", Label = "Get an Azure DevOps file",
		Description = "Reads a file of a repository.", ConnectionsMarked = true)]
	Task<AzureDevOpsGetFileResultV1> GetFileV1Async(
		AzureDevOpsGetFileRequestV1 request, StepRunContext? context = null, CancellationToken cancellationToken = default);

	/// <summary>Creates or replaces a file of a repository with a push.</summary>
	/// <param name="request">The input of the step.</param>
	/// <param name="context">The context of the step run, whose step name the connection is checked against, or <see langword="null"/>.</param>
	/// <param name="cancellationToken">A <see cref="CancellationToken"/> that cancels the step.</param>
	/// <returns>A <see cref="Task{TResult}"/> that returns the file and the commit.</returns>
	/// <exception cref="StepFailureException">The connection cannot be used, or Azure DevOps refuses the request or does not answer it.</exception>
	[Step(Name = "AzureDevOps/PushFile", Version = "V1", Label = "Push an Azure DevOps file",
		Description = "Creates or replaces a file of a repository with a push.", ConnectionsMarked = true)]
	Task<AzureDevOpsPushFileResultV1> PushFileV1Async(
		AzureDevOpsPushFileRequestV1 request, StepRunContext? context = null, CancellationToken cancellationToken = default);

	/// <summary>Starts a run of a pipeline.</summary>
	/// <param name="request">The input of the step.</param>
	/// <param name="context">The context of the step run, whose step name the connection is checked against, or <see langword="null"/>.</param>
	/// <param name="cancellationToken">A <see cref="CancellationToken"/> that cancels the step.</param>
	/// <returns>A <see cref="Task{TResult}"/> that returns the run.</returns>
	/// <exception cref="StepFailureException">The connection cannot be used, or Azure DevOps refuses the request or does not answer it.</exception>
	[Step(Name = "AzureDevOps/RunPipeline", Version = "V1", Label = "Run an Azure DevOps pipeline",
		Description = "Starts a run of a pipeline.", ConnectionsMarked = true)]
	Task<AzureDevOpsRunPipelineResultV1> RunPipelineV1Async(
		AzureDevOpsRunPipelineRequestV1 request, StepRunContext? context = null, CancellationToken cancellationToken = default);

	/// <summary>Reads the state of a run of a pipeline.</summary>
	/// <param name="request">The input of the step.</param>
	/// <param name="context">The context of the step run, whose step name the connection is checked against, or <see langword="null"/>.</param>
	/// <param name="cancellationToken">A <see cref="CancellationToken"/> that cancels the step.</param>
	/// <returns>A <see cref="Task{TResult}"/> that returns the run.</returns>
	/// <exception cref="StepFailureException">The connection cannot be used, or Azure DevOps refuses the request or does not answer it.</exception>
	/// <remarks>The step reads once. A workflow that waits for the run reads again after a timer.</remarks>
	[Step(Name = "AzureDevOps/GetPipelineRun", Version = "V1", Label = "Get an Azure DevOps pipeline run",
		Description = "Reads the state of a run of a pipeline.", ConnectionsMarked = true)]
	Task<AzureDevOpsGetPipelineRunResultV1> GetPipelineRunV1Async(
		AzureDevOpsGetPipelineRunRequestV1 request, StepRunContext? context = null, CancellationToken cancellationToken = default);
}
