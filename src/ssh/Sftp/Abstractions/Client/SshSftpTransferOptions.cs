// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Ssh.Sftp.Client;

/// <summary>
/// The terms of one transfer.
/// </summary>
/// <remarks>
/// <para>
/// Specification: none (GoldBull design).
/// </para>
/// </remarks>
public sealed record SshSftpTransferOptions
{
	/// <summary>Gets a value that indicates whether a partial target is continued.</summary>
	/// <value><see langword="false"/> by default.</value>
	public bool Resume { get; init; }

	/// <summary>Gets a value that indicates whether a folder transfer follows symbolic links.</summary>
	/// <value><see langword="false"/> by default: a link is skipped.</value>
	public bool FollowLinks { get; init; }
}
