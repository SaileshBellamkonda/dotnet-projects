// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Workflow.Steps.GitLab;

/// <summary>Workflow steps that work with GitLab through named connections of type <c>gitlab</c>.</summary>
/// <remarks>
/// A write is sent again only when GitLab refuses it for its rate. A refusal that the step cannot wait out fails the step with the delay in
/// <see cref="WorkflowFailureProperties.RETRY_AFTER_SECONDS"/>.
/// </remarks>
public interface IGitLabSteps
{
	/// <summary>Creates an issue.</summary>
	/// <param name="request">The input of the step.</param>
	/// <param name="context">The context of the step run, whose step name the connection is checked against, or <see langword="null"/>.</param>
	/// <param name="cancellationToken">A <see cref="CancellationToken"/> that cancels the step.</param>
	/// <returns>A <see cref="Task{TResult}"/> that returns the issue.</returns>
	/// <exception cref="StepFailureException">The connection cannot be used, or GitLab refuses the request or does not answer it.</exception>
	[Step(Name = "GitLab/CreateIssue", Version = "V1", Label = "Create a GitLab issue",
		Description = "Creates an issue in a project.", ConnectionsMarked = true)]
	Task<GitLabCreateIssueResultV1> CreateIssueV1Async(GitLabCreateIssueRequestV1 request, StepRunContext? context = null, CancellationToken cancellationToken = default);

	/// <summary>Reads an issue.</summary>
	/// <param name="request">The input of the step.</param>
	/// <param name="context">The context of the step run, whose step name the connection is checked against, or <see langword="null"/>.</param>
	/// <param name="cancellationToken">A <see cref="CancellationToken"/> that cancels the step.</param>
	/// <returns>A <see cref="Task{TResult}"/> that returns the issue.</returns>
	/// <exception cref="StepFailureException">The connection cannot be used, or GitLab refuses the request or does not answer it.</exception>
	[Step(Name = "GitLab/GetIssue", Version = "V1", Label = "Get a GitLab issue",
		Description = "Reads an issue of a project.", ConnectionsMarked = true)]
	Task<GitLabGetIssueResultV1> GetIssueV1Async(GitLabGetIssueRequestV1 request, StepRunContext? context = null, CancellationToken cancellationToken = default);

	/// <summary>Changes the title, the state or the labels of an issue.</summary>
	/// <param name="request">The input of the step.</param>
	/// <param name="context">The context of the step run, whose step name the connection is checked against, or <see langword="null"/>.</param>
	/// <param name="cancellationToken">A <see cref="CancellationToken"/> that cancels the step.</param>
	/// <returns>A <see cref="Task{TResult}"/> that returns the issue.</returns>
	/// <exception cref="StepFailureException">The connection cannot be used, or GitLab refuses the request or does not answer it.</exception>
	[Step(Name = "GitLab/UpdateIssue", Version = "V1", Label = "Update a GitLab issue",
		Description = "Changes the title, the state or the labels of an issue.", ConnectionsMarked = true)]
	Task<GitLabUpdateIssueResultV1> UpdateIssueV1Async(GitLabUpdateIssueRequestV1 request, StepRunContext? context = null, CancellationToken cancellationToken = default);

	/// <summary>Adds a note to an issue or a merge request.</summary>
	/// <param name="request">The input of the step.</param>
	/// <param name="context">The context of the step run, whose step name the connection is checked against, or <see langword="null"/>.</param>
	/// <param name="cancellationToken">A <see cref="CancellationToken"/> that cancels the step.</param>
	/// <returns>A <see cref="Task{TResult}"/> that returns the note.</returns>
	/// <exception cref="StepFailureException">The connection cannot be used, or GitLab refuses the request or does not answer it.</exception>
	[Step(Name = "GitLab/AddNote", Version = "V1", Label = "Comment in GitLab",
		Description = "Adds a note to an issue or a merge request.", ConnectionsMarked = true)]
	Task<GitLabAddNoteResultV1> AddNoteV1Async(GitLabAddNoteRequestV1 request, StepRunContext? context = null, CancellationToken cancellationToken = default);

	/// <summary>Opens a merge request.</summary>
	/// <param name="request">The input of the step.</param>
	/// <param name="context">The context of the step run, whose step name the connection is checked against, or <see langword="null"/>.</param>
	/// <param name="cancellationToken">A <see cref="CancellationToken"/> that cancels the step.</param>
	/// <returns>A <see cref="Task{TResult}"/> that returns the merge request.</returns>
	/// <exception cref="StepFailureException">The connection cannot be used, or GitLab refuses the request or does not answer it.</exception>
	[Step(Name = "GitLab/CreateMergeRequest", Version = "V1", Label = "Create a GitLab merge request",
		Description = "Opens a merge request from one branch into another.", ConnectionsMarked = true)]
	Task<GitLabCreateMergeRequestResultV1> CreateMergeRequestV1Async(GitLabCreateMergeRequestRequestV1 request, StepRunContext? context = null, CancellationToken cancellationToken = default);

