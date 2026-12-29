// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Workflow.Steps.AzureDevOps.Internal;

/// <summary>The pipeline steps.</summary>
internal sealed partial class AzureDevOpsSteps
{
	private const string RUN_PIPELINE_STEP = "AzureDevOps/RunPipeline";

	private const string GET_PIPELINE_RUN_STEP = "AzureDevOps/GetPipelineRun";

	/// <inheritdoc />
	public Task<AzureDevOpsRunPipelineResultV1> RunPipelineV1Async(
		AzureDevOpsRunPipelineRequestV1 request, StepRunContext? context = null, CancellationToken cancellationToken = default)
	{
		ArgumentNullException.ThrowIfNull(request);
		AzureDevOpsCall call = new(RUN_PIPELINE_STEP, request.Connection, context?.StepName);
		return RunAsync(call, "step.azuredevops_run_pipeline", () => StartRunAsync(request, call, cancellationToken), cancellationToken);
	}

	/// <inheritdoc />
	public Task<AzureDevOpsGetPipelineRunResultV1> GetPipelineRunV1Async(
		AzureDevOpsGetPipelineRunRequestV1 request, StepRunContext? context = null, CancellationToken cancellationToken = default)
	{
		ArgumentNullException.ThrowIfNull(request);
		AzureDevOpsCall call = new(GET_PIPELINE_RUN_STEP, request.Connection, context?.StepName);
		return RunAsync(call, "step.azuredevops_get_pipeline_run", () => ReadRunAsync(request, call, cancellationToken), cancellationToken);
	}

	private static string Runs(string project, long pipelineId)
	{
		ArgumentOutOfRangeException.ThrowIfNegativeOrZero(pipelineId);
		return string.Create(CultureInfo.InvariantCulture, $"{AzureDevOpsPaths.Segment(project)}/_apis/pipelines/{pipelineId}/runs");
	}

	// The id, address, state and result that every result of a run holds
	private static (long Id, string Url, string State, string? Result) Named(AzureDevOpsReply<AzureDevOpsRunReply> run, AzureDevOpsCall call)
		=> run.Body is { Id: > 0, Links.Web.Href: { } address }
			&& run.Text(address, AzureDevOpsLimits.MAX_URL_LENGTH) is { } url
			&& run.Text(run.Body.State) is { } state
				? (run.Body.Id, url, state, run.Text(run.Body.Result))
				: throw AzureDevOpsClient.NoResult(call);

	private static Dictionary<string, AzureDevOpsRunVariable> Variables(IReadOnlyDictionary<string, string> variables)
		=> variables.ToDictionary(
			static variable => string.IsNullOrWhiteSpace(variable.Key)
				? throw new ArgumentException("A variable has a name.", nameof(variables))
				: variable.Key,
			static variable => new AzureDevOpsRunVariable(variable.Value),
			StringComparer.Ordinal);

	private async Task<AzureDevOpsRunPipelineResultV1> StartRunAsync(
		AzureDevOpsRunPipelineRequestV1 request, AzureDevOpsCall call, CancellationToken cancellationToken)
	{
		string runs = Runs(request.Project, request.PipelineId);
		AzureDevOpsRunResources? resources = request.Branch is { Length: > 0 } branch
			? new(new(new(AzureDevOpsRefs.Full(branch))))
			: null;
		AzureDevOpsNewRun run = new(
			resources, request.TemplateParameters, request.Variables is null ? null : Variables(request.Variables));

		AzureDevOpsReply<AzureDevOpsRunReply?> started = await Client.SendAsync(
			call, HttpMethod.Post, runs, run, AzureDevOpsJsonContext.Default.AzureDevOpsNewRun,
			AzureDevOpsJsonContext.Default.AzureDevOpsRunReply, cancellationToken).ConfigureAwait(false);
		(long id, string url, string state, string? result) = Named(
			new AzureDevOpsReply<AzureDevOpsRunReply>(started.Body ?? throw AzureDevOpsClient.NoResult(call), started.Redaction), call);

		return new AzureDevOpsRunPipelineResultV1(request.PipelineId, id, url, state, result);
	}

	private async Task<AzureDevOpsGetPipelineRunResultV1> ReadRunAsync(
		AzureDevOpsGetPipelineRunRequestV1 request, AzureDevOpsCall call, CancellationToken cancellationToken)
	{
		ArgumentOutOfRangeException.ThrowIfNegativeOrZero(request.RunId, nameof(request));
		string path = string.Create(CultureInfo.InvariantCulture, $"{Runs(request.Project, request.PipelineId)}/{request.RunId}");

		AzureDevOpsReply<AzureDevOpsRunReply> run = await Client.GetAsync(
			call, path, AzureDevOpsJsonContext.Default.AzureDevOpsRunReply, cancellationToken).ConfigureAwait(false);
		(long id, string url, string state, string? result) = Named(run, call);

		return new AzureDevOpsGetPipelineRunResultV1(request.PipelineId, id, url, state, result);
	}
}
