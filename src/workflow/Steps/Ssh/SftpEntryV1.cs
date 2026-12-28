// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Workflow.Steps.Ssh;

/// <summary>A file, folder or link found by <c>Sftp/List</c>.</summary>
/// <param name="Name">The name without the folder, as the server gave it.</param>
/// <param name="FullPath">The folder of the request joined with the names below it, usable as the remote path of another SFTP step.</param>
/// <param name="IsDirectory">Whether the entry is a folder. A link is not one, also when it leads to a folder.</param>
/// <param name="IsLink">Whether the entry is a symbolic link.</param>
/// <param name="Size">The size in bytes; 0 for a folder and for a link.</param>
/// <param name="ModifiedAt">When the entry was last written, in UTC, as the server reports it.</param>
public record SftpEntryV1(
	string Name,
	string FullPath,
	bool IsDirectory,
	bool IsLink,
	long Size,
	DateTimeOffset ModifiedAt);
