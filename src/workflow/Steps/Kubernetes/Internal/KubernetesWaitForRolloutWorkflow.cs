// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using GoldBull.Workflow.Attributes;

namespace GoldBull.Workflow.Steps.Kubernetes.Internal;

/// <summary>Waits on durable timers until a rollout is complete or has failed.</summary>
[SuppressMessage("Performance", "CA1812:Avoid uninstantiated internal classes", Justification = "The workflow dispatcher creates it.")]
[Workflow(Name = "Kubernetes/WaitForRollout", Version = "V1", Label = "Wait for a rollout", Description = "Waits on durable timers until a rollout is complete or has failed.", ConnectionsMarked = true)]
internal sealed class KubernetesWaitForRolloutWorkflow : WorkflowBase<KubernetesWaitForRolloutInput, KubernetesRolloutResult>
{
	/// <inheritdoc />
	protected override async Task<KubernetesRolloutResult> ExecuteAsync(WorkflowRunContext context, KubernetesWaitForRolloutInput input)
	{
		if (input.Kind is not ("Deployment" or "StatefulSet" or "DaemonSet"))
		{
			throw new ArgumentException("A rollout is one of a Deployment, a StatefulSet or a DaemonSet.", nameof(input));
		}

		IKubernetesSteps steps = context.CreateClient<IKubernetesSteps>(KubernetesPolling.Reads());
		KubernetesObjectRequestV1 read = new()
		{
			Cluster = input.Cluster,
			ApiVersion = "apps/v1",
			Kind = input.Kind,
			Namespace = input.Namespace,
			Name = input.Name,
		};
		KubernetesStatusResultV1 state = await context.PollUntilAsync(
			$"the rollout of the {input.Kind} {input.Namespace}/{input.Name}",
			() => steps.GetStatusV1Async(read),
			static status => !status.Found || status.State != KubernetesStatus.IN_PROGRESS,
			KubernetesPolling.Options(input.Interval, input.Timeout, TimeSpan.FromMinutes(10))).ConfigureAwait(true);

		return new KubernetesRolloutResult
		{
			State = state.Found ? state.State : KubernetesStatus.FAILED,
			Reason = state.Found ? state.Reason : "The workload is not there.",
		};
	}
}
