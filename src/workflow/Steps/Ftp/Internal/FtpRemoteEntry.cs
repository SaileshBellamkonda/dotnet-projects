// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Workflow.Steps.Ftp.Internal;

/// <summary>One entry as a server described it.</summary>
/// <param name="Name">The name in its folder.</param>
/// <param name="IsDirectory">Whether it is a folder.</param>
/// <param name="IsLink">Whether it is a symbolic link.</param>
/// <param name="Size">The size in bytes.</param>
/// <param name="ModifiedUtc">When it was last written, in UTC, or <see langword="null"/> when the server gave no exact time.</param>
internal sealed record FtpRemoteEntry(
	string Name,
	bool IsDirectory,
	bool IsLink,
	long Size,
	DateTime? ModifiedUtc);
