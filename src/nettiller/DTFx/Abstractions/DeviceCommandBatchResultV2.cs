// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.DTFx;

/// <summary>
/// Represents the result of running a sequence of commands on a network device.
/// </summary>
/// <param name="Results">The per-command results, in order, for every command that ran.</param>
/// <param name="Completed"><see langword="true"/> if every command in the request ran; <see langword="false"/> if the sequence stopped early.</param>
/// <param name="Duration">The wall-clock time the whole sequence took.</param>
/// <remarks>
/// <para>
/// Returned by the batch command activity (<see cref="INetTillerCommandActivities.SendCommandsV2Async"/>) and embedded in the run results
/// (<see cref="DeviceRunResultV2"/>) and fleet entries (<see cref="FleetDeviceEntryV2"/>). <see cref="Results"/> holds one <see cref="DeviceCommandResultV2"/> for each
/// command that ran, and the failure of a command is recorded on its own result as an error code.
/// </para>
/// <para>
/// With <see cref="DeviceCommandBatchRequestV2.StopOnError"/> (the default) the sequence stops after the first failed command, and <see cref="Completed"/> is
/// <see langword="false"/> when commands were left unrun. <see cref="AllSucceeded"/> checks both conditions.
/// </para>
/// </remarks>
/// <seealso cref="DeviceCommandBatchRequestV2"/>
public sealed record DeviceCommandBatchResultV2(
	IReadOnlyList<DeviceCommandResultV2> Results,
	bool Completed,
	TimeSpan Duration = default
	) : BaseResult
{
	/// <summary>
	/// Determines whether every command that ran completed without a detected failure.
	/// </summary>
	/// <returns><see langword="true"/> if <see cref="Completed"/> is <see langword="true"/> and no result carries an error code; otherwise, <see langword="false"/>.</returns>
	public bool AllSucceeded() => Completed && Results.All(static result => result.IsSuccess());
}
