// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.DTFx;

/// <summary>
/// Represents the result of a file transfer to or from a network device.
/// </summary>
/// <param name="RemotePath">The path on the device.</param>
/// <param name="LocalPath">The path on the worker's file system, or <see langword="null"/> for an inline upload.</param>
/// <param name="ByteCount">The number of bytes transferred.</param>
/// <param name="Sha256">The hexadecimal SHA-256 hash of the transferred file as reported by the device layer, or <see langword="null"/> if not computed.</param>
/// <param name="Verified"><see langword="true"/> if the hash was verified against the device's copy.</param>
/// <param name="Skipped"><see langword="true"/> if the transfer was not needed because the destination was already identical.</param>
/// <param name="Duration">The wall-clock time the transfer took.</param>
/// <remarks>
/// <para>
/// Returned by both file activities, <c>NetTiller/File/Upload</c> and <c>NetTiller/File/Download</c> (<see cref="INetTillerFileActivities"/>). It describes the transfer
/// only and carries no file content, which keeps content out of the DTFx orchestration history. <see cref="LocalPath"/> is a path on the worker's file system, and
/// <see langword="null"/> for an inline upload. <see cref="Sha256"/> is the hash the device layer reports, in upper-case hexadecimal.
/// </para>
/// </remarks>
/// <seealso cref="DeviceFileUploadRequestV2"/>
/// <seealso cref="DeviceFileDownloadRequestV2"/>
public sealed record DeviceFileTransferResultV2(
	string RemotePath,
	string? LocalPath,
	long ByteCount,
	string? Sha256 = null,
	bool Verified = false,
	bool Skipped = false,
	TimeSpan Duration = default
	) : BaseResult;
