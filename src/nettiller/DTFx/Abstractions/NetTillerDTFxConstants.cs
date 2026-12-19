// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.DTFx;

/// <summary>
/// Defines the names and versions of the NetTiller orchestrations and activities and the limits that apply to their inputs.
/// </summary>
/// <remarks>
/// <para>
/// Use the name and version constants to start an orchestration from a client without referencing the implementation
/// project, for example <c>client.CreateOrchestrationInstanceAsync(ORCH_FLEET_PUSH_NAME, ORCH_FLEET_PUSH_VERSION, input)</c>.
/// A behavior change ships as a new version constant alongside the old one, never by editing a released version, because
/// instances started on the old version may still be in flight.
/// </para>
/// <para>
/// The <c>ACT_*</c> constants are the values of the <c>[Activity]</c> attributes of <see cref="INetTillerCommandActivities"/>, <see cref="INetTillerConfigActivities"/>, and
/// <see cref="INetTillerFileActivities"/>: the attributes use them, so a name or a version is written once. A keyed registration prefixes the name with its service key at run time
/// (see the remarks of <see cref="INetTillerCommandActivities"/>); the constants never carry the key.
/// </para>
/// <para>
/// The constant names follow the repository's <c>UPPER_SNAKE</c> convention (see <c>DTFxCoreConstants</c>).
/// </para>
/// </remarks>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores are required for DTFx orchestration and activity naming consistency across distributed workflows.")]
public static class NetTillerDTFxConstants
{
	#region Orchestration Names
	/// <summary>The name of the orchestration that waits until a device accepts connections (<see cref="DeviceWaitInputV2"/>).</summary>
	public const string ORCH_DEVICE_WAIT_NAME = "NetTiller/Device/WaitUntilReachable";

	/// <summary>The version of <see cref="ORCH_DEVICE_WAIT_NAME"/>.</summary>
	public const string ORCH_DEVICE_WAIT_VERSION = "V2";

	/// <summary>The name of the orchestration that runs commands on one device (<see cref="DeviceRunInputV2"/>).</summary>
	public const string ORCH_DEVICE_RUN_NAME = "NetTiller/Device/RunCommands";

	/// <summary>The version of <see cref="ORCH_DEVICE_RUN_NAME"/>.</summary>
	public const string ORCH_DEVICE_RUN_VERSION = "V2";

	/// <summary>The name of the orchestration that runs commands on a fleet of devices (<see cref="FleetRunInputV2"/>).</summary>
	public const string ORCH_FLEET_RUN_NAME = "NetTiller/Fleet/RunCommands";

	/// <summary>The version of <see cref="ORCH_FLEET_RUN_NAME"/>.</summary>
	public const string ORCH_FLEET_RUN_VERSION = "V2";

	/// <summary>The name of the orchestration that backs up one device's configuration (<see cref="ConfigBackupInputV2"/>).</summary>
	public const string ORCH_CONFIG_BACKUP_NAME = "NetTiller/Config/Backup";

	/// <summary>The version of <see cref="ORCH_CONFIG_BACKUP_NAME"/>.</summary>
	public const string ORCH_CONFIG_BACKUP_VERSION = "V2";

	/// <summary>The name of the orchestration that backs up a fleet's configurations (<see cref="FleetBackupInputV2"/>).</summary>
	public const string ORCH_FLEET_BACKUP_NAME = "NetTiller/Fleet/Backup";

	/// <summary>The version of <see cref="ORCH_FLEET_BACKUP_NAME"/>.</summary>
	public const string ORCH_FLEET_BACKUP_VERSION = "V2";

	/// <summary>The name of the eternal orchestration that backs up a fleet on a schedule (<see cref="FleetScheduledBackupInputV2"/>).</summary>
	public const string ORCH_FLEET_SCHEDULED_BACKUP_NAME = "NetTiller/Fleet/ScheduledBackup";

	/// <summary>The version of <see cref="ORCH_FLEET_SCHEDULED_BACKUP_NAME"/>.</summary>
	public const string ORCH_FLEET_SCHEDULED_BACKUP_VERSION = "V2";

	/// <summary>The name of the orchestration that pushes a configuration change to one device safely (<see cref="ConfigPushInputV2"/>).</summary>
	public const string ORCH_CONFIG_PUSH_NAME = "NetTiller/Config/Push";

	/// <summary>The version of <see cref="ORCH_CONFIG_PUSH_NAME"/>.</summary>
	public const string ORCH_CONFIG_PUSH_VERSION = "V2";

	/// <summary>The name of the orchestration that rolls a configuration change across a fleet (<see cref="FleetPushInputV2"/>).</summary>
	public const string ORCH_FLEET_PUSH_NAME = "NetTiller/Fleet/Push";

