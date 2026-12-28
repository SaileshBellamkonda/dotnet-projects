// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Workflow.Steps.Ftp;

/// <summary>Represents one entry of a folder of an FTPS server.</summary>
/// <param name="Name">The name in its folder.</param>
/// <param name="FullPath">The path on the server.</param>
/// <param name="IsDirectory">Whether it is a folder.</param>
/// <param name="IsLink">Whether it is a symbolic link.</param>
/// <param name="Size">The size in bytes, 0 for a folder or a link.</param>
/// <param name="ModifiedAt">
/// When it was last written, or <see langword="null"/> when the server gives no exact time, as one without MLSD does.
/// </param>
public record FtpEntryV1(
	string Name,
	string FullPath,
	bool IsDirectory,
	bool IsLink,
	long Size,
	DateTimeOffset? ModifiedAt);
