// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using GoldBull.NetTiller.DTFx;

namespace GoldBull.Integration.NetTiller.DTFx;

/// <summary>
/// Shorthands for the tests: the names of the activities as history shows them, the orchestrations as typed calls on the host, targets and retry policies.
/// </summary>
internal static class DtfxOperations
{
	/// <summary>The activity of a batch of commands.</summary>
	public const string SEND_BATCH = "NetTiller/Command/SendBatch";

	/// <summary>The activity of one command.</summary>
	public const string SEND_COMMAND = "NetTiller/Command/Send";

	/// <summary>The activity that probes a connection.</summary>
	public const string TEST_CONNECTION = NetTillerDTFxConstants.ACT_CONNECTION_TEST_NAME;

	/// <summary>The activity that reads a configuration.</summary>
	public const string GET_CONFIG = "NetTiller/Config/Get";

	/// <summary>The activity that sends configuration lines.</summary>
	public const string SEND_CONFIG = "NetTiller/Config/Send";

	/// <summary>The activity that saves the configuration.</summary>
	public const string SAVE_CONFIG = "NetTiller/Config/Save";

	/// <summary>Creates a target for a scripted server.</summary>
	/// <param name="server">The server.</param>
	/// <param name="deviceType">The device type.</param>
	/// <param name="name">The device name; <see langword="null"/> for a name from the port.</param>
	/// <param name="serviceKey">The credential domain, <see langword="null"/> for the default one.</param>
	/// <returns>The target.</returns>
	public static DeviceTargetV2 Target(ScriptedSshServer server, string deviceType, string? name = null, string? serviceKey = null)
	{
		ArgumentNullException.ThrowIfNull(server);

		return new DeviceTargetV2(name ?? string.Create(CultureInfo.InvariantCulture, $"dev-{server.Port}"), ScriptedSshServer.Host, server.Port, deviceType, serviceKey);
	}

	/// <summary>Creates a target for a port on the loopback interface.</summary>
	/// <param name="port">The port.</param>
	/// <param name="deviceType">The device type.</param>
	/// <param name="name">The device name.</param>
	/// <returns>The target.</returns>
	public static DeviceTargetV2 Target(int port, string deviceType, string name) => new(name, ScriptedSshServer.Host, port, deviceType);

	/// <summary>Creates a retry policy that waits a second between attempts (the default of five seconds would only cost time in a test).</summary>
	/// <param name="attempts">The number of attempts including the first; 1 means no retry.</param>
	/// <returns>The policy.</returns>
	public static DeviceRetryPolicyV2 Retry(int attempts) => new()
	{
		MaxAttempts = attempts,
		FirstInterval = TimeSpan.FromSeconds(1),
		BackoffCoefficient = 1.0,
		MaxInterval = TimeSpan.FromSeconds(2),
	};

	/// <summary>Runs the orchestration that runs commands on one device.</summary>
	/// <param name="host">The host.</param>
	/// <param name="input">The input.</param>
	/// <param name="cancellationToken">A token that abandons the wait.</param>
	/// <returns>The finished run.</returns>
	public static Task<DtfxRun<DeviceRunResultV2>> RunDeviceAsync(this DtfxHost host, DeviceRunInputV2 input, CancellationToken cancellationToken) =>
		host.RunAsync<DeviceRunInputV2, DeviceRunResultV2>(NetTillerDTFxConstants.ORCH_DEVICE_RUN_NAME, NetTillerDTFxConstants.ORCH_DEVICE_RUN_VERSION, input, cancellationToken);

	/// <summary>Gets the result of a device run that must have succeeded; the failure message carries the error the orchestration reported.</summary>
	/// <param name="run">The finished run.</param>
	/// <returns>The result, whose commands are set.</returns>
	public static DeviceRunResultV2 Succeeded(this DtfxRun<DeviceRunResultV2> run)
	{
		ArgumentNullException.ThrowIfNull(run);

		DeviceRunResultV2 result = run.Completed;
		Assert.True(result.Outcome == DeviceOutcome.Succeeded && result.Commands is not null, $"The device run failed: {result.ErrorCode}: {result.Error}");
		return result;
	}

