// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Workflow.Steps.Ssh;

/// <summary>The input of <c>Sftp/Delete</c>.</summary>
/// <param name="RemotePath">The file, link or folder to delete. A link is deleted itself, never what it leads to.</param>
/// <param name="Recursive">Whether a folder is deleted with its content, up to <see cref="SshOptions.MaxDeleteEntries"/> entries.</param>
/// <param name="IgnoreMissing">Whether a path that does not exist is a success.</param>
/// <param name="Connection">Optional per-request override of the connection target. <see langword="null"/> to use the configured target.</param>
public record SftpDeleteRequestV1(
	string RemotePath,
	bool Recursive = false,
	bool IgnoreMissing = true,
	SshConnectionOverrideV1? Connection = null) : BaseInput;
