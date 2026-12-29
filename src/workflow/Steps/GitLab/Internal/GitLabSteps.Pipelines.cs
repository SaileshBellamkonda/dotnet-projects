// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Workflow.Steps.GitLab.Internal;

/// <summary>The pipeline steps.</summary>
internal sealed partial class GitLabSteps
{
	private const string RUN_PIPELINE_STEP = "GitLab/RunPipeline";

	private const string GET_PIPELINE_STEP = "GitLab/GetPipeline";

	/// <inheritdoc />
	public Task<GitLabRunPipelineResultV1> RunPipelineV1Async(
		GitLabRunPipelineRequestV1 request, StepRunContext? context = null, CancellationToken cancellationToken = default)
	{
		ArgumentNullException.ThrowIfNull(request);
		GitLabCall call = new(RUN_PIPELINE_STEP, request.Connection, context?.StepName);
		return RunAsync(call, "step.gitlab_run_pipeline", () => StartPipelineAsync(request, call, cancellationToken), cancellationToken);
	}

	/// <inheritdoc />
	public Task<GitLabGetPipelineResultV1> GetPipelineV1Async(
		GitLabGetPipelineRequestV1 request, StepRunContext? context = null, CancellationToken cancellationToken = default)
	{
		ArgumentNullException.ThrowIfNull(request);
		GitLabCall call = new(GET_PIPELINE_STEP, request.Connection, context?.StepName);
		return RunAsync(call, "step.gitlab_get_pipeline", () => ReadPipelineAsync(request, call, cancellationToken), cancellationToken);
	}

	// The id, address and status that every result of a pipeline holds
	private static (long Id, string Url, string Status) Named(GitLabReply<GitLabPipelineReply> pipeline, GitLabCall call)
		=> pipeline.Body.Id > 0
			&& pipeline.Text(pipeline.Body.WebUrl, GitLabLimits.MAX_URL_LENGTH) is { } url
			&& pipeline.Text(pipeline.Body.Status) is { } status
				? (pipeline.Body.Id, url, status)
				: throw GitLabClient.NoResult(call);

	private async Task<GitLabRunPipelineResultV1> StartPipelineAsync(
		GitLabRunPipelineRequestV1 request, GitLabCall call, CancellationToken cancellationToken)
	{
		ArgumentException.ThrowIfNullOrWhiteSpace(request.Ref);
		string path = GitLabPaths.Project(request.Project) + "/pipeline";
		IReadOnlyList<GitLabVariable>? variables = request.Variables is { Count: > 0 } given
			? [.. given.Select(static variable => new GitLabVariable(variable.Key, variable.Value))]
			: null;

		GitLabReply<GitLabPipelineReply?> started = await Client.SendAsync(
			call, HttpMethod.Post, path, new GitLabNewPipeline(request.Ref, variables), GitLabJsonContext.Default.GitLabNewPipeline,
			GitLabJsonContext.Default.GitLabPipelineReply, cancellationToken).ConfigureAwait(false);
		(long id, string url, string status) = Named(
			new GitLabReply<GitLabPipelineReply>(started.Body ?? throw GitLabClient.NoResult(call), started.Redaction), call);
		return new GitLabRunPipelineResultV1(id, url, status);
	}

	private async Task<GitLabGetPipelineResultV1> ReadPipelineAsync(
		GitLabGetPipelineRequestV1 request, GitLabCall call, CancellationToken cancellationToken)
	{
		ArgumentOutOfRangeException.ThrowIfNegativeOrZero(request.PipelineId);
		string path = string.Create(
			CultureInfo.InvariantCulture, $"{GitLabPaths.Project(request.Project)}/pipelines/{request.PipelineId}");

		GitLabReply<GitLabPipelineReply> pipeline = await Client.GetAsync(
			call, path, GitLabJsonContext.Default.GitLabPipelineReply, cancellationToken).ConfigureAwait(false);
		(long id, string url, string status) = Named(pipeline, call);
		return new GitLabGetPipelineResultV1(id, url, status);
	}
}
