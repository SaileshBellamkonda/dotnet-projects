// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using DurableTask.Core.Exceptions;

using GoldBull.NetTiller.DTFx.Planning;

namespace GoldBull.NetTiller.DTFx.Orchestrations;

/// <summary>
/// Implements <see cref="NetTillerDTFxConstants.ORCH_DEVICE_RUN_NAME"/>: runs a command batch on one device and
/// returns a <see cref="DeviceRunResultV2"/>, never faulting on a device-level failure.
/// </summary>
/// <remarks>
/// A batch that fails with a retriable code is run again with durable timers according to the input's retry policy; a
/// non-retriable code is returned immediately. Whether a read that timed out, a connection that was lost after a command
/// was sent, a parse that failed, the time limit of the activity or a failure that nothing classifies is retriable depends on what the spec declares (<see cref="CommandRunSpecV2.Intent"/>). A failed device is a value
/// (<see cref="DeviceOutcome.Failed"/> plus <see cref="DeviceRunResultV2.ErrorCode"/>) so a fleet parent can count it
/// without parsing an exception.
/// </remarks>
/// <seealso cref="DeviceRunInputV2"/>
[Orchestration(Name = NetTillerDTFxConstants.ORCH_DEVICE_RUN_NAME, Version = NetTillerDTFxConstants.ORCH_DEVICE_RUN_VERSION)]
[SuppressMessage("Performance", "CA1812:Avoid uninstantiated internal classes", Justification = "This class is instantiated via reflection by the DTFx runtime, so it is not actually unused.")]
internal sealed class DeviceRunCommandsOrchestration : OrchestrationBase<DeviceRunInputV2, DeviceRunResultV2>
{
	/// <inheritdoc/>
	protected override async Task<DeviceRunResultV2> ExecuteAsync(EOrchestrationContext context, DeviceRunInputV2 input)
	{
		ArgumentNullException.ThrowIfNull(context);
		ArgumentNullException.ThrowIfNull(input);
		NetTillerOrchestrationSupport.Require(OrchestrationInputValidation.ValidateRun(input), nameof(input));
		CommandRunSpecV2 spec = input.Spec;

		INetTillerCommandActivities activities = NetTillerOrchestrationSupport.CreateCommandActivities(context, input.Target, input.Retry);
		DeviceCommandBatchRequestV2 request = new(spec.Commands, NetTillerOrchestrationSupport.ToConnection(input.Target))
		{
			Options = spec.Options,
			ReadTimeout = spec.ReadTimeout,
			ErrorPattern = spec.ErrorPattern,
			StopOnError = spec.StopOnError,
			Intent = spec.Intent,
		};

		try
		{
			DeviceCommandBatchResultV2 batch = await activities.SendCommandsV2Async(request).ConfigureAwait(true);
			return batch.AllSucceeded()
				? new DeviceRunResultV2(input.Target.Name, DeviceOutcome.Succeeded) { Commands = batch }
				: new DeviceRunResultV2(input.Target.Name, DeviceOutcome.Failed)
				{
					ErrorCode = NetTillerOrchestrationSupport.FirstFailureCode(batch),
					Error = "A command failed or the batch did not complete.",
					Commands = batch,
				};
		}
		catch (DurableTaskFailedException exception)
		{
			(string code, string message) = NetTillerOrchestrationSupport.Describe(exception);
			return new DeviceRunResultV2(input.Target.Name, DeviceOutcome.Failed) { ErrorCode = code, Error = message };
		}
	}
}
