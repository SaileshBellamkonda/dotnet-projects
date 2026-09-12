// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.DTFx;

/// <summary>
/// Defines configuration read and change activity methods for network devices in DTFx orchestrations.
/// </summary>
/// <remarks>
/// <para>
/// Provides configuration pushes with a check-then-apply guard, redacted configuration snapshots with a drift-detection
/// hash, and save and commit operations. Connection targeting, credentials, service keys, failure reporting, and the
/// absence of a cancellation token follow the same rules as <see cref="INetTillerCommandActivities"/>.
/// </para>
/// <para>
/// A DTFx retry of a failed activity re-runs it. Configuration pushes should therefore carry a
/// <see cref="DeviceConfigGuardV2"/> that detects an already-applied change, or be scheduled with no retries.
/// </para>
/// <para>
/// Platforms with a commit model (IOS-XR, Junos, PAN-OS, VyOS, Huawei VRPv8, Nokia SR Linux) apply a change only when it is committed. A push that
/// would lose the change or leave it pending fails before the device is changed with <see cref="DeviceErrorCodes.CONFIG_REJECTED"/>;
/// set <see cref="DeviceConfigOptions.CommitAfter"/> on the push. A standalone commit is valid only where the candidate configuration
/// outlives the session (Junos, PAN-OS); on IOS-XR, VyOS, VRPv8, and SR Linux it fails with <see cref="DeviceErrorCodes.UNSUPPORTED"/>, because a new
/// session has nothing to commit. A commit that the device does not confirm in time fails with
/// <see cref="DeviceErrorCodes.COMMIT_OUTCOME_UNKNOWN"/>, which is non-retriable: read the configuration again and check its hash before
/// sending the change again. The same code is used when the commit completed and a later step of the same call (leaving configuration mode,
/// saving) failed; the reason then says that the commit completed but a later step failed, and the change is on the device.
/// </para>
/// </remarks>
/// <seealso cref="INetTillerCommandActivities"/>
/// <seealso cref="DeviceConfigRequestV2"/>
public interface INetTillerConfigActivities
{
	/// <summary>
	/// Pushes configuration lines to a network device.
	/// </summary>
	/// <param name="request">The configuration lines and the options controlling the push.</param>
	/// <returns>
	/// A <see cref="Task{TResult}"/> representing the asynchronous operation that returns a
	/// <see cref="DeviceConfigResultV2"/> describing the outcome.
	/// </returns>
	[Activity(Name = NetTillerDTFxConstants.ACT_CONFIG_SEND_NAME, Version = NetTillerDTFxConstants.ACT_CONFIG_SEND_VERSION)]
	Task<DeviceConfigResultV2> SendConfigV2Async(DeviceConfigRequestV2 request);

	/// <summary>
	/// Reads a network device's configuration as a redacted snapshot with a hash of the full configuration.
	/// </summary>
	/// <param name="request">The configuration read request.</param>
	/// <returns>
	/// A <see cref="Task{TResult}"/> representing the asynchronous operation that returns a
	/// <see cref="DeviceConfigSnapshotV2"/>.
	/// </returns>
	[Activity(Name = NetTillerDTFxConstants.ACT_CONFIG_GET_NAME, Version = NetTillerDTFxConstants.ACT_CONFIG_GET_VERSION)]
	Task<DeviceConfigSnapshotV2> GetConfigV2Async(DeviceGetConfigRequestV2 request);

	/// <summary>
	/// Saves a network device's running configuration to persistent storage.
	/// </summary>
	/// <param name="request">The save request.</param>
	/// <returns>
	/// A <see cref="Task{TResult}"/> representing the asynchronous operation that returns a
	/// <see cref="DeviceConfigSaveResultV2"/>.
	/// </returns>
	[Activity(Name = NetTillerDTFxConstants.ACT_CONFIG_SAVE_NAME, Version = NetTillerDTFxConstants.ACT_CONFIG_SAVE_VERSION)]
	Task<DeviceConfigSaveResultV2> SaveConfigV2Async(DeviceConfigSaveRequestV2 request);

	/// <summary>
	/// Commits a network device's candidate configuration, on platforms with a commit model.
	/// </summary>
	/// <param name="request">The commit request.</param>
	/// <returns>
	/// A <see cref="Task{TResult}"/> representing the asynchronous operation that returns a
	/// <see cref="DeviceConfigCommitResultV2"/>.
	/// </returns>
	[Activity(Name = NetTillerDTFxConstants.ACT_CONFIG_COMMIT_NAME, Version = NetTillerDTFxConstants.ACT_CONFIG_COMMIT_VERSION)]
	Task<DeviceConfigCommitResultV2> CommitConfigV2Async(DeviceConfigCommitRequestV2 request);
}
