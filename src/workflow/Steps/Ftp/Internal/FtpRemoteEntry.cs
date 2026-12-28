// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Workflow.Steps.Ftp.Internal;

/// <summary>One entry as a server described it.</summary>
/// <param name="Name">The last part of <paramref name="FullName"/>.</param>
/// <param name="FullName">The path on the server.</param>
/// <param name="IsDirectory">Whether it is a folder.</param>
/// <param name="IsLink">Whether it is a symbolic link.</param>
/// <param name="Size">The size in bytes.</param>
/// <param name="LastWriteTimeUtc">When it was last written, in UTC.</param>
internal sealed record FtpRemoteEntry(
	string Name,
	string FullName,
	bool IsDirectory,
	bool IsLink,
	long Size,
	DateTime LastWriteTimeUtc);
