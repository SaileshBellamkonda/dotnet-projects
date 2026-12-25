// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Ssh.Sftp.Models;

/// <summary>
/// One name of a folder with its attributes.
/// </summary>
/// <param name="Name">The name without any path.</param>
/// <param name="Attributes">Its attributes; a link is described as a link.</param>
/// <remarks>
/// <para>
/// Specification: draft-ietf-secsh-filexfer-02 section 7; draft-ietf-secsh-filexfer-13 section 9.4.
/// </para>
/// </remarks>
public readonly record struct SshSftpEntry(string Name, SshSftpAttributes Attributes);
