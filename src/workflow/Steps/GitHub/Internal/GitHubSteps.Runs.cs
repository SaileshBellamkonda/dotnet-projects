// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Workflow.Steps.GitHub.Internal;

/// <summary>The workflow run steps.</summary>
internal sealed partial class GitHubSteps
{
	private const string DISPATCH_WORKFLOW_STEP = "GitHub/DispatchWorkflow";

	private const string GET_WORKFLOW_RUN_STEP = "GitHub/GetWorkflowRun";

	/// <inheritdoc />
	public Task<GitHubDispatchWorkflowResultV1> DispatchWorkflowV1Async(
		GitHubDispatchWorkflowRequestV1 request, StepRunContext? context = null, CancellationToken cancellationToken = default)
	{
		ArgumentNullException.ThrowIfNull(request);
		GitHubCall call = new(DISPATCH_WORKFLOW_STEP, request.Connection, context?.StepName);
		return RunAsync(call, "step.github_dispatch_workflow", () => DispatchAsync(request, call, cancellationToken), cancellationToken);
	}

	/// <inheritdoc />
	public Task<GitHubGetWorkflowRunResultV1> GetWorkflowRunV1Async(
		GitHubGetWorkflowRunRequestV1 request, StepRunContext? context = null, CancellationToken cancellationToken = default)
	{
		ArgumentNullException.ThrowIfNull(request);
		GitHubCall call = new(GET_WORKFLOW_RUN_STEP, request.Connection, context?.StepName);
		return RunAsync(call, "step.github_get_workflow_run", () => ReadRunAsync(request, call, cancellationToken), cancellationToken);
	}

	private async Task<GitHubDispatchWorkflowResultV1> DispatchAsync(
		GitHubDispatchWorkflowRequestV1 request, GitHubCall call, CancellationToken cancellationToken)
	{
		ArgumentException.ThrowIfNullOrWhiteSpace(request.Workflow);
		ArgumentException.ThrowIfNullOrWhiteSpace(request.Ref);
		string path = $"{GitHubPaths.Repository(request.Owner, request.Repository)}"
			+ $"/actions/workflows/{Uri.EscapeDataString(request.Workflow)}/dispatches";

		GitHubReply<GitHubDispatchReply?> started = await Client.SendAsync(
			call, HttpMethod.Post, path, new GitHubNewDispatch(request.Ref, request.Inputs, ReturnRunDetails: true),
			GitHubJsonContext.Default.GitHubNewDispatch, GitHubJsonContext.Default.GitHubDispatchReply, cancellationToken).ConfigureAwait(false);
		return new GitHubDispatchWorkflowResultV1(
			started.Body?.WorkflowRunId, started.Text(started.Body?.HtmlUrl, GitHubLimits.MAX_URL_LENGTH));
	}

	private async Task<GitHubGetWorkflowRunResultV1> ReadRunAsync(
		GitHubGetWorkflowRunRequestV1 request, GitHubCall call, CancellationToken cancellationToken)
	{
		ArgumentOutOfRangeException.ThrowIfNegativeOrZero(request.RunId);
		string path = string.Create(
			CultureInfo.InvariantCulture, $"{GitHubPaths.Repository(request.Owner, request.Repository)}/actions/runs/{request.RunId}");

		GitHubReply<GitHubRunReply> run = await Client.GetAsync(
			call, path, GitHubJsonContext.Default.GitHubRunReply, cancellationToken).ConfigureAwait(false);
		return run.Body.Id > 0
			&& run.Text(run.Body.HtmlUrl, GitHubLimits.MAX_URL_LENGTH) is { } url
			&& run.Text(run.Body.Status) is { } status
				? new GitHubGetWorkflowRunResultV1(run.Body.Id, url, status, run.Text(run.Body.Conclusion))
				: throw GitHubClient.NoResult(call);
	}
}
