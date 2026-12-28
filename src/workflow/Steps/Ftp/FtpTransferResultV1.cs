// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Workflow.Steps.Ftp;

/// <summary>Represents the result of an FTPS file transfer.</summary>
/// <param name="RemotePath">The path on the server.</param>
/// <param name="LocalPath">The file on the worker, or <see langword="null"/> for an inline transfer.</param>
/// <param name="ByteCount">The number of bytes transferred.</param>
/// <param name="Sha256">The uppercase hexadecimal SHA-256 digest, or <see langword="null"/> when not asked for.</param>
/// <param name="ContentBase64">The content of an inline download, or <see langword="null"/>.</param>
/// <param name="Duration">The time the transfer took.</param>
public record FtpTransferResultV1(
	string RemotePath,
	string? LocalPath = null,
	long ByteCount = 0,
	string? Sha256 = null,
	string? ContentBase64 = null,
	TimeSpan Duration = default
	) : BaseResult;
