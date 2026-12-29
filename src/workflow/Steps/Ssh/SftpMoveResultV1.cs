// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Workflow.Steps.Ssh;

/// <summary>The result of <c>Sftp/Move</c>.</summary>
/// <param name="Destination">The destination of the request.</param>
/// <param name="AlreadyDone">Whether nothing was moved: the source was gone and a file was at the destination, or both paths name one file.</param>
public record SftpMoveResultV1(
	string Destination,
	bool AlreadyDone) : BaseResult;
