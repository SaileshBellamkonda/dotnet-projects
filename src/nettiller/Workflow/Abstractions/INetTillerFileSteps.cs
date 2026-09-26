// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Workflow;

/// <summary>
/// Defines file transfer step methods for network devices in workflows.
/// </summary>
/// <remarks>
/// <para>
/// Provides file upload and download over SCP, using the same connection target and credential resolution as
/// <see cref="INetTillerCommandSteps"/>. Transfers stream between the device and a path on the worker's file
/// system, keeping file content out of the workflow history; an inline, hard-capped base64 escape hatch is
/// available for small uploads. See <see cref="DeviceFileUploadRequestV2"/> and <see cref="DeviceFileDownloadRequestV2"/>
/// for the exact contract.
/// </para>
/// <para>
/// When registered with a service key, the runtime step name is prefixed with that key (for example,
/// <c>"prod-core/NetTiller/File/Upload"</c>), matching the registration described on <see cref="INetTillerCommandSteps"/>.
/// </para>
/// </remarks>
/// <seealso cref="INetTillerCommandSteps"/>
/// <seealso cref="DeviceFileTransferResultV2"/>
public interface INetTillerFileSteps
{
	/// <summary>
	/// Uploads a file to a network device.
	/// </summary>
	/// <param name="request">The upload request, specifying the source content and destination path.</param>
	/// <param name="cancellationToken">A token to observe while waiting for the task to complete.</param>
	/// <returns>
	/// A <see cref="Task{TResult}"/> representing the asynchronous operation that returns a
	/// <see cref="DeviceFileTransferResultV2"/> describing the completed transfer.
	/// </returns>
	[Step(Name = NetTillerWorkflowConstants.STEP_FILE_UPLOAD_NAME, Version = NetTillerWorkflowConstants.STEP_FILE_UPLOAD_VERSION)]
	Task<DeviceFileTransferResultV2> UploadFileV2Async(DeviceFileUploadRequestV2 request, CancellationToken cancellationToken = default);

	/// <summary>
	/// Downloads a file from a network device.
	/// </summary>
	/// <param name="request">The download request, specifying the source path on the device and the destination path.</param>
	/// <param name="cancellationToken">A token to observe while waiting for the task to complete.</param>
	/// <returns>
	/// A <see cref="Task{TResult}"/> representing the asynchronous operation that returns a
	/// <see cref="DeviceFileTransferResultV2"/> describing the completed transfer.
	/// </returns>
	[Step(Name = NetTillerWorkflowConstants.STEP_FILE_DOWNLOAD_NAME, Version = NetTillerWorkflowConstants.STEP_FILE_DOWNLOAD_VERSION)]
	Task<DeviceFileTransferResultV2> DownloadFileV2Async(DeviceFileDownloadRequestV2 request, CancellationToken cancellationToken = default);
}