	/// <summary>The version of <see cref="ORCH_FLEET_PUSH_NAME"/>.</summary>
	public const string ORCH_FLEET_PUSH_VERSION = "V2";

	/// <summary>The name of the orchestration that diagnoses and, optionally, remediates down interfaces on one device (<see cref="PortDownInputV2"/>).</summary>
	public const string ORCH_PORT_DOWN_NAME = "NetTiller/Port/Down";

	/// <summary>The version of <see cref="ORCH_PORT_DOWN_NAME"/>.</summary>
	public const string ORCH_PORT_DOWN_VERSION = "V2";
	#endregion

	#region Activity Names
	/// <summary>The name of the activity that runs one command on a device (<see cref="INetTillerCommandActivities.SendCommandV2Async"/>, request <see cref="DeviceCommandRequestV2"/>).</summary>
	public const string ACT_COMMAND_SEND_NAME = "NetTiller/Command/Send";

	/// <summary>The version of <see cref="ACT_COMMAND_SEND_NAME"/>.</summary>
	public const string ACT_COMMAND_SEND_VERSION = "V2";

	/// <summary>The name of the activity that runs a sequence of commands on a device over one session (<see cref="INetTillerCommandActivities.SendCommandsV2Async"/>, request <see cref="DeviceCommandBatchRequestV2"/>).</summary>
	public const string ACT_COMMAND_SEND_BATCH_NAME = "NetTiller/Command/SendBatch";

	/// <summary>The version of <see cref="ACT_COMMAND_SEND_BATCH_NAME"/>.</summary>
	public const string ACT_COMMAND_SEND_BATCH_VERSION = "V2";

	/// <summary>The name of the activity that probes the connectivity of a device without running a command (<see cref="INetTillerCommandActivities.TestConnectionV2Async"/>, request <see cref="DeviceProbeRequestV2"/>).</summary>
	public const string ACT_CONNECTION_TEST_NAME = "NetTiller/Connection/Test";

	/// <summary>The version of <see cref="ACT_CONNECTION_TEST_NAME"/>.</summary>
	public const string ACT_CONNECTION_TEST_VERSION = "V2";

	/// <summary>The name of the activity that detects the device type of a device by probing it (<see cref="INetTillerCommandActivities.DetectDeviceTypeV2Async"/>, request <see cref="DeviceDetectRequestV2"/>).</summary>
	public const string ACT_DEVICE_DETECT_NAME = "NetTiller/Device/Detect";

	/// <summary>The version of <see cref="ACT_DEVICE_DETECT_NAME"/>.</summary>
	public const string ACT_DEVICE_DETECT_VERSION = "V2";

	/// <summary>The name of the activity that reads the port-state profile of a platform from the driver registry of the worker, without reaching a device (<see cref="INetTillerCommandActivities.GetPortProfileV2Async"/>, request <see cref="PortProfileRequestV2"/>).</summary>
	public const string ACT_PORT_PROFILE_NAME = "NetTiller/Port/Profile";

	/// <summary>The version of <see cref="ACT_PORT_PROFILE_NAME"/>.</summary>
	public const string ACT_PORT_PROFILE_VERSION = "V2";

	/// <summary>The name of the activity that sends configuration lines to a device (<see cref="INetTillerConfigActivities.SendConfigV2Async"/>, request <see cref="DeviceConfigRequestV2"/>).</summary>
	public const string ACT_CONFIG_SEND_NAME = "NetTiller/Config/Send";

	/// <summary>The version of <see cref="ACT_CONFIG_SEND_NAME"/>.</summary>
	public const string ACT_CONFIG_SEND_VERSION = "V2";

	/// <summary>The name of the activity that reads the configuration of a device as a snapshot (<see cref="INetTillerConfigActivities.GetConfigV2Async"/>, request <see cref="DeviceGetConfigRequestV2"/>).</summary>
	public const string ACT_CONFIG_GET_NAME = "NetTiller/Config/Get";

	/// <summary>The version of <see cref="ACT_CONFIG_GET_NAME"/>.</summary>
	public const string ACT_CONFIG_GET_VERSION = "V2";

	/// <summary>The name of the activity that saves the configuration of a device to persistent storage (<see cref="INetTillerConfigActivities.SaveConfigV2Async"/>, request <see cref="DeviceConfigSaveRequestV2"/>).</summary>
	public const string ACT_CONFIG_SAVE_NAME = "NetTiller/Config/Save";

	/// <summary>The version of <see cref="ACT_CONFIG_SAVE_NAME"/>.</summary>
	public const string ACT_CONFIG_SAVE_VERSION = "V2";