	/// <summary>Runs the orchestration that waits until one device accepts a connection.</summary>
	/// <param name="host">The host.</param>
	/// <param name="input">The input.</param>
	/// <param name="cancellationToken">A token that abandons the wait.</param>
	/// <returns>The finished run.</returns>
	public static Task<DtfxRun<DeviceProbeResultV2>> RunWaitAsync(this DtfxHost host, DeviceWaitInputV2 input, CancellationToken cancellationToken) =>
		host.RunAsync<DeviceWaitInputV2, DeviceProbeResultV2>(NetTillerDTFxConstants.ORCH_DEVICE_WAIT_NAME, NetTillerDTFxConstants.ORCH_DEVICE_WAIT_VERSION, input, cancellationToken);

	/// <summary>Runs the orchestration that runs commands on a fleet.</summary>
	/// <param name="host">The host.</param>
	/// <param name="input">The input.</param>
	/// <param name="cancellationToken">A token that abandons the wait.</param>
	/// <returns>The finished run.</returns>
	public static Task<DtfxRun<FleetResultV2>> RunFleetAsync(this DtfxHost host, FleetRunInputV2 input, CancellationToken cancellationToken) =>
		host.RunAsync<FleetRunInputV2, FleetResultV2>(NetTillerDTFxConstants.ORCH_FLEET_RUN_NAME, NetTillerDTFxConstants.ORCH_FLEET_RUN_VERSION, input, cancellationToken);

	/// <summary>Runs the orchestration that backs up the configuration of one device.</summary>
	/// <param name="host">The host.</param>
	/// <param name="input">The input.</param>
	/// <param name="cancellationToken">A token that abandons the wait.</param>
	/// <returns>The finished run.</returns>
	public static Task<DtfxRun<ConfigBackupResultV2>> RunBackupAsync(this DtfxHost host, ConfigBackupInputV2 input, CancellationToken cancellationToken) =>
		host.RunAsync<ConfigBackupInputV2, ConfigBackupResultV2>(NetTillerDTFxConstants.ORCH_CONFIG_BACKUP_NAME, NetTillerDTFxConstants.ORCH_CONFIG_BACKUP_VERSION, input, cancellationToken);

	/// <summary>Runs the orchestration that backs up the configuration of a fleet.</summary>
	/// <param name="host">The host.</param>
	/// <param name="input">The input.</param>
	/// <param name="cancellationToken">A token that abandons the wait.</param>
	/// <returns>The finished run.</returns>
	public static Task<DtfxRun<FleetResultV2>> RunFleetBackupAsync(this DtfxHost host, FleetBackupInputV2 input, CancellationToken cancellationToken) =>
		host.RunAsync<FleetBackupInputV2, FleetResultV2>(NetTillerDTFxConstants.ORCH_FLEET_BACKUP_NAME, NetTillerDTFxConstants.ORCH_FLEET_BACKUP_VERSION, input, cancellationToken);

	/// <summary>Runs the orchestration that pushes a configuration change to one device.</summary>
	/// <param name="host">The host.</param>
	/// <param name="input">The input.</param>
	/// <param name="cancellationToken">A token that abandons the wait.</param>
	/// <returns>The finished run.</returns>
	public static Task<DtfxRun<ConfigPushResultV2>> RunPushAsync(this DtfxHost host, ConfigPushInputV2 input, CancellationToken cancellationToken) =>
		host.RunAsync<ConfigPushInputV2, ConfigPushResultV2>(NetTillerDTFxConstants.ORCH_CONFIG_PUSH_NAME, NetTillerDTFxConstants.ORCH_CONFIG_PUSH_VERSION, input, cancellationToken);

	/// <summary>Runs the orchestration that rolls a configuration change out to a fleet.</summary>
	/// <param name="host">The host.</param>
	/// <param name="input">The input.</param>
	/// <param name="cancellationToken">A token that abandons the wait.</param>
	/// <returns>The finished run.</returns>
	public static Task<DtfxRun<FleetPushResultV2>> RunFleetPushAsync(this DtfxHost host, FleetPushInputV2 input, CancellationToken cancellationToken) =>
		host.RunAsync<FleetPushInputV2, FleetPushResultV2>(NetTillerDTFxConstants.ORCH_FLEET_PUSH_NAME, NetTillerDTFxConstants.ORCH_FLEET_PUSH_VERSION, input, cancellationToken);
}
