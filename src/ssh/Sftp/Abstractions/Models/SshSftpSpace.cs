// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Ssh.Sftp.Models;

/// <summary>
/// The room of the file system a path lies in. A value that is not known is <see langword="null"/>.
/// </summary>
/// <remarks>
/// <para>
/// A quota of the user shows in the two values that are about the user. A file system gives 0 there when nothing is
/// left, and <see langword="null"/> when it does not know. The protocol has only 0, which stands for unknown: a server
/// sends it for both, and a client reports every 0 it receives as <see langword="null"/>. A client therefore cannot tell
/// a used up quota from an unknown one; a write that does not fit fails with its status.
/// </para>
/// <para>
/// Specification: draft-ietf-secsh-filexfer-extensions-00 section 4.
/// </para>
/// </remarks>
public sealed class SshSftpSpace
{
	/// <summary>Gets the size of the file system.</summary>
	/// <value>In bytes.</value>
	public ulong? BytesOnDevice { get; init; }

	/// <summary>Gets the free room of the file system.</summary>
	/// <value>In bytes.</value>
	public ulong? UnusedBytesOnDevice { get; init; }

	/// <summary>Gets the room the user can have in all.</summary>
	/// <value>In bytes.</value>
	public ulong? BytesAvailableToUser { get; init; }

	/// <summary>Gets the room the user has left.</summary>
	/// <value>In bytes.</value>
	public ulong? UnusedBytesAvailableToUser { get; init; }

	/// <summary>Gets the size of the unit room is given out in.</summary>
	/// <value>In bytes.</value>
	public uint? BytesPerAllocationUnit { get; init; }
}
