// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using GoldBull.Workflow.Attributes;

namespace GoldBull.Workflow.Steps.Kubernetes;

/// <summary>Workflow steps for Kubernetes clusters, within the limits of <see cref="KubernetesStepOptions"/>.</summary>
public interface IKubernetesSteps
{
	/// <summary>Applies objects with server side apply, after the server and the guards have judged the result.</summary>
	/// <param name="request">What to act on.</param>
	/// <param name="context">The context of the running step.</param>
	/// <param name="cancellationToken">A token that cancels the requests.</param>
	/// <returns>The result.</returns>
	/// <exception cref="StepFailureException">The options or the connection refuse the call, or the cluster did.</exception>
	[Step(Name = "Kubernetes/Apply", Version = "V1", Label = "Apply objects", Description = "Applies objects with server side apply, after the server and the guards have judged the result.", ConnectionsMarked = true)]
	Task<KubernetesApplyResultV1> ApplyV1Async(KubernetesApplyRequestV1 request, StepRunContext? context = null, CancellationToken cancellationToken = default);

	/// <summary>Reads one object.</summary>
	/// <param name="request">What to act on.</param>
	/// <param name="context">The context of the running step.</param>
	/// <param name="cancellationToken">A token that cancels the requests.</param>
	/// <returns>The result.</returns>
	/// <exception cref="StepFailureException">The options or the connection refuse the call, or the cluster did.</exception>
	[Step(Name = "Kubernetes/Get", Version = "V1", Label = "Get an object", Description = "Reads one object.", ConnectionsMarked = true)]
	Task<KubernetesGetResultV1> GetV1Async(KubernetesGetRequestV1 request, StepRunContext? context = null, CancellationToken cancellationToken = default);

	/// <summary>Lists objects of a kind.</summary>
	/// <param name="request">What to act on.</param>
	/// <param name="context">The context of the running step.</param>
	/// <param name="cancellationToken">A token that cancels the requests.</param>
	/// <returns>The result.</returns>
	/// <exception cref="StepFailureException">The options or the connection refuse the call, or the cluster did.</exception>
	[Step(Name = "Kubernetes/List", Version = "V1", Label = "List objects", Description = "Lists objects of a kind.", ConnectionsMarked = true)]
	Task<KubernetesListResultV1> ListV1Async(KubernetesListRequestV1 request, StepRunContext? context = null, CancellationToken cancellationToken = default);

	/// <summary>Reads whether an object is complete, failed or still in progress.</summary>
	/// <param name="request">What to act on.</param>
	/// <param name="context">The context of the running step.</param>
	/// <param name="cancellationToken">A token that cancels the requests.</param>
	/// <returns>The result.</returns>
	/// <exception cref="StepFailureException">The options or the connection refuse the call, or the cluster did.</exception>
	[Step(Name = "Kubernetes/GetStatus", Version = "V1", Label = "Get the status", Description = "Reads whether an object is complete, failed or still in progress.", ConnectionsMarked = true)]
	Task<KubernetesStatusResultV1> GetStatusV1Async(KubernetesObjectRequestV1 request, StepRunContext? context = null, CancellationToken cancellationToken = default);

	/// <summary>Deletes one object; one that is not there counts as done.</summary>
	/// <param name="request">What to act on.</param>
	/// <param name="context">The context of the running step.</param>
	/// <param name="cancellationToken">A token that cancels the requests.</param>
	/// <returns>The result.</returns>
	/// <exception cref="StepFailureException">The options or the connection refuse the call, or the cluster did.</exception>
	[Step(Name = "Kubernetes/Delete", Version = "V1", Label = "Delete an object", Description = "Deletes one object; one that is not there counts as done.", ConnectionsMarked = true)]
	Task<KubernetesDeleteResultV1> DeleteV1Async(KubernetesObjectRequestV1 request, StepRunContext? context = null, CancellationToken cancellationToken = default);

	/// <summary>Sets the replicas of a workload.</summary>
	/// <param name="request">What to act on.</param>
	/// <param name="context">The context of the running step.</param>
	/// <param name="cancellationToken">A token that cancels the requests.</param>
	/// <returns>The result.</returns>
	/// <exception cref="StepFailureException">The options or the connection refuse the call, or the cluster did.</exception>
	[Step(Name = "Kubernetes/Scale", Version = "V1", Label = "Scale a workload", Description = "Sets the replicas of a workload.", ConnectionsMarked = true)]
	Task<KubernetesScaleResultV1> ScaleV1Async(KubernetesScaleRequestV1 request, StepRunContext? context = null, CancellationToken cancellationToken = default);

	/// <summary>Restarts the pods of a workload.</summary>
	/// <param name="request">What to act on.</param>
	/// <param name="context">The context of the running step.</param>
	/// <param name="cancellationToken">A token that cancels the requests.</param>
	/// <returns>The result.</returns>
	/// <exception cref="StepFailureException">The options or the connection refuse the call, or the cluster did.</exception>
	[Step(Name = "Kubernetes/Restart", Version = "V1", Label = "Restart a workload", Description = "Restarts the pods of a workload.", ConnectionsMarked = true)]
	Task<KubernetesRestartResultV1> RestartV1Async(KubernetesRestartRequestV1 request, StepRunContext? context = null, CancellationToken cancellationToken = default);

	/// <summary>Creates a job, once per key.</summary>
	/// <param name="request">What to act on.</param>
	/// <param name="context">The context of the running step.</param>
	/// <param name="cancellationToken">A token that cancels the requests.</param>
	/// <returns>The result.</returns>
	/// <exception cref="StepFailureException">The options or the connection refuse the call, or the cluster did.</exception>
	[Step(Name = "Kubernetes/CreateJob", Version = "V1", Label = "Create a job", Description = "Creates a job, once per key.", ConnectionsMarked = true)]
	Task<KubernetesCreateJobResultV1> CreateJobV1Async(KubernetesCreateJobRequestV1 request, StepRunContext? context = null, CancellationToken cancellationToken = default);

	/// <summary>Reads the logs of a job or a pod.</summary>
	/// <param name="request">What to act on.</param>
	/// <param name="context">The context of the running step.</param>
	/// <param name="cancellationToken">A token that cancels the requests.</param>
	/// <returns>The result.</returns>
	/// <exception cref="StepFailureException">The options or the connection refuse the call, or the cluster did.</exception>
	[Step(Name = "Kubernetes/GetLogs", Version = "V1", Label = "Get logs", Description = "Reads the logs of a job or a pod.", ConnectionsMarked = true)]
	Task<KubernetesLogsResultV1> GetLogsV1Async(KubernetesGetLogsRequestV1 request, StepRunContext? context = null, CancellationToken cancellationToken = default);
}
