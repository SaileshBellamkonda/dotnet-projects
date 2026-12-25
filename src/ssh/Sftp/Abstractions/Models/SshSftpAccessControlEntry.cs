// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Ssh.Sftp.Models;

/// <summary>
/// One entry of an access control list.
/// </summary>
/// <param name="Type">Allow, deny, audit or alarm, as the protocol encodes it.</param>
/// <param name="Flags">The entry's flags.</param>
/// <param name="Mask">What the entry is about.</param>
/// <param name="Who">Whom it is about.</param>
/// <remarks>
/// <para>
/// Specification: draft-ietf-secsh-filexfer-13 section 7.8.
/// </para>
/// </remarks>
public readonly record struct SshSftpAccessControlEntry(uint Type, uint Flags, uint Mask, string Who);
