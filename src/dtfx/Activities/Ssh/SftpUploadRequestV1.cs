// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.DTFx.Activities.Ssh;

/// <summary>
/// Represents a request to upload a file to a remote host over SFTP.
/// </summary>
/// <param name="RemotePath">The destination path on the remote host.</param>
/// <param name="LocalPath">The source file path on the worker's filesystem. Mutually exclusive with <paramref name="InlineContentBase64"/>.</param>
/// <param name="InlineContentBase64">The file content, base64-encoded, to upload inline. Mutually exclusive with <paramref name="LocalPath"/>.</param>
/// <param name="Overwrite">Whether an existing file at <paramref name="RemotePath"/> may be overwritten.</param>
/// <param name="Connection">Optional per-request override of the connection target. <see langword="null"/> to use the configured target.</param>
/// <remarks>
/// <para>
/// Exactly one of <paramref name="LocalPath"/> or <paramref name="InlineContentBase64"/> must be set. Prefer
/// <paramref name="LocalPath"/>: DTFx persists activity inputs and results as JSON in the orchestration instance
/// store, so inline content is retained there indefinitely and re-read on every orchestration replay. Inline content
/// is capped by the worker's configured maximum inline transfer size and is rejected before any bytes are decoded
/// if it would exceed that cap.
/// </para>
/// <para>
/// <paramref name="LocalPath"/> refers to the filesystem of whichever worker executes this activity. If uploads and
/// downloads for the same file run on different workers, they will not see the same local file unless the workers
/// share a mount, UNC path, or volume.
/// </para>
/// </remarks>
/// <seealso cref="SftpDownloadRequestV1"/>
/// <seealso cref="SftpTransferResultV1"/>
public record SftpUploadRequestV1(
	string RemotePath,
	string? LocalPath = null,
	string? InlineContentBase64 = null,
	bool Overwrite = true,
	SshConnectionOverrideV1? Connection = null
	) : BaseInput
{
	/// <summary>
	/// Gets or sets whether missing parent directories of <see cref="RemotePath"/> are created before uploading.
	/// </summary>
	/// <value><see langword="true"/> to create missing directories; otherwise, <see langword="false"/>.</value>
	public bool CreateRemoteDirectory { get; init; }

	/// <summary>
	/// Gets or sets whether a SHA-256 hash of the uploaded content is computed and returned.
	/// </summary>
	/// <value>
	/// <see langword="true"/> to compute and return <see cref="SftpTransferResultV1.Sha256"/>; otherwise,
	/// <see langword="false"/>. Defaults to <see langword="false"/> because computing the hash requires a second
	/// read of the local file.
	/// </value>
	public bool ComputeSha256 { get; init; }
}
