// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Globalization;

using GoldBull.Workflow.Attributes;

namespace GoldBull.Workflow.Steps.Ansible.Internal;

/// <summary>Launches a template once and waits on durable timers until its job has ended.</summary>
[SuppressMessage("Performance", "CA1812:Avoid uninstantiated internal classes", Justification = "The workflow dispatcher creates it.")]
[Workflow(Name = "Ansible/RunJob", Version = "V1", Label = "Run an Ansible job", Description = "Launches a template and waits on durable timers for its job.", ConnectionsMarked = true)]
internal sealed class AnsibleRunJobWorkflow : WorkflowBase<AnsibleRunJobInput, AnsibleRunJobResult>
{
	/// <inheritdoc />
	protected override async Task<AnsibleRunJobResult> ExecuteAsync(WorkflowRunContext context, AnsibleRunJobInput input)
	{
		// One attempt: a launch whose answer is lost has to stay one launch
		IAnsibleSteps once = context.CreateClient<IAnsibleSteps>(new StepCallOptions { Retry = new StepRetryPolicy(TimeSpan.FromSeconds(1), maxAttempts: 1) });
		IAnsibleSteps steps = context.CreateClient<IAnsibleSteps>(new StepCallOptions
		{
			Retry = new StepRetryPolicy(TimeSpan.FromSeconds(5), maxAttempts: 4) { BackoffCoefficient = 2 },
		});

		AnsibleLaunchRequestV1 request = new()
		{
			Connection = input.Connection,
			TemplateId = input.TemplateId,
			Limit = input.Limit,
			ExtraVariables = input.ExtraVariables,
		};
		AnsibleLaunchResultV1 launched = input.IsWorkflowTemplate
			? await once.LaunchWorkflowJobV1Async(request).ConfigureAwait(true)
			: await once.LaunchJobV1Async(request).ConfigureAwait(true);

		AnsibleJobRequestV1 job = new() { Connection = input.Connection, JobId = launched.JobId, IsWorkflowJob = input.IsWorkflowTemplate };
		AnsibleJobResultV1 state = await context.PollUntilAsync(
			string.Create(CultureInfo.InvariantCulture, $"the Ansible {(input.IsWorkflowTemplate ? "workflow job" : "job")} {launched.JobId}"),
			() => steps.GetJobV1Async(job),
			static read => read.Finished,
			Options(input)).ConfigureAwait(true);

		if (state.Status != "successful")
		{
			throw new InvalidOperationException(string.Create(CultureInfo.InvariantCulture, $"The Ansible job {launched.JobId} ended as {state.Status}."));
		}

		// A workflow job has no output of its own
		AnsibleOutputResultV1? output = input.IncludeOutput && !input.IsWorkflowTemplate
			? await steps.GetJobOutputV1Async(new AnsibleOutputRequestV1 { Connection = input.Connection, JobId = launched.JobId }).ConfigureAwait(true)
			: null;
		return new AnsibleRunJobResult { JobId = launched.JobId, Status = state.Status, Output = output?.Output, Truncated = output?.Truncated ?? false, OutputTooLarge = output?.OutputTooLarge ?? false };
	}

	// Each read is a call to the controller and an entry in the history, so what a caller may ask for is bounded
	private static PollOptions Options(AnsibleRunJobInput input)
	{
		TimeSpan interval = input.Interval ?? TimeSpan.FromSeconds(10);
		interval = interval < TimeSpan.FromSeconds(1) ? TimeSpan.FromSeconds(1) : interval;
		TimeSpan cap = TimeSpan.FromMinutes(1);
		return new PollOptions
		{
			Interval = interval,
			MaxInterval = cap < interval ? interval : cap,
			Backoff = 1.5,
			Timeout = input.Timeout ?? TimeSpan.FromHours(1),
			MaxAttempts = 1000,
		};
	}
}
