// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.DTFx;

/// <summary>
/// Represents the input of the <see cref="NetTillerDTFxConstants.ORCH_CONFIG_PUSH_NAME"/> orchestration, which
/// changes one device's configuration safely.
/// </summary>
/// <param name="Target">The device to change. Its <see cref="DeviceTargetV2.ServiceKey"/> selects the credential domain.</param>
/// <param name="Change">The change and its safety measures.</param>
/// <remarks>
/// <para>
/// The flow is guard, backup, apply, verify, rollback on failure, and save on success (see <see cref="ConfigChangeV2"/>).
/// The read-only steps (guard check, backup, verification, and the read-back after a commit the device did not confirm) are retried
/// according to <see cref="Retry"/>; the applying activity and the rollback are never retried by the orchestration, because the apply is
/// protected by the guard instead, and a commit whose outcome is unknown must be checked before anything is sent again.
/// </para>
/// <para>
/// The orchestration returns a <see cref="ConfigPushResultV2"/> and never faults on a device-level failure.
/// </para>
/// </remarks>
public sealed record ConfigPushInputV2(DeviceTargetV2 Target, ConfigChangeV2 Change) : BaseInput
{
	/// <summary>
	/// Gets or sets the retry policy for the read-only steps.
	/// </summary>
	/// <value>A <see cref="DeviceRetryPolicyV2"/>, or <see langword="null"/> for the default policy.</value>
	public DeviceRetryPolicyV2? Retry { get; init; }
}
