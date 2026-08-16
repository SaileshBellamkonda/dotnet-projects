// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Workflow.Steps.Ssh;

/// <summary>
/// Defines SFTP file transfer step methods for workflows.
/// </summary>
/// <remarks>
/// <para>
/// Provides file upload and download over SFTP, using the same connection target and credential resolution as
/// <see cref="ISshSteps"/>. The primary transfer path streams directly between the remote host and a path on the
/// worker's filesystem, keeping file content out of the workflow history; an inline, hard-capped base64 escape
/// hatch is available for small payloads. See <see cref="SftpUploadRequestV1"/> and
/// <see cref="SftpDownloadRequestV1"/> for the exact contract.
/// </para>
/// <para>
/// When registered with a service key, the runtime step name is prefixed with that key (for example,
/// <c>"Jumpbox/Sftp/Upload"</c>), matching the registration described on <see cref="ISshSteps"/>.
/// </para>
/// </remarks>
/// <seealso cref="ISshSteps"/>
/// <seealso cref="SftpTransferResultV1"/>
public interface ISftpSteps
{
	/// <summary>
	/// Uploads a file to a remote host over SFTP.
	/// </summary>
	/// <param name="request">The upload request, specifying the source content and destination path.</param>
	/// <param name="cancellationToken">A <see cref="CancellationToken"/> to observe while waiting for the task to complete.</param>
	/// <returns>
	/// A <see cref="Task{TResult}"/> representing the asynchronous operation that returns an
	/// <see cref="SftpTransferResultV1"/> describing the completed transfer.
	/// </returns>
	[Step(Name = "Sftp/Upload", Version = "V1")]
	Task<SftpTransferResultV1> UploadV1Async(SftpUploadRequestV1 request, CancellationToken cancellationToken = default);

	/// <summary>
	/// Downloads a file from a remote host over SFTP.
	/// </summary>
	/// <param name="request">The download request, specifying the source path and destination.</param>
	/// <param name="cancellationToken">A <see cref="CancellationToken"/> to observe while waiting for the task to complete.</param>
	/// <returns>
	/// A <see cref="Task{TResult}"/> representing the asynchronous operation that returns an
	/// <see cref="SftpTransferResultV1"/> describing the completed transfer.
	/// </returns>
	[Step(Name = "Sftp/Download", Version = "V1")]
	Task<SftpTransferResultV1> DownloadV1Async(SftpDownloadRequestV1 request, CancellationToken cancellationToken = default);
}
