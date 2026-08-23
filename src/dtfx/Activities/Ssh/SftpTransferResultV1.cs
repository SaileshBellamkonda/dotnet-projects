// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.DTFx.Activities.Ssh;

/// <summary>
/// Represents the result of an SFTP file transfer.
/// </summary>
/// <param name="RemotePath">The remote path that was uploaded to or downloaded from.</param>
/// <param name="LocalPath">The local path that was read from or written to, or <see langword="null"/> if an inline transfer was used.</param>
/// <param name="ByteCount">The number of bytes transferred.</param>
/// <param name="Sha256">The uppercase hexadecimal SHA-256 hash of the transferred content, or <see langword="null"/> if not requested.</param>
/// <param name="ContentBase64">The transferred content, base64-encoded, or <see langword="null"/> unless an inline transfer was used.</param>
/// <param name="Duration">The wall-clock time the transfer took.</param>
/// <remarks>
/// The primary transfer path never populates <see cref="ContentBase64"/>: it streams directly between the remote
/// host and <see cref="LocalPath"/> on the worker's filesystem, so the DTFx orchestration history records only
/// <see cref="ByteCount"/> and the paths involved, never file bytes.
/// </remarks>
/// <seealso cref="SftpUploadRequestV1"/>
/// <seealso cref="SftpDownloadRequestV1"/>
public record SftpTransferResultV1(
	string RemotePath,
	string? LocalPath = null,
	long ByteCount = 0,
	string? Sha256 = null,
	string? ContentBase64 = null,
	TimeSpan Duration = default
	) : BaseResult;
