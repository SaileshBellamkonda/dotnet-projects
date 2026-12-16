// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.DTFx;

/// <summary>
/// Represents the input of the <see cref="NetTillerDTFxConstants.ORCH_DEVICE_RUN_NAME"/> orchestration, which runs
/// commands on one device.
/// </summary>
/// <param name="Target">The device to run the commands on. Its <see cref="DeviceTargetV2.ServiceKey"/> selects the credential domain.</param>
/// <param name="Spec">The commands and how to execute them.</param>
/// <remarks>
/// The orchestration returns a <see cref="DeviceRunResultV2"/> and never faults on a device-level failure. A batch that
/// fails with a retriable code is run again according to <see cref="Retry"/>; whether a failure after a command was sent is
/// retriable depends on what the spec declares (<see cref="CommandRunSpecV2.Intent"/>).
/// </remarks>
public sealed record DeviceRunInputV2(DeviceTargetV2 Target, CommandRunSpecV2 Spec) : BaseInput
{
	/// <summary>
	/// Gets or sets the retry policy for the batch activity.
	/// </summary>
	/// <value>A <see cref="DeviceRetryPolicyV2"/>, or <see langword="null"/> for the default policy.</value>
	public DeviceRetryPolicyV2? Retry { get; init; }
}
