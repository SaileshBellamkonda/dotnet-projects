// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Workflow.Steps.Internal;

/// <summary>
/// Defines the bounded operation names used as the <c>operation</c> metric tag and in instrument names, and ties each to the step it runs.
/// </summary>
/// <remarks>
/// <para>
/// The names are the keys of the instruments <c>step.nettiller.&lt;operation&gt;.runs</c>, <c>.failures</c>, <c>.active</c> and <c>.duration</c> and the <c>operation</c> attribute of the wrapper span, so
/// they stay a closed list: one entry per step of <see cref="INetTillerCommandSteps"/>, <see cref="INetTillerConfigSteps"/> and <see cref="INetTillerFileSteps"/>.
/// <see cref="Catalog"/> is that list with the step name and version of each (the <c>STEP_*</c> constants of <see cref="NetTillerWorkflowConstants"/>), which the wrapper span carries as attributes.
/// </para>
/// </remarks>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores are required by the repository's constant naming convention.")]
internal static class NetTillerOperations
{
	/// <summary>The operation of <see cref="INetTillerCommandSteps.SendCommandV2Async"/>.</summary>
	public const string COMMAND_SEND = "command.send";

	/// <summary>The operation of <see cref="INetTillerCommandSteps.SendCommandsV2Async"/>.</summary>
	public const string COMMAND_SEND_BATCH = "command.send_batch";

	/// <summary>The operation of <see cref="INetTillerCommandSteps.TestConnectionV2Async"/>.</summary>
	public const string CONNECTION_TEST = "connection.test";

	/// <summary>The operation of <see cref="INetTillerCommandSteps.DetectDeviceTypeV2Async"/>.</summary>
	public const string DEVICE_DETECT = "device.detect";

	/// <summary>The operation of <see cref="INetTillerCommandSteps.GetPortProfileV2Async"/>.</summary>
	public const string PORT_PROFILE = "port.profile";

	/// <summary>The operation of <see cref="INetTillerConfigSteps.SendConfigV2Async"/>.</summary>
	public const string CONFIG_SEND = "config.send";

	/// <summary>The operation of <see cref="INetTillerConfigSteps.GetConfigV2Async"/>.</summary>
	public const string CONFIG_GET = "config.get";

	/// <summary>The operation of <see cref="INetTillerConfigSteps.SaveConfigV2Async"/>.</summary>
	public const string CONFIG_SAVE = "config.save";

	/// <summary>The operation of <see cref="INetTillerConfigSteps.CommitConfigV2Async"/>.</summary>
	public const string CONFIG_COMMIT = "config.commit";

	/// <summary>The operation of <see cref="INetTillerFileSteps.UploadFileV2Async"/>.</summary>
	public const string FILE_UPLOAD = "file.upload";

	/// <summary>The operation of <see cref="INetTillerFileSteps.DownloadFileV2Async"/>.</summary>
	public const string FILE_DOWNLOAD = "file.download";

	/// <summary>
	/// Gets every operation with the name and version of its step and whether it can change the device.
	/// </summary>
	/// <value>One row per operation, in the order of the step interfaces.</value>
	public static IReadOnlyList<OperationInfo> Catalog { get; } =
	[
		new(COMMAND_SEND, NetTillerWorkflowConstants.STEP_COMMAND_SEND_NAME, NetTillerWorkflowConstants.STEP_COMMAND_SEND_VERSION, ChangesDevice: false),
		new(COMMAND_SEND_BATCH, NetTillerWorkflowConstants.STEP_COMMAND_SEND_BATCH_NAME, NetTillerWorkflowConstants.STEP_COMMAND_SEND_BATCH_VERSION, ChangesDevice: false),
		new(CONNECTION_TEST, NetTillerWorkflowConstants.STEP_CONNECTION_TEST_NAME, NetTillerWorkflowConstants.STEP_CONNECTION_TEST_VERSION, ChangesDevice: false),
		new(DEVICE_DETECT, NetTillerWorkflowConstants.STEP_DEVICE_DETECT_NAME, NetTillerWorkflowConstants.STEP_DEVICE_DETECT_VERSION, ChangesDevice: false),
		new(PORT_PROFILE, NetTillerWorkflowConstants.STEP_PORT_PROFILE_NAME, NetTillerWorkflowConstants.STEP_PORT_PROFILE_VERSION, ChangesDevice: false),
		new(CONFIG_SEND, NetTillerWorkflowConstants.STEP_CONFIG_SEND_NAME, NetTillerWorkflowConstants.STEP_CONFIG_SEND_VERSION, ChangesDevice: true),
		new(CONFIG_GET, NetTillerWorkflowConstants.STEP_CONFIG_GET_NAME, NetTillerWorkflowConstants.STEP_CONFIG_GET_VERSION, ChangesDevice: false),
		new(CONFIG_SAVE, NetTillerWorkflowConstants.STEP_CONFIG_SAVE_NAME, NetTillerWorkflowConstants.STEP_CONFIG_SAVE_VERSION, ChangesDevice: true),
		new(CONFIG_COMMIT, NetTillerWorkflowConstants.STEP_CONFIG_COMMIT_NAME, NetTillerWorkflowConstants.STEP_CONFIG_COMMIT_VERSION, ChangesDevice: true),
		new(FILE_UPLOAD, NetTillerWorkflowConstants.STEP_FILE_UPLOAD_NAME, NetTillerWorkflowConstants.STEP_FILE_UPLOAD_VERSION, ChangesDevice: false),
		new(FILE_DOWNLOAD, NetTillerWorkflowConstants.STEP_FILE_DOWNLOAD_NAME, NetTillerWorkflowConstants.STEP_FILE_DOWNLOAD_VERSION, ChangesDevice: false),
	];

	/// <summary>
	/// Finds the row of an operation.
	/// </summary>
	/// <param name="operation">The operation name.</param>
	/// <returns>The row, or <see langword="null"/> for a name that is not an operation of the steps (a test double, a future step that has not been added to the catalog).</returns>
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
	/// One operation of the steps.
	/// </summary>
	/// <param name="Operation">The operation name.</param>
	/// <param name="StepName">The name of the step (without a service key).</param>
	/// <param name="StepVersion">The version of the step.</param>
	/// <param name="ChangesDevice">Whether the step can change the configuration of the device, so that a failure of it says what is left on the device (see <see cref="NetTillerRollbackOutcome"/>).</param>
	internal sealed record OperationInfo(string Operation, string StepName, string StepVersion, bool ChangesDevice);
}
