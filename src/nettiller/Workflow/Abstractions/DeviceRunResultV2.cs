// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Workflow;

/// <summary>
/// Represents the result of the <see cref="NetTillerWorkflowConstants.WORKFLOW_DEVICE_RUN_NAME"/> workflow.
/// </summary>
/// <param name="DeviceName">The <see cref="DeviceTargetV2.Name"/> of the device.</param>
/// <param name="Outcome">Whether every command succeeded.</param>
/// <remarks>
/// The result is a value, not an exception: a device that is unreachable, rejects a command, or times out is reported
/// as <see cref="DeviceOutcome.Failed"/> with an <see cref="ErrorCode"/>.
/// </remarks>
public sealed record DeviceRunResultV2(string DeviceName, DeviceOutcome Outcome) : BaseResult
{
	/// <summary>
	/// Gets or sets the <see cref="DeviceErrorCodes"/> value describing the failure.
	/// </summary>
	/// <value>A code, or <see langword="null"/> when <see cref="Outcome"/> is <see cref="DeviceOutcome.Succeeded"/>.</value>
	public string? ErrorCode { get; init; }

	/// <summary>
	/// Gets or sets a short, bounded description of the failure. It never contains device output.
	/// </summary>
	/// <value>A message, or <see langword="null"/> when there was no failure.</value>
	public string? Error { get; init; }

	/// <summary>
	/// Gets or sets the result of the command batch.
	/// </summary>
	/// <value>
	/// The batch result, or <see langword="null"/> when the batch step itself failed. Its command outputs are omitted
	/// when the run requested <see cref="DeviceCommandOptions.SkipOutput"/>.
	/// </value>
	public DeviceCommandBatchResultV2? Commands { get; init; }
}
