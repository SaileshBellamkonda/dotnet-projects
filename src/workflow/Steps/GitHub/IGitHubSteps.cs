// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Workflow.Steps.GitHub;

/// <summary>Workflow steps that work with GitHub through named connections of type <c>github</c>.</summary>
/// <remarks>
/// A write is sent again only when GitHub refuses it for its rate. A refusal that the step cannot wait out fails the step with the delay in
/// <see cref="WorkflowFailureProperties.RETRY_AFTER_SECONDS"/>.
/// </remarks>
public interface IGitHubSteps
{
	/// <summary>Creates an issue.</summary>
	/// <param name="request">The input of the step.</param>
	/// <param name="context">The context of the step run, whose step name the connection is checked against, or <see langword="null"/>.</param>
	/// <param name="cancellationToken">A <see cref="CancellationToken"/> that cancels the step.</param>
	/// <returns>A <see cref="Task{TResult}"/> that returns the issue.</returns>
	/// <exception cref="StepFailureException">The connection cannot be used, or GitHub refuses the request or does not answer it.</exception>
	[Step(Name = "GitHub/CreateIssue", Version = "V1", Label = "Create a GitHub issue",
		Description = "Creates an issue in a repository.", ConnectionsMarked = true)]
	Task<GitHubCreateIssueResultV1> CreateIssueV1Async(GitHubCreateIssueRequestV1 request, StepRunContext? context = null, CancellationToken cancellationToken = default);

	/// <summary>Reads an issue.</summary>
	/// <param name="request">The input of the step.</param>
	/// <param name="context">The context of the step run, whose step name the connection is checked against, or <see langword="null"/>.</param>
	/// <param name="cancellationToken">A <see cref="CancellationToken"/> that cancels the step.</param>
	/// <returns>A <see cref="Task{TResult}"/> that returns the issue.</returns>
	/// <exception cref="StepFailureException">The connection cannot be used, or GitHub refuses the request or does not answer it.</exception>
	[Step(Name = "GitHub/GetIssue", Version = "V1", Label = "Get a GitHub issue",
		Description = "Reads an issue of a repository.", ConnectionsMarked = true)]
	Task<GitHubGetIssueResultV1> GetIssueV1Async(GitHubGetIssueRequestV1 request, StepRunContext? context = null, CancellationToken cancellationToken = default);

	/// <summary>Changes the title, the state or the labels of an issue.</summary>
	/// <param name="request">The input of the step.</param>
	/// <param name="context">The context of the step run, whose step name the connection is checked against, or <see langword="null"/>.</param>
	/// <param name="cancellationToken">A <see cref="CancellationToken"/> that cancels the step.</param>
	/// <returns>A <see cref="Task{TResult}"/> that returns the issue.</returns>
	/// <exception cref="StepFailureException">The connection cannot be used, or GitHub refuses the request or does not answer it.</exception>
	[Step(Name = "GitHub/UpdateIssue", Version = "V1", Label = "Update a GitHub issue",
		Description = "Changes the title, the state or the labels of an issue.", ConnectionsMarked = true)]
	Task<GitHubUpdateIssueResultV1> UpdateIssueV1Async(GitHubUpdateIssueRequestV1 request, StepRunContext? context = null, CancellationToken cancellationToken = default);

	/// <summary>Adds a comment to an issue or a pull request.</summary>
	/// <param name="request">The input of the step.</param>
	/// <param name="context">The context of the step run, whose step name the connection is checked against, or <see langword="null"/>.</param>
	/// <param name="cancellationToken">A <see cref="CancellationToken"/> that cancels the step.</param>
	/// <returns>A <see cref="Task{TResult}"/> that returns the comment.</returns>
	/// <exception cref="StepFailureException">The connection cannot be used, or GitHub refuses the request or does not answer it.</exception>
	[Step(Name = "GitHub/AddComment", Version = "V1", Label = "Comment on a GitHub issue",
		Description = "Adds a comment to an issue or a pull request.", ConnectionsMarked = true)]
	Task<GitHubAddCommentResultV1> AddCommentV1Async(GitHubAddCommentRequestV1 request, StepRunContext? context = null, CancellationToken cancellationToken = default);

	/// <summary>Opens a pull request.</summary>
	/// <param name="request">The input of the step.</param>
	/// <param name="context">The context of the step run, whose step name the connection is checked against, or <see langword="null"/>.</param>
	/// <param name="cancellationToken">A <see cref="CancellationToken"/> that cancels the step.</param>
	/// <returns>A <see cref="Task{TResult}"/> that returns the pull request.</returns>
	/// <exception cref="StepFailureException">The connection cannot be used, or GitHub refuses the request or does not answer it.</exception>
	[Step(Name = "GitHub/CreatePullRequest", Version = "V1", Label = "Create a GitHub pull request",
		Description = "Opens a pull request from one branch into another.", ConnectionsMarked = true)]
	Task<GitHubCreatePullRequestResultV1> CreatePullRequestV1Async(GitHubCreatePullRequestRequestV1 request, StepRunContext? context = null, CancellationToken cancellationToken = default);

