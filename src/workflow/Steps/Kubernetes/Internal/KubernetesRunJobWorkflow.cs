// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using GoldBull.Workflow.Attributes;

namespace GoldBull.Workflow.Steps.Kubernetes.Internal;

/// <summary>Creates a job and waits on durable timers until it has ended.</summary>
[SuppressMessage("Performance", "CA1812:Avoid uninstantiated internal classes", Justification = "The workflow dispatcher creates it.")]
[Workflow(Name = "Kubernetes/RunJob", Version = "V1", Label = "Run a Kubernetes job", Description = "Creates a job and waits on durable timers until it has ended.", ConnectionsMarked = true)]
internal sealed class KubernetesRunJobWorkflow : WorkflowBase<KubernetesRunJobInput, KubernetesRunJobResult>
{
	/// <inheritdoc />
	protected override async Task<KubernetesRunJobResult> ExecuteAsync(WorkflowRunContext context, KubernetesRunJobInput input)
	{
		// One attempt: a job is the work of the author, and a second one is not always safe
		IKubernetesSteps once = context.CreateClient<IKubernetesSteps>(new StepCallOptions { Retry = new StepRetryPolicy(TimeSpan.FromSeconds(1), maxAttempts: 1) });
		IKubernetesSteps steps = context.CreateClient<IKubernetesSteps>(KubernetesPolling.Reads());

		KubernetesCreateJobResultV1 job = await once.CreateJobV1Async(new KubernetesCreateJobRequestV1
		{
			Cluster = input.Cluster,
			Namespace = input.Namespace,
			Manifest = input.Manifest,
			Key = string.IsNullOrWhiteSpace(input.Key) ? context.Instance.InstanceId : input.Key,
		}).ConfigureAwait(true);

		KubernetesObjectRequestV1 read = new()
		{
			Cluster = input.Cluster,
			ApiVersion = "batch/v1",
			Kind = "Job",
			Namespace = input.Namespace,
			Name = job.Name,
		};
		KubernetesStatusResultV1 state = await context.PollUntilAsync(
			$"the Kubernetes job {input.Namespace}/{job.Name}",
			() => steps.GetStatusV1Async(read),
			static status => !status.Found || status.State != KubernetesStatus.IN_PROGRESS,
			KubernetesPolling.Options(input.Interval, input.Timeout, TimeSpan.FromHours(1))).ConfigureAwait(true);

		KubernetesLogsResultV1? logs = null;
		if (input.IncludeLogs && state.Found)
		{
			logs = await steps.GetLogsV1Async(new KubernetesGetLogsRequestV1
			{
				Cluster = input.Cluster,
				Kind = "Job",
				Namespace = input.Namespace,
				Name = job.Name,
			}).ConfigureAwait(true);
		}

		return new KubernetesRunJobResult
		{
			Name = job.Name,
			State = state.Found ? state.State : KubernetesStatus.FAILED,
			Reason = state.Found ? state.Reason : "The job is gone.",
			Logs = logs?.Logs,
			Truncated = logs?.Truncated ?? false,
		};
	}
}
