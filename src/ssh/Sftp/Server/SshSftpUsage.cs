// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Ssh.Sftp.Server;

/// <summary>
/// An amount of what a quota limits.
/// </summary>
/// <remarks>
/// <para>
/// Specification: none (GoldBull design).
/// </para>
/// </remarks>
/// <param name="Bytes">A number of bytes; negative in a change that frees them.</param>
/// <param name="Files">A number of files, links and folders; negative in a change that removes them.</param>
public readonly record struct SshSftpUsage(long Bytes, long Files);
