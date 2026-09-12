// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.DTFx;

/// <summary>
/// Defines file transfer activity methods for network devices in DTFx orchestrations.
/// </summary>
/// <remarks>
/// <para>
/// Provides file upload and download over SCP, using the same connection target and credential resolution as
/// <see cref="INetTillerCommandActivities"/>. Transfers stream between the device and a path on the worker's file
/// system, keeping file content out of the DTFx orchestration history; an inline, hard-capped base64 escape hatch is
/// available for small uploads. See <see cref="DeviceFileUploadRequestV2"/> and <see cref="DeviceFileDownloadRequestV2"/>
/// for the exact contract.
/// </para>
/// <para>
/// When registered with a service key, the runtime activity name is prefixed with that key (for example,
/// <c>"prod-core/NetTiller/File/Upload"</c>), matching the registration described on <see cref="INetTillerCommandActivities"/>.
/// </para>
/// </remarks>
/// <seealso cref="INetTillerCommandActivities"/>
/// <seealso cref="DeviceFileTransferResultV2"/>
public interface INetTillerFileActivities
{
	/// <summary>
	/// Uploads a file to a network device.
	/// </summary>
	/// <param name="request">The upload request, specifying the source content and destination path.</param>
	/// <returns>
	/// A <see cref="Task{TResult}"/> representing the asynchronous operation that returns a
	/// <see cref="DeviceFileTransferResultV2"/> describing the completed transfer.
	/// </returns>
	[Activity(Name = NetTillerDTFxConstants.ACT_FILE_UPLOAD_NAME, Version = NetTillerDTFxConstants.ACT_FILE_UPLOAD_VERSION)]
	Task<DeviceFileTransferResultV2> UploadFileV2Async(DeviceFileUploadRequestV2 request);

	/// <summary>
	/// Downloads a file from a network device.
	/// </summary>
	/// <param name="request">The download request, specifying the source path on the device and the destination path.</param>
	/// <returns>
	/// A <see cref="Task{TResult}"/> representing the asynchronous operation that returns a
	/// <see cref="DeviceFileTransferResultV2"/> describing the completed transfer.
	/// </returns>
	[Activity(Name = NetTillerDTFxConstants.ACT_FILE_DOWNLOAD_NAME, Version = NetTillerDTFxConstants.ACT_FILE_DOWNLOAD_VERSION)]
	Task<DeviceFileTransferResultV2> DownloadFileV2Async(DeviceFileDownloadRequestV2 request);
}
