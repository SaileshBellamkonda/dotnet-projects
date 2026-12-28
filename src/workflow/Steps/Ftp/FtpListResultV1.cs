// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Workflow.Steps.Ftp;

/// <summary>Represents the entries of a folder of an FTPS server.</summary>
/// <param name="Entries">The entries, in the order of the server.</param>
/// <param name="Truncated">Whether entries were left out because of a limit.</param>
public record FtpListResultV1(
	IReadOnlyList<FtpEntryV1> Entries,
	bool Truncated) : BaseResult;
