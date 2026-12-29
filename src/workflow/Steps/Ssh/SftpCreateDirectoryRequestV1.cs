// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Workflow.Steps.Ssh;

/// <summary>The input of <c>Sftp/CreateDirectory</c>.</summary>
/// <param name="RemotePath">The folder to create, with the folders above it that are missing.</param>
/// <param name="Connection">Optional per-request override of the connection target. <see langword="null"/> to use the configured target.</param>
public record SftpCreateDirectoryRequestV1(
	string RemotePath,
	SshConnectionOverrideV1? Connection = null) : BaseInput;