	/// <summary>Reads a merge request.</summary>
	/// <param name="request">The input of the step.</param>
	/// <param name="context">The context of the step run, whose step name the connection is checked against, or <see langword="null"/>.</param>
	/// <param name="cancellationToken">A <see cref="CancellationToken"/> that cancels the step.</param>
	/// <returns>A <see cref="Task{TResult}"/> that returns the merge request.</returns>
	/// <exception cref="StepFailureException">The connection cannot be used, or GitLab refuses the request or does not answer it.</exception>
	[Step(Name = "GitLab/GetMergeRequest", Version = "V1", Label = "Get a GitLab merge request",
		Description = "Reads a merge request of a project.", ConnectionsMarked = true)]
	Task<GitLabGetMergeRequestResultV1> GetMergeRequestV1Async(GitLabGetMergeRequestRequestV1 request, StepRunContext? context = null, CancellationToken cancellationToken = default);

	/// <summary>Reads a file of a repository.</summary>
	/// <param name="request">The input of the step.</param>
	/// <param name="context">The context of the step run, whose step name the connection is checked against, or <see langword="null"/>.</param>
	/// <param name="cancellationToken">A <see cref="CancellationToken"/> that cancels the step.</param>
	/// <returns>A <see cref="Task{TResult}"/> that returns the file.</returns>
	/// <exception cref="StepFailureException">The connection cannot be used, or GitLab refuses the request or does not answer it.</exception>
	[Step(Name = "GitLab/GetFile", Version = "V1", Label = "Get a GitLab file",
		Description = "Reads a file of a repository.", ConnectionsMarked = true)]
	Task<GitLabGetFileResultV1> GetFileV1Async(GitLabGetFileRequestV1 request, StepRunContext? context = null, CancellationToken cancellationToken = default);

	/// <summary>Creates or replaces a file of a repository with a commit.</summary>
	/// <param name="request">The input of the step.</param>
	/// <param name="context">The context of the step run, whose step name the connection is checked against, or <see langword="null"/>.</param>
	/// <param name="cancellationToken">A <see cref="CancellationToken"/> that cancels the step.</param>
	/// <returns>A <see cref="Task{TResult}"/> that returns the file and the commit.</returns>
	/// <exception cref="StepFailureException">The connection cannot be used, or GitLab refuses the request or does not answer it.</exception>
	[Step(Name = "GitLab/CommitFile", Version = "V1", Label = "Commit a GitLab file",
		Description = "Creates or replaces a file of a repository with a commit.", ConnectionsMarked = true)]
	Task<GitLabCommitFileResultV1> CommitFileV1Async(GitLabCommitFileRequestV1 request, StepRunContext? context = null, CancellationToken cancellationToken = default);

	/// <summary>Starts a pipeline.</summary>
	/// <param name="request">The input of the step.</param>
	/// <param name="context">The context of the step run, whose step name the connection is checked against, or <see langword="null"/>.</param>
	/// <param name="cancellationToken">A <see cref="CancellationToken"/> that cancels the step.</param>
	/// <returns>A <see cref="Task{TResult}"/> that returns the pipeline.</returns>
	/// <exception cref="StepFailureException">The connection cannot be used, or GitLab refuses the request or does not answer it.</exception>
	[Step(Name = "GitLab/RunPipeline", Version = "V1", Label = "Run a GitLab pipeline",
		Description = "Starts a pipeline on a branch or a tag.", ConnectionsMarked = true)]
	Task<GitLabRunPipelineResultV1> RunPipelineV1Async(GitLabRunPipelineRequestV1 request, StepRunContext? context = null, CancellationToken cancellationToken = default);

	/// <summary>Reads the status of a pipeline.</summary>
	/// <param name="request">The input of the step.</param>
	/// <param name="context">The context of the step run, whose step name the connection is checked against, or <see langword="null"/>.</param>
	/// <param name="cancellationToken">A <see cref="CancellationToken"/> that cancels the step.</param>
	/// <returns>A <see cref="Task{TResult}"/> that returns the pipeline.</returns>
	/// <exception cref="StepFailureException">The connection cannot be used, or GitLab refuses the request or does not answer it.</exception>
	/// <remarks>The step reads once. A workflow that waits for the pipeline reads again after a timer.</remarks>
	[Step(Name = "GitLab/GetPipeline", Version = "V1", Label = "Get a GitLab pipeline",
		Description = "Reads the status of a pipeline.", ConnectionsMarked = true)]
	Task<GitLabGetPipelineResultV1> GetPipelineV1Async(GitLabGetPipelineRequestV1 request, StepRunContext? context = null, CancellationToken cancellationToken = default);
}
