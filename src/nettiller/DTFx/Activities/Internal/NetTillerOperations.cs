// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.DTFx.Activities.Internal;

/// <summary>
/// Defines the bounded operation names used as the <c>operation</c> metric tag and in instrument names, and ties each to the activity it runs.
/// </summary>
/// <remarks>
/// <para>
/// The names are the keys of the instruments <c>activity.nettiller.&lt;operation&gt;.runs</c>, <c>.failures</c>, <c>.active</c> and <c>.duration</c> and the <c>operation</c> attribute of the wrapper span, so
/// they stay a closed list: one entry per activity of <see cref="INetTillerCommandActivities"/>, <see cref="INetTillerConfigActivities"/> and <see cref="INetTillerFileActivities"/>.
/// <see cref="Catalog"/> is that list with the activity name and version of each (the <c>ACT_*</c> constants of <see cref="NetTillerDTFxConstants"/>), which the wrapper span carries as attributes
/// and the documentation of the instruments is generated from.
/// </para>
/// </remarks>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores are required by the repository's constant naming convention.")]
internal static class NetTillerOperations
{
	/// <summary>The operation of <see cref="INetTillerCommandActivities.SendCommandV2Async"/>.</summary>
	public const string COMMAND_SEND = "command.send";

	/// <summary>The operation of <see cref="INetTillerCommandActivities.SendCommandsV2Async"/>.</summary>
	public const string COMMAND_SEND_BATCH = "command.send_batch";

	/// <summary>The operation of <see cref="INetTillerCommandActivities.TestConnectionV2Async"/>.</summary>
	public const string CONNECTION_TEST = "connection.test";

	/// <summary>The operation of <see cref="INetTillerCommandActivities.DetectDeviceTypeV2Async"/>.</summary>
	public const string DEVICE_DETECT = "device.detect";

	/// <summary>The operation of <see cref="INetTillerCommandActivities.GetPortProfileV2Async"/>.</summary>
	public const string PORT_PROFILE = "port.profile";

	/// <summary>The operation of <see cref="INetTillerConfigActivities.SendConfigV2Async"/>.</summary>
	public const string CONFIG_SEND = "config.send";

	/// <summary>The operation of <see cref="INetTillerConfigActivities.GetConfigV2Async"/>.</summary>
	public const string CONFIG_GET = "config.get";

	/// <summary>The operation of <see cref="INetTillerConfigActivities.SaveConfigV2Async"/>.</summary>
	public const string CONFIG_SAVE = "config.save";

	/// <summary>The operation of <see cref="INetTillerConfigActivities.CommitConfigV2Async"/>.</summary>
	public const string CONFIG_COMMIT = "config.commit";

	/// <summary>The operation of <see cref="INetTillerFileActivities.UploadFileV2Async"/>.</summary>
	public const string FILE_UPLOAD = "file.upload";

	/// <summary>The operation of <see cref="INetTillerFileActivities.DownloadFileV2Async"/>.</summary>
	public const string FILE_DOWNLOAD = "file.download";

	/// <summary>
	/// Gets every operation with the name and version of its activity and whether it can change the device.
	/// </summary>
	/// <value>One row per operation, in the order of the activity interfaces.</value>
	public static IReadOnlyList<OperationInfo> Catalog { get; } =
	[
		new(COMMAND_SEND, NetTillerDTFxConstants.ACT_COMMAND_SEND_NAME, NetTillerDTFxConstants.ACT_COMMAND_SEND_VERSION, ChangesDevice: false),
		new(COMMAND_SEND_BATCH, NetTillerDTFxConstants.ACT_COMMAND_SEND_BATCH_NAME, NetTillerDTFxConstants.ACT_COMMAND_SEND_BATCH_VERSION, ChangesDevice: false),
		new(CONNECTION_TEST, NetTillerDTFxConstants.ACT_CONNECTION_TEST_NAME, NetTillerDTFxConstants.ACT_CONNECTION_TEST_VERSION, ChangesDevice: false),
		new(DEVICE_DETECT, NetTillerDTFxConstants.ACT_DEVICE_DETECT_NAME, NetTillerDTFxConstants.ACT_DEVICE_DETECT_VERSION, ChangesDevice: false),
		new(PORT_PROFILE, NetTillerDTFxConstants.ACT_PORT_PROFILE_NAME, NetTillerDTFxConstants.ACT_PORT_PROFILE_VERSION, ChangesDevice: false),
		new(CONFIG_SEND, NetTillerDTFxConstants.ACT_CONFIG_SEND_NAME, NetTillerDTFxConstants.ACT_CONFIG_SEND_VERSION, ChangesDevice: true),
		new(CONFIG_GET, NetTillerDTFxConstants.ACT_CONFIG_GET_NAME, NetTillerDTFxConstants.ACT_CONFIG_GET_VERSION, ChangesDevice: false),
		new(CONFIG_SAVE, NetTillerDTFxConstants.ACT_CONFIG_SAVE_NAME, NetTillerDTFxConstants.ACT_CONFIG_SAVE_VERSION, ChangesDevice: true),
		new(CONFIG_COMMIT, NetTillerDTFxConstants.ACT_CONFIG_COMMIT_NAME, NetTillerDTFxConstants.ACT_CONFIG_COMMIT_VERSION, ChangesDevice: true),
		new(FILE_UPLOAD, NetTillerDTFxConstants.ACT_FILE_UPLOAD_NAME, NetTillerDTFxConstants.ACT_FILE_UPLOAD_VERSION, ChangesDevice: false),
		new(FILE_DOWNLOAD, NetTillerDTFxConstants.ACT_FILE_DOWNLOAD_NAME, NetTillerDTFxConstants.ACT_FILE_DOWNLOAD_VERSION, ChangesDevice: false),
	];

	/// <summary>
	/// Finds the row of an operation.
	/// </summary>
	/// <param name="operation">The operation name.</param>
	/// <returns>The row, or <see langword="null"/> for a name that is not an operation of the activities (a test double, a future activity that has not been added to the catalog).</returns>
	public static OperationInfo? Find(string operation)
	{
		foreach (OperationInfo info in Catalog)
		{
			if (string.Equals(info.Operation, operation, StringComparison.Ordinal))
			{
				return info;
			}
		}

		return null;
	}

	/// <summary>
	/// One operation of the activities.
	/// </summary>
	/// <param name="Operation">The operation name.</param>
	/// <param name="ActivityName">The name of the activity (without a service key).</param>
	/// <param name="ActivityVersion">The version of the activity.</param>
	/// <param name="ChangesDevice">Whether the activity can change the configuration of the device, so that a failure of it says what is left on the device (see <see cref="NetTillerRollbackOutcome"/>).</param>
	internal sealed record OperationInfo(string Operation, string ActivityName, string ActivityVersion, bool ChangesDevice);
}
