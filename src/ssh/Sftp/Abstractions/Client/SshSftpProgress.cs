// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Ssh.Sftp.Client;

/// <summary>
/// How far the transfer of one file is.
/// </summary>
/// <param name="RemotePath">The file on the server.</param>
/// <param name="TransferredBytes">
/// The length confirmed from the start of the file without a gap, a resumed part included.
/// </param>
/// <param name="TotalBytes">The length of the source, or <see langword="null"/> when it is not known.</param>
/// <remarks>
/// <para>
/// Specification: none (GoldBull design).
/// </para>
/// </remarks>
public readonly record struct SshSftpProgress(string RemotePath, long TransferredBytes, long? TotalBytes);
