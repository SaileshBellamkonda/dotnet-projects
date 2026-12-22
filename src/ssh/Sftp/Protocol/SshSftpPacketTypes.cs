// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Diagnostics.CodeAnalysis;

namespace GoldBull.Ssh.Sftp.Protocol;

/// <summary>
/// The numbers of the SFTP packet types.
/// </summary>
/// <remarks>
/// <para>
/// <c>LINK</c>, <c>BLOCK</c> and <c>UNBLOCK</c> belong to version 6, and <c>SYMLINK</c> to the versions before it. The
/// numbers 210 to 255 are for extensions.
/// </para>
/// <para>
/// Specification: draft-ietf-secsh-filexfer-13 section 4.3.
/// </para>
/// </remarks>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Public constants of this repository are upper case.")]
public static class SshSftpPacketTypes
{
	/// <summary>The first packet of a client.</summary>
	public const byte INIT = 1;

	/// <summary>The answer to <see cref="INIT"/>.</summary>
	public const byte VERSION = 2;

	/// <summary>Opens a file.</summary>
	public const byte OPEN = 3;

	/// <summary>Closes a handle.</summary>
	public const byte CLOSE = 4;

	/// <summary>Reads from a file.</summary>
	public const byte READ = 5;

	/// <summary>Writes to a file.</summary>
	public const byte WRITE = 6;

	/// <summary>Gets the attributes of a path without following a last link.</summary>
	public const byte LSTAT = 7;

	/// <summary>Gets the attributes of an open file.</summary>
	public const byte FSTAT = 8;

	/// <summary>Sets the attributes of a path.</summary>
	public const byte SETSTAT = 9;

	/// <summary>Sets the attributes of an open file.</summary>
	public const byte FSETSTAT = 10;

	/// <summary>Opens a folder.</summary>
	public const byte OPENDIR = 11;

	/// <summary>Reads the next entries of a folder.</summary>
	public const byte READDIR = 12;

	/// <summary>Removes a file.</summary>
	public const byte REMOVE = 13;

	/// <summary>Makes a folder.</summary>
	public const byte MKDIR = 14;

	/// <summary>Removes a folder.</summary>
	public const byte RMDIR = 15;

	/// <summary>Gets the absolute name of a path.</summary>
	public const byte REALPATH = 16;

	/// <summary>Gets the attributes of a path.</summary>
	public const byte STAT = 17;

	/// <summary>Renames a path.</summary>
	public const byte RENAME = 18;

	/// <summary>Reads what a link points to.</summary>
	public const byte READLINK = 19;

	/// <summary>Makes a symbolic link.</summary>
	public const byte SYMLINK = 20;

	/// <summary>Makes a hard or symbolic link.</summary>
	public const byte LINK = 21;

	/// <summary>Locks a range of a file.</summary>
	public const byte BLOCK = 22;

	/// <summary>Releases a locked range.</summary>
	public const byte UNBLOCK = 23;

	/// <summary>A status reply.</summary>
	public const byte STATUS = 101;

	/// <summary>A handle reply.</summary>
	public const byte HANDLE = 102;

	/// <summary>A data reply.</summary>
	public const byte DATA = 103;

	/// <summary>A names reply.</summary>
	public const byte NAME = 104;

	/// <summary>An attributes reply.</summary>
	public const byte ATTRS = 105;

	/// <summary>A request of an extension.</summary>
	public const byte EXTENDED = 200;

	/// <summary>A reply of an extension.</summary>
	public const byte EXTENDED_REPLY = 201;
}
