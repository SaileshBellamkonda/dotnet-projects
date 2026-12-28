// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Workflow.Steps.Ssh;

/// <summary>The result of <c>Sftp/Exists</c>.</summary>
/// <param name="Exists">Whether the path leads to something. A link that leads nowhere does not count.</param>
/// <param name="IsDirectory">Whether it is a folder, also when the path is a link to one.</param>
/// <param name="Size">The size in bytes of a file; 0 for a folder and when nothing is there.</param>
/// <param name="ModifiedAt">When it was last written, in UTC, or <see langword="null"/> when nothing is there.</param>
public record SftpExistsResultV1(
	bool Exists,
	bool IsDirectory = false,
	long Size = 0,
	DateTimeOffset? ModifiedAt = null) : BaseResult;
