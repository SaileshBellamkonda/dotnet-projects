// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Workflow.Steps.Ftp;

/// <summary>Represents the result of a move on an FTPS server.</summary>
/// <param name="Destination">The path the file has now.</param>
/// <param name="AlreadyDone">Whether the source was gone and a file was already at the destination.</param>
public record FtpMoveResultV1(
	string Destination,
	bool AlreadyDone) : BaseResult;
