// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Integration.NetTiller.Workflow;

/// <summary>
/// Shorthands for the PortDown workflow on a <see cref="WorkflowIntegrationHost"/>: run it to the end, or start it and watch its history, so that a test can act on the device when the
/// workflow reaches a point of its own (a durable timer), without counting reads.
/// </summary>
internal static class PortDownOperations
{
	/// <summary>The longest a PortDown run may take: a platform whose driver pauses for seconds in every session, with a commit that is read back for a minute, needs minutes.</summary>
	public static readonly TimeSpan Deadline = TimeSpan.FromMinutes(5);

	/// <summary>Runs the PortDown workflow to the end.</summary>
	/// <param name="host">The host.</param>
	/// <param name="input">The input.</param>
	/// <param name="cancellationToken">A token that abandons the wait.</param>
	/// <returns>The finished run.</returns>
	public static async Task<WorkflowRun<PortDownResultV2>> RunPortDownAsync(this WorkflowIntegrationHost host, PortDownInputV2 input, CancellationToken cancellationToken)
	{
		WorkflowInstanceId instance = await host.StartPortDownAsync(input);
		return await host.WaitAsync<PortDownResultV2>(instance, Deadline, cancellationToken);
	}

	/// <summary>Starts the PortDown workflow without waiting for it.</summary>
	/// <param name="host">The host.</param>
	/// <param name="input">The input.</param>
	/// <returns>The instance.</returns>
	public static Task<WorkflowInstanceId> StartPortDownAsync(this WorkflowIntegrationHost host, PortDownInputV2 input) =>
		host.StartWorkflowAsync(NetTillerWorkflowConstants.WORKFLOW_PORT_DOWN_NAME, NetTillerWorkflowConstants.WORKFLOW_PORT_DOWN_VERSION, input);

	/// <summary>Waits for a started PortDown workflow to finish.</summary>
	/// <param name="host">The host.</param>
	/// <param name="instance">The instance.</param>
	/// <param name="cancellationToken">A token that abandons the wait.</param>
	/// <returns>The finished run.</returns>
	public static Task<WorkflowRun<PortDownResultV2>> WaitPortDownAsync(this WorkflowIntegrationHost host, WorkflowInstanceId instance, CancellationToken cancellationToken) =>
		host.WaitAsync<PortDownResultV2>(instance, Deadline, cancellationToken);

	/// <summary>
	/// Waits until the workflow itself (not a child push) has created a number of durable timers, which is how a test learns that the workflow is now waiting out its
	/// hold-down or its stabilization period. The timer fires only after the period, so a test that acts at once acts before the workflow looks at the device again.
	/// </summary>
	/// <param name="host">The host.</param>
	/// <param name="instance">The instance.</param>
	/// <param name="timers">The number of timers to wait for.</param>
	/// <param name="who">Whose run it is (the platform), for the failure message.</param>
	/// <param name="cancellationToken">A token that abandons the wait.</param>
	/// <returns>A task that completes when the timer has been created; it fails at once, naming <paramref name="who"/>, when the workflow ended without creating it.</returns>
	public static async Task WaitForTimerAsync(this WorkflowIntegrationHost host, WorkflowInstanceId instance, int timers, string who, CancellationToken cancellationToken)
	{
		ArgumentNullException.ThrowIfNull(host);
		ArgumentNullException.ThrowIfNull(instance);

		await WorkflowIntegrationHost.UntilAsync(
			async () =>
			{
				if (await host.GetStateAsync(instance.InstanceId) is not { } state)
				{
					return false;
				}

				if (await host.GetHistoryAsync(instance.InstanceId) is { } history && history.PlainTimerCount() >= timers)
				{
					return true;
				}

				if (state.Status is WorkflowStatus.Completed or WorkflowStatus.Failed or WorkflowStatus.Terminated or WorkflowStatus.Canceled)
				{
					throw new Xunit.Sdk.XunitException($"{who}: the workflow {instance.InstanceId} ended {state.Status} before it created timer {timers}. Output: {state.Output}");
				}

				return false;
			},
			TimeSpan.FromSeconds(60),
			$"{who}: the workflow {instance.InstanceId} to create timer {timers}",
			cancellationToken);
	}
}
