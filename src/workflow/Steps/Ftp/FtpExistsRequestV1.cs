// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Workflow.Steps.Ftp;

/// <summary>Represents a request to test a path of an FTPS server.</summary>
/// <param name="Connection">The name of a connection of type <c>ftp</c>.</param>
/// <param name="RemotePath">The path to look for.</param>
public record FtpExistsRequestV1(
	[ConnectionName("ftp")] string Connection,
	string RemotePath) : BaseInput;
