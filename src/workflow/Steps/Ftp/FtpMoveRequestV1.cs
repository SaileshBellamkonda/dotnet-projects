// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Workflow.Steps.Ftp;

/// <summary>Represents a request to move or rename a file on an FTPS server.</summary>
/// <param name="Connection">The name of a connection of type <c>ftp</c>.</param>
/// <param name="Source">The file to move.</param>
/// <param name="Destination">Its new path.</param>
/// <param name="Overwrite">Whether a file or a link at <paramref name="Destination"/> may be replaced.</param>
public record FtpMoveRequestV1(
	[ConnectionName("ftp")] string Connection,
	string Source,
	string Destination,
	bool Overwrite = false) : BaseInput;
