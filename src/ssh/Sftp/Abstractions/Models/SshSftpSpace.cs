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
/// A quota of the user shows in the two values that are about the user, and 0 there means that nothing is left. The
/// protocol sends 0 for an unknown value too, so a server sends 0 for <see langword="null"/> and a client reads a 0 it
/// receives as <see langword="null"/>.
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
