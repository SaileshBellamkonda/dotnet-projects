// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Workflow.Steps.Ssh;

/// <summary>The input of <c>Sftp/Move</c>.</summary>
/// <param name="Source">The file to move. A link is refused.</param>
/// <param name="Destination">The new path of the file. Its folder has to exist.</param>
/// <param name="Overwrite">Whether a file or a link at the destination may be replaced. A link is replaced itself, never what it leads to.</param>
/// <param name="Connection">Optional per-request override of the connection target. <see langword="null"/> to use the configured target.</param>
public record SftpMoveRequestV1(
	string Source,
	string Destination,
	bool Overwrite = false,
	SshConnectionOverrideV1? Connection = null) : BaseInput;
