// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Workflow.Steps.Ftp;

/// <summary>Represents a request to download a file from an FTPS server.</summary>
/// <param name="Connection">The name of a connection of type <c>ftp</c>.</param>
/// <param name="RemotePath">The source path on the server.</param>
/// <param name="LocalPath">The destination file on the worker, below an allowed folder. Excludes <paramref name="ReturnInlineContent"/>.</param>
/// <param name="ReturnInlineContent">Whether to return the content base64 encoded. Excludes <paramref name="LocalPath"/>.</param>
/// <remarks>
/// Exactly one of <paramref name="LocalPath"/> and <paramref name="ReturnInlineContent"/> is set. Inline content is kept in the workflow history
/// and bounded by <see cref="FtpStepOptions.MaxInlineBytes"/>.
/// </remarks>
public record FtpDownloadRequestV1(
	[ConnectionName("ftp")] string Connection,
	string RemotePath,
	string? LocalPath = null,
	bool ReturnInlineContent = false
	) : BaseInput
{
	/// <summary>Gets or sets whether an existing file at <see cref="LocalPath"/> may be replaced.</summary>
	/// <value><see langword="true"/> by default. A replaced file keeps its permission bits.</value>
	public bool Overwrite { get; init; } = true;

	/// <summary>Gets or sets whether the SHA-256 digest of the content is returned.</summary>
	/// <value><see langword="false"/> by default.</value>
	public bool ComputeSha256 { get; init; }
}
