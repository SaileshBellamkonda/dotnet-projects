// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.DTFx;

/// <summary>
/// Defines command execution and connectivity activity methods for network devices in DTFx orchestrations, and the activity that reads the port-state profile of a platform.
/// </summary>
/// <remarks>
/// <para>
/// Provides single-command execution, multi-command execution, connectivity probing, device type detection, and the port profile read, which reaches no device. The connection target's
/// account and every credential used to authenticate come exclusively from the worker's configured options; a request
/// may only override the host, port, and device type (see <see cref="DeviceConnectionOverrideV2"/>).
/// </para>
/// <para>
/// When registered with a service key, the runtime activity name is prefixed with that key (for example,
/// <c>"prod-core/NetTiller/Command/Send"</c>), and the keyed registration determines which set of configured
/// credentials an orchestration reaches. Schedule this interface's proxies with the matching key rather than adding a
/// credential-selection field to any request.
/// </para>
/// <para>
/// Failures are raised as a <see cref="DurableTaskFailureException"/> whose reason starts with <c>[NT:&lt;Code&gt;]</c>;
/// see <see cref="DeviceErrorCodes"/> and <see cref="NetTillerFailure"/>. Activity contracts take no cancellation token:
/// the worker's configured activity timeout is the only protection against a hung device.
/// </para>
/// </remarks>
/// <seealso cref="INetTillerConfigActivities"/>
/// <seealso cref="INetTillerFileActivities"/>
public interface INetTillerCommandActivities
{
	/// <summary>
	/// Runs a single command on a network device and returns its output.
	/// </summary>
	/// <param name="request">The command to run and the options controlling its execution.</param>
	/// <returns>
	/// A <see cref="Task{TResult}"/> representing the asynchronous operation that returns a
	/// <see cref="DeviceCommandResultV2"/> describing the outcome.
	/// </returns>
	[Activity(Name = NetTillerDTFxConstants.ACT_COMMAND_SEND_NAME, Version = NetTillerDTFxConstants.ACT_COMMAND_SEND_VERSION)]
	Task<DeviceCommandResultV2> SendCommandV2Async(DeviceCommandRequestV2 request);

	/// <summary>
	/// Runs a sequence of commands on a network device.
	/// </summary>
	/// <param name="request">The commands to run and the options controlling their execution.</param>
	/// <returns>
	/// A <see cref="Task{TResult}"/> representing the asynchronous operation that returns a
	/// <see cref="DeviceCommandBatchResultV2"/> containing the per-command results.
	/// </returns>
	[Activity(Name = NetTillerDTFxConstants.ACT_COMMAND_SEND_BATCH_NAME, Version = NetTillerDTFxConstants.ACT_COMMAND_SEND_BATCH_VERSION)]
	Task<DeviceCommandBatchResultV2> SendCommandsV2Async(DeviceCommandBatchRequestV2 request);

	/// <summary>
	/// Probes connectivity to a network device without running a command.
	/// </summary>
	/// <param name="request">The connectivity probe request.</param>
	/// <returns>
	/// A <see cref="Task{TResult}"/> representing the asynchronous operation that returns a
	/// <see cref="DeviceProbeResultV2"/> describing whether the probe succeeded.
	/// </returns>
	[Activity(Name = NetTillerDTFxConstants.ACT_CONNECTION_TEST_NAME, Version = NetTillerDTFxConstants.ACT_CONNECTION_TEST_VERSION)]
	Task<DeviceProbeResultV2> TestConnectionV2Async(DeviceProbeRequestV2 request);

	/// <summary>
	/// Detects a network device's device type by probing it, without assuming one.
	/// </summary>
	/// <param name="request">The detection request.</param>
	/// <returns>
	/// A <see cref="Task{TResult}"/> representing the asynchronous operation that returns a
	/// <see cref="DeviceDetectResultV2"/> describing the ranked candidates and the best guess.
	/// </returns>
	[Activity(Name = NetTillerDTFxConstants.ACT_DEVICE_DETECT_NAME, Version = NetTillerDTFxConstants.ACT_DEVICE_DETECT_VERSION)]
	Task<DeviceDetectResultV2> DetectDeviceTypeV2Async(DeviceDetectRequestV2 request);

	/// <summary>
	/// Reads the port-state profile of a platform from the driver registry of the worker, without opening a connection.
	/// </summary>
	/// <param name="request">The profile request.</param>
	/// <returns>
	/// A <see cref="Task{TResult}"/> representing the asynchronous operation that returns a
	/// <see cref="PortProfileResultV2"/> holding the profile as plain data, or no profile when the platform has none.
	/// </returns>
	/// <remarks>
	/// The port-down orchestration reads the profile of the platform with this activity, so a platform that a host or a plug-in registered with the worker takes part in it. The activity is read-only and reaches no device,
	/// so an orchestration may retry it.
	/// </remarks>
	[Activity(Name = NetTillerDTFxConstants.ACT_PORT_PROFILE_NAME, Version = NetTillerDTFxConstants.ACT_PORT_PROFILE_VERSION)]
	Task<PortProfileResultV2> GetPortProfileV2Async(PortProfileRequestV2 request);
}