	/// <summary>Reads a pull request.</summary>
	/// <param name="request">The input of the step.</param>
	/// <param name="context">The context of the step run, whose step name the connection is checked against, or <see langword="null"/>.</param>
	/// <param name="cancellationToken">A <see cref="CancellationToken"/> that cancels the step.</param>
	/// <returns>A <see cref="Task{TResult}"/> that returns the pull request.</returns>
	/// <exception cref="StepFailureException">The connection cannot be used, or GitHub refuses the request or does not answer it.</exception>
	[Step(Name = "GitHub/GetPullRequest", Version = "V1", Label = "Get a GitHub pull request",
		Description = "Reads a pull request of a repository.", ConnectionsMarked = true)]
	Task<GitHubGetPullRequestResultV1> GetPullRequestV1Async(GitHubGetPullRequestRequestV1 request, StepRunContext? context = null, CancellationToken cancellationToken = default);

	/// <summary>Reads a file of a repository.</summary>
	/// <param name="request">The input of the step.</param>
	/// <param name="context">The context of the step run, whose step name the connection is checked against, or <see langword="null"/>.</param>
	/// <param name="cancellationToken">A <see cref="CancellationToken"/> that cancels the step.</param>
	/// <returns>A <see cref="Task{TResult}"/> that returns the file.</returns>
	/// <exception cref="StepFailureException">The connection cannot be used, or GitHub refuses the request or does not answer it.</exception>
	[Step(Name = "GitHub/GetFile", Version = "V1", Label = "Get a GitHub file",
		Description = "Reads a file of a repository.", ConnectionsMarked = true)]
	Task<GitHubGetFileResultV1> GetFileV1Async(GitHubGetFileRequestV1 request, StepRunContext? context = null, CancellationToken cancellationToken = default);

	/// <summary>Creates or replaces a file of a repository with a commit.</summary>
	/// <param name="request">The input of the step.</param>
	/// <param name="context">The context of the step run, whose step name the connection is checked against, or <see langword="null"/>.</param>
	/// <param name="cancellationToken">A <see cref="CancellationToken"/> that cancels the step.</param>
	/// <returns>A <see cref="Task{TResult}"/> that returns the file and the commit.</returns>
	/// <exception cref="StepFailureException">The connection cannot be used, or GitHub refuses the request or does not answer it.</exception>
	[Step(Name = "GitHub/PutFile", Version = "V1", Label = "Write a GitHub file",
		Description = "Creates or replaces a file of a repository with a commit.", ConnectionsMarked = true)]
	Task<GitHubPutFileResultV1> PutFileV1Async(GitHubPutFileRequestV1 request, StepRunContext? context = null, CancellationToken cancellationToken = default);

	/// <summary>Starts a workflow of GitHub Actions.</summary>
	/// <param name="request">The input of the step.</param>
	/// <param name="context">The context of the step run, whose step name the connection is checked against, or <see langword="null"/>.</param>
	/// <param name="cancellationToken">A <see cref="CancellationToken"/> that cancels the step.</param>
	/// <returns>A <see cref="Task{TResult}"/> that returns the run that was started, as far as GitHub names it.</returns>
	/// <exception cref="StepFailureException">The connection cannot be used, or GitHub refuses the request or does not answer it.</exception>
	[Step(Name = "GitHub/DispatchWorkflow", Version = "V1", Label = "Run a GitHub workflow",
		Description = "Starts a GitHub Actions workflow on a branch or a tag.", ConnectionsMarked = true)]
	Task<GitHubDispatchWorkflowResultV1> DispatchWorkflowV1Async(GitHubDispatchWorkflowRequestV1 request, StepRunContext? context = null, CancellationToken cancellationToken = default);

	/// <summary>Reads the state of a workflow run of GitHub Actions.</summary>
	/// <param name="request">The input of the step.</param>
	/// <param name="context">The context of the step run, whose step name the connection is checked against, or <see langword="null"/>.</param>
	/// <param name="cancellationToken">A <see cref="CancellationToken"/> that cancels the step.</param>
	/// <returns>A <see cref="Task{TResult}"/> that returns the run.</returns>
	/// <exception cref="StepFailureException">The connection cannot be used, or GitHub refuses the request or does not answer it.</exception>
	/// <remarks>The step reads once. A workflow that waits for the run reads again after a timer.</remarks>
	[Step(Name = "GitHub/GetWorkflowRun", Version = "V1", Label = "Get a GitHub workflow run",
		Description = "Reads the status of a GitHub Actions workflow run.", ConnectionsMarked = true)]
	Task<GitHubGetWorkflowRunResultV1> GetWorkflowRunV1Async(GitHubGetWorkflowRunRequestV1 request, StepRunContext? context = null, CancellationToken cancellationToken = default);
}
