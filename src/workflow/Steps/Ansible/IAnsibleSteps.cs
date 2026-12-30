// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using GoldBull.Workflow.Attributes;

namespace GoldBull.Workflow.Steps.Ansible;

/// <summary>Workflow steps for an Ansible automation controller or AWX, within the limits of <see cref="AnsibleStepOptions"/>.</summary>
public interface IAnsibleSteps
{
	/// <summary>Launches an allowed job template. A repeat launches again.</summary>
	/// <param name="request">What to act on.</param>
	/// <param name="context">The context of the running step.</param>
	/// <param name="cancellationToken">A token that cancels the requests.</param>
	/// <returns>The result.</returns>
	/// <exception cref="StepFailureException">The options or the connection refuse the call, or the controller did.</exception>
	[Step(Name = "Ansible/LaunchJob", Version = "V1", Label = "Launch a job", Description = "Launches an allowed job template. A repeat launches again.", ConnectionsMarked = true)]
	Task<AnsibleLaunchResultV1> LaunchJobV1Async(AnsibleLaunchRequestV1 request, StepRunContext? context = null, CancellationToken cancellationToken = default);

	/// <summary>Launches an allowed workflow job template. A repeat launches again.</summary>
	/// <param name="request">What to act on.</param>
	/// <param name="context">The context of the running step.</param>
	/// <param name="cancellationToken">A token that cancels the requests.</param>
	/// <returns>The result.</returns>
	/// <exception cref="StepFailureException">The options or the connection refuse the call, or the controller did.</exception>
	[Step(Name = "Ansible/LaunchWorkflowJob", Version = "V1", Label = "Launch a workflow job", Description = "Launches an allowed workflow job template. A repeat launches again.", ConnectionsMarked = true)]
	Task<AnsibleLaunchResultV1> LaunchWorkflowJobV1Async(AnsibleLaunchRequestV1 request, StepRunContext? context = null, CancellationToken cancellationToken = default);

	/// <summary>Reads the state of a job of an allowed template.</summary>
	/// <param name="request">What to act on.</param>
	/// <param name="context">The context of the running step.</param>
	/// <param name="cancellationToken">A token that cancels the requests.</param>
	/// <returns>The result.</returns>
	/// <exception cref="StepFailureException">The options or the connection refuse the call, or the controller did.</exception>
	[Step(Name = "Ansible/GetJob", Version = "V1", Label = "Get a job", Description = "Reads the state of a job of an allowed template.", ConnectionsMarked = true)]
	Task<AnsibleJobResultV1> GetJobV1Async(AnsibleJobRequestV1 request, StepRunContext? context = null, CancellationToken cancellationToken = default);

	/// <summary>Cancels a job of an allowed template; one that has ended counts as done.</summary>
	/// <param name="request">What to act on.</param>
	/// <param name="context">The context of the running step.</param>
	/// <param name="cancellationToken">A token that cancels the requests.</param>
	/// <returns>The result.</returns>
	/// <exception cref="StepFailureException">The options or the connection refuse the call, or the controller did.</exception>
	[Step(Name = "Ansible/CancelJob", Version = "V1", Label = "Cancel a job", Description = "Cancels a job of an allowed template; one that has ended counts as done.", ConnectionsMarked = true)]
	Task<AnsibleCancelResultV1> CancelJobV1Async(AnsibleJobRequestV1 request, StepRunContext? context = null, CancellationToken cancellationToken = default);

	/// <summary>Reads the end of the output of a job of an allowed template.</summary>
	/// <param name="request">What to act on.</param>
	/// <param name="context">The context of the running step.</param>
	/// <param name="cancellationToken">A token that cancels the requests.</param>
	/// <returns>The result.</returns>
	/// <exception cref="StepFailureException">The options or the connection refuse the call, or the controller did.</exception>
	[Step(Name = "Ansible/GetJobOutput", Version = "V1", Label = "Get the output of a job", Description = "Reads the end of the output of a job of an allowed template.", ConnectionsMarked = true)]
	Task<AnsibleOutputResultV1> GetJobOutputV1Async(AnsibleOutputRequestV1 request, StepRunContext? context = null, CancellationToken cancellationToken = default);
}
