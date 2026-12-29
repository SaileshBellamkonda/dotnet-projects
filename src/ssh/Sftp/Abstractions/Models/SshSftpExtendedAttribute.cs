// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Diagnostics.CodeAnalysis;

namespace GoldBull.Ssh.Sftp.Models;

/// <summary>
/// One attribute a vendor or a later document defines.
/// </summary>
/// <param name="Name">The name, <c>name@domain</c> unless the IETF defines it.</param>
/// <param name="Value">The value.</param>
/// <remarks>
/// <para>
/// Specification: draft-ietf-secsh-filexfer-02 section 5; draft-ietf-secsh-filexfer-13 section 7.14.
/// </para>
/// </remarks>
[SuppressMessage("Naming", "CA1711:Identifiers should not have incorrect suffix", Justification = "The protocol calls it an extended attribute; it is not a .NET attribute.")]
public readonly record struct SshSftpExtendedAttribute(string Name, ReadOnlyMemory<byte> Value);
