// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Workflow.Steps.Ssh;

/// <summary>The input of <c>Sftp/List</c>.</summary>
/// <param name="RemotePath">The folder to list on the remote host.</param>
/// <param name="Pattern">A pattern for the names, with <c>*</c> and <c>?</c>, matched with case; every name when <see langword="null"/>.</param>
/// <param name="Recursive">Whether sub folders are listed too. Links to folders are not followed.</param>
/// <param name="MaxEntries">The most entries to return, capped at <see cref="SshOptions.MaxListEntries"/>.</param>
/// <param name="Connection">Optional per-request override of the connection target. <see langword="null"/> to use the configured target.</param>
public record SftpListRequestV1(
	string RemotePath,
	string? Pattern = null,
	bool Recursive = false,
	int? MaxEntries = null,
	SshConnectionOverrideV1? Connection = null) : BaseInput;
