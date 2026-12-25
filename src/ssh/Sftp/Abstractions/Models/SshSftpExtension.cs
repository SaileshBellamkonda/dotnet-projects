// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Ssh.Sftp.Models;

/// <summary>
/// An extension a side announces when the session starts.
/// </summary>
/// <param name="Name">The name, <c>name@domain</c> unless the IETF defines it.</param>
/// <param name="Data">The data, whose meaning the extension defines.</param>
/// <remarks>
/// <para>
/// Specification: draft-ietf-secsh-filexfer-02 section 4; draft-ietf-secsh-filexfer-13 section 5.4.
/// </para>
/// </remarks>
public readonly record struct SshSftpExtension(string Name, ReadOnlyMemory<byte> Data);
