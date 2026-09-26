// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using GoldBull.NetTiller.Workflow.Planning;

namespace GoldBull.NetTiller.Workflow.Workflows;

/// <summary>
/// Implements <see cref="NetTillerWorkflowConstants.WORKFLOW_DEVICE_WAIT_NAME"/>: probes a device with durable-timer backoff
/// until it accepts connections or a deadline passes.
/// </summary>
/// <remarks>
/// <para>
/// The loop is probe, decide, wait, repeat. Each probe is one <c>NetTiller/Connection/Test</c> step; the wait is a
/// durable timer whose length comes from <see cref="BackoffSchedule"/>. A probe whose failure cannot be fixed by waiting ends the wait at once:
/// the probe's own <c>IsRetriable</c> decides when it reports one (a failure raised instead of returned is classified from its code, <see cref="NetTillerFailure.IsNonRetriable"/>), and a result
/// that reports none is decided by its code (authentication, host key). A failure of the library that no category covers (<see cref="DeviceFailureKind.Unknown"/>) is waited on. After the last wait, which is
/// shortened to end exactly at the deadline, one final probe runs.
/// </para>
/// <para>
/// The probe goes through the plain step client on purpose: this loop is the retry, with a wait between attempts that is a durable timer and a deadline that is the input's timeout, and a retrying client
/// under it would multiply the attempts and stretch the deadline.
/// </para>
/// <para>
/// The workflow is used by reload, upgrade, and push-verify flows to wait for a device to come back.
/// </para>
/// </remarks>
/// <seealso cref="DeviceWaitInputV2"/>
[Workflow(Name = NetTillerWorkflowConstants.WORKFLOW_DEVICE_WAIT_NAME, Version = NetTillerWorkflowConstants.WORKFLOW_DEVICE_WAIT_VERSION)]
[SuppressMessage("Performance", "CA1812:Avoid uninstantiated internal classes", Justification = "This class is instantiated via reflection by the workflow engine, so it is not actually unused.")]
internal sealed class DeviceWaitUntilReachableWorkflow : WorkflowBase<DeviceWaitInputV2, DeviceProbeResultV2>
{
	/// <inheritdoc/>
	protected override async Task<DeviceProbeResultV2> ExecuteAsync(WorkflowRunContext context, DeviceWaitInputV2 input)
	{
		ArgumentNullException.ThrowIfNull(context);
		ArgumentNullException.ThrowIfNull(input);
		NetTillerWorkflowSupport.Require(WorkflowInputValidation.ValidateWait(input), nameof(input));

		INetTillerCommandSteps steps = context.CreateClient<INetTillerCommandSteps>(input.Target.ServiceKey);
		BackoffSchedule schedule = new(input.Interval, input.BackoffCoefficient, input.MaxInterval);
		DateTime start = context.CurrentUtcDateTime;

		for (int attempt = 0; ; attempt++)
		{
			DeviceProbeResultV2 probe = await ProbeAsync(steps, input.Target).ConfigureAwait(true);
			TimeSpan elapsed = context.CurrentUtcDateTime - start;

			if (probe.Connected
				|| !NetTillerWorkflowSupport.IsRetriable(probe)
				|| schedule.NextDelay(attempt, elapsed, input.Timeout) is not { } delay)
			{
				return probe with { Duration = elapsed };
			}

			await context.CreateTimer(context.CurrentUtcDateTime + delay, true).ConfigureAwait(true);
		}
	}

	private static async Task<DeviceProbeResultV2> ProbeAsync(INetTillerCommandSteps steps, DeviceTargetV2 target)
	{
		try
		{
			return await steps.TestConnectionV2Async(new DeviceProbeRequestV2(NetTillerWorkflowSupport.ToConnection(target))).ConfigureAwait(true);
		}
		catch (StepFailedException exception)
		{
			(string code, string message) = NetTillerWorkflowSupport.Describe(exception);
			return new DeviceProbeResultV2(false, target.Host, target.Port ?? NetTillerWorkflowSupport.UNRESOLVED_PORT, target.DeviceType)
			{
				ErrorCode = code,
				Error = message,
				IsRetriable = !NetTillerFailure.IsNonRetriable(exception),
			};
		}
	}
}
