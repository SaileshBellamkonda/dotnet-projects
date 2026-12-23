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

	/// <summary>Gets how many files a folder transfer moves at once.</summary>
	/// <value>4 by default; at least 1. The requests of all of them share the limit of the client.</value>
	public int MaximumParallelFiles { get; init; } = 4;

	/// <summary>Gets how many folders deep a folder transfer goes below the one it was given.</summary>
	/// <value>64 by default; at least 1. A transfer that would go deeper fails.</value>
	public int MaximumDepth { get; init; } = 64;

	/// <summary>Gets how many entries a folder transfer takes on in all, so that no tree is without end.</summary>
	/// <value>100000 by default; at least 1. A transfer with more fails.</value>
	public int MaximumEntries { get; init; } = 100_000;
}