	/// <summary>The name of the activity that commits the candidate configuration of a device (<see cref="INetTillerConfigActivities.CommitConfigV2Async"/>, request <see cref="DeviceConfigCommitRequestV2"/>).</summary>
	public const string ACT_CONFIG_COMMIT_NAME = "NetTiller/Config/Commit";

	/// <summary>The version of <see cref="ACT_CONFIG_COMMIT_NAME"/>.</summary>
	public const string ACT_CONFIG_COMMIT_VERSION = "V2";

	/// <summary>The name of the activity that uploads a file to a device (<see cref="INetTillerFileActivities.UploadFileV2Async"/>, request <see cref="DeviceFileUploadRequestV2"/>).</summary>
	public const string ACT_FILE_UPLOAD_NAME = "NetTiller/File/Upload";

	/// <summary>The version of <see cref="ACT_FILE_UPLOAD_NAME"/>.</summary>
	public const string ACT_FILE_UPLOAD_VERSION = "V2";

	/// <summary>The name of the activity that downloads a file from a device (<see cref="INetTillerFileActivities.DownloadFileV2Async"/>, request <see cref="DeviceFileDownloadRequestV2"/>).</summary>
	public const string ACT_FILE_DOWNLOAD_NAME = "NetTiller/File/Download";

	/// <summary>The version of <see cref="ACT_FILE_DOWNLOAD_NAME"/>.</summary>
	public const string ACT_FILE_DOWNLOAD_VERSION = "V2";
	#endregion

	#region Limits
	/// <summary>
	/// The largest number of devices a fleet orchestration accepts in one run. A larger list fails the orchestration
	/// before anything is scheduled.
	/// </summary>
	public const int MAX_FLEET_TARGETS = 500;

	/// <summary>
	/// The largest number of devices a fleet backup accepts when it asks for the configuration text (<c>IncludeText</c>). The text of every device is part of the fleet's progress, which
	/// travels through every <c>ContinueAsNew</c>, and one configuration can be as large as the worker's configuration limit, so a larger list fails the orchestration before anything is
	/// scheduled. A backup that returns hashes only is bounded by <see cref="MAX_FLEET_TARGETS"/> alone.
	/// </summary>
	public const int MAX_FLEET_TEXT_TARGETS = 25;

	/// <summary>The default number of devices a fleet orchestration processes concurrently (one wave).</summary>
	public const int DEFAULT_MAX_PARALLEL = 10;

	/// <summary>
	/// The default number of devices a fleet orchestration processes before it continues as new, so that the parent's
	/// history stays bounded.
	/// </summary>
	public const int DEFAULT_CONTINUE_AS_NEW_EVERY = 200;

	/// <summary>
	/// The longest span, in days, that an orchestration input may name as a wait: a retry or polling interval, a polling or reconcile timeout, the pause between waves, or the
	/// interval of a scheduled backup. A longer one fails the orchestration before anything is scheduled. It is a sanity bound, not a limit of the timer: a
	/// durable timer that long is almost certainly a mistake (days given for seconds, for instance), and the bound keeps the <see cref="TimeSpan"/> and <see cref="DateTime"/> arithmetic of
	/// the orchestration (<c>CurrentUtcDateTime + delay</c>) far from overflow.
	/// </summary>
	public const int MAX_TIMER_DAYS = 366;

	/// <summary>
	/// The longest time, in milliseconds, that an orchestration input may allow a device to take to answer (the read timeout of a command or a configuration line, the commit timeout):
	/// <see cref="int.MaxValue"/>, about 24.8 days, the bound that the Core options have. A longer one fails the orchestration before anything is scheduled.
	/// </summary>
	public const int MAX_DEVICE_TIMEOUT_MILLISECONDS = int.MaxValue;

	/// <summary>
	/// The largest number of interfaces a port-down orchestration accepts in one run. A longer list fails the
	/// orchestration before anything is scheduled.
	/// </summary>
	public const int MAX_PORT_INTERFACES = 48;

	/// <summary>The most problems that a <see cref="DeviceRequestValidation"/> method reports for one request, so that a badly broken request does not produce an unbounded list.</summary>
	public const int MAX_VALIDATION_MESSAGES = 20;

	/// <summary>The longest text <see cref="DeviceRequestValidation.Join"/> returns, in characters.</summary>
	public const int MAX_VALIDATION_TEXT_LENGTH = 1_024;

	/// <summary>The longest host a connection override may name, in characters (the longest DNS name).</summary>
	public const int MAX_HOST_LENGTH = 253;

	/// <summary>The longest device type a connection override may name, in characters.</summary>
	public const int MAX_DEVICE_TYPE_LENGTH = 64;
	#endregion
}
