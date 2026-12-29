// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Workflow.Steps.Ssh;

/// <summary>
/// Represents a request to download a file from a remote host over SFTP.
/// </summary>
/// <param name="RemotePath">The source path on the remote host.</param>
/// <param name="LocalPath">The destination file path on the worker's filesystem. Mutually exclusive with <paramref name="ReturnInlineContent"/>.</param>
/// <param name="ReturnInlineContent">Whether to return the file content inline, base64-encoded. Mutually exclusive with <paramref name="LocalPath"/>.</param>
/// <param name="Connection">Optional per-request override of the connection target. <see langword="null"/> to use the configured target.</param>
/// <remarks>
/// <para>
/// Exactly one of <paramref name="LocalPath"/> or <paramref name="ReturnInlineContent"/> must be set. Prefer
/// <paramref name="LocalPath"/>: the workflow engine persists step inputs and results as JSON in the workflow
/// instance store, so inline content is retained there indefinitely and re-read on every workflow replay. When
/// <paramref name="ReturnInlineContent"/> is set, the remote file size is checked against the worker's configured
/// maximum inline transfer size before any bytes are buffered, and the request fails if the file is too large.
/// </para>
/// <para>
/// <paramref name="LocalPath"/> refers to the filesystem of whichever worker executes this step. If uploads and
/// downloads for the same file run on different workers, they will not see the same local file unless the workers
/// share a mount, UNC path, or volume.
/// </para>
/// </remarks>
/// <seealso cref="SftpUploadRequestV1"/>
/// <seealso cref="SftpTransferResultV1"/>
public record SftpDownloadRequestV1(
	string RemotePath,
	string? LocalPath = null,
	bool ReturnInlineContent = false,
	SshConnectionOverrideV1? Connection = null
	) : BaseInput
{
	/// <summary>
	/// Gets or sets whether an existing file at <see cref="LocalPath"/> may be overwritten.
	/// </summary>
	/// <value>
	/// <see langword="true"/> to overwrite an existing local file, which keeps its permission bits; otherwise, <see langword="false"/>.
	/// Defaults to <see langword="true"/>.
	/// </value>
	public bool Overwrite { get; init; } = true;

	/// <summary>
	/// Gets or sets whether a SHA-256 hash of the downloaded content is computed and returned.
	/// </summary>
	/// <value>
	/// <see langword="true"/> to compute and return <see cref="SftpTransferResultV1.Sha256"/>; otherwise,
	/// <see langword="false"/>. Defaults to <see langword="false"/> because computing the hash requires a second
	/// read of the downloaded file.
	/// </value>
	public bool ComputeSha256 { get; init; }
}
