// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Ssh.Sftp.Server;

/// <summary>A file system that says beforehand what it does, for what <c>VERSION</c> announces.</summary>
/// <remarks>
/// <para>
/// Specification: draft-ietf-secsh-filexfer-05 section 4.4; draft-ietf-secsh-filexfer-13 section 5.4.
/// </para>
/// </remarks>
internal interface ISshSftpDeclaredSupport
{
	SshSftpSupport Support { get; }
}

/// <summary>What of a request a file system carries out, in the terms of <c>supported2</c>.</summary>
/// <remarks>
/// <para>
/// Bit n of a lock vector stands for the four lock flags that read as n when shifted down to the lowest bits.
/// </para>
/// <para>
/// Specification: draft-ietf-secsh-filexfer-13 section 5.4.
/// </para>
/// </remarks>
/// <param name="AttributeFlags">The attributes that can be set, as the flags of an <c>ATTRS</c>.</param>
/// <param name="AttributeBits">The attribute bits that can be set.</param>
/// <param name="OpenOptions">The terms of an open it keeps, the locks apart.</param>
/// <param name="OpenLocks">The combinations of lock flags an open takes.</param>
/// <param name="Locks">The combinations of lock flags <c>BLOCK</c> takes.</param>
internal sealed record SshSftpSupport(uint AttributeFlags, uint AttributeBits, SshSftpOpenOptions OpenOptions, ushort OpenLocks, ushort Locks);
