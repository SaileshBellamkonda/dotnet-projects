// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Workflow.Steps.Ftp;

/// <summary>Represents what a path of an FTPS server leads to.</summary>
/// <param name="Exists">Whether something is there.</param>
/// <param name="IsDirectory">Whether it is a folder.</param>
/// <param name="Size">The size in bytes of a file.</param>
/// <param name="ModifiedAt">
/// When it was last written, or <see langword="null"/> when nothing is there or the server gives no exact time.
/// </param>
public record FtpExistsResultV1(
	bool Exists,
	bool IsDirectory = false,
	long Size = 0,
	DateTimeOffset? ModifiedAt = null) : BaseResult;
