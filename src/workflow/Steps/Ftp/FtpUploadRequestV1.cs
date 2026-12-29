// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Workflow.Steps.Ftp;

/// <summary>Represents a request to upload a file to an FTPS server.</summary>
/// <param name="Connection">The name of a connection of type <c>ftp</c>.</param>
/// <param name="RemotePath">The destination path on the server.</param>
/// <param name="LocalPath">The source file on the worker, below an allowed folder. Excludes <paramref name="InlineContentBase64"/>.</param>
/// <param name="InlineContentBase64">The content to upload, base64 encoded. Excludes <paramref name="LocalPath"/>.</param>
/// <param name="Overwrite">Whether an existing file at <paramref name="RemotePath"/> may be replaced.</param>
/// <remarks>
/// Exactly one of <paramref name="LocalPath"/> and <paramref name="InlineContentBase64"/> is set. Inline content is kept in the workflow history
/// and bounded by <see cref="FtpStepOptions.MaxInlineBytes"/>.
/// </remarks>
public record FtpUploadRequestV1(
	[ConnectionName("ftp")] string Connection,
	string RemotePath,
	string? LocalPath = null,
	string? InlineContentBase64 = null,
	bool Overwrite = true
	) : BaseInput
{
	/// <summary>Gets or sets whether the missing folders above <see cref="RemotePath"/> are created first.</summary>
	/// <value><see langword="false"/> by default.</value>
	public bool CreateRemoteDirectory { get; init; }

	/// <summary>Gets or sets whether the SHA-256 digest of the content is returned.</summary>
	/// <value><see langword="false"/> by default.</value>
	public bool ComputeSha256 { get; init; }
}
