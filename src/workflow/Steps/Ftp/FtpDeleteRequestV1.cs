// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Workflow.Steps.Ftp;

/// <summary>Represents a request to delete a file, a link or a folder on an FTPS server.</summary>
/// <param name="Connection">The name of a connection of type <c>ftp</c>.</param>
/// <param name="RemotePath">What to delete.</param>
/// <param name="Recursive">Whether a folder is deleted with its content.</param>
/// <param name="IgnoreMissing">Whether the step succeeds when nothing is at the path.</param>
public record FtpDeleteRequestV1(
	[ConnectionName("ftp")] string Connection,
	string RemotePath,
	bool Recursive = false,
	bool IgnoreMissing = true) : BaseInput;
