// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Ssh.Sftp.Server;

/// <summary>
/// Counts the bytes and files of each user, across all sessions, for quotas.
/// </summary>
/// <remarks>
/// <para>
/// A server asks before it grows a file or makes one, and tells what it freed. One ledger serves every session, so a
/// check and the count it allows are one step. A consumer with several servers, or with a file system that knows what a
/// user holds, replaces the built-in <see cref="SshSftpQuotaLedger"/>.
/// </para>
/// <para>
/// Specification: none (GoldBull design).
/// </para>
/// </remarks>
public interface ISshSftpQuotaLedger
{
	/// <summary>Counts a change, unless it would take the user past a limit.</summary>
	/// <param name="userName">The user.</param>
	/// <param name="files">The files of the session that asks, for a ledger that counts what is already there.</param>
	/// <param name="change">What the operation adds or frees.</param>
	/// <param name="limit">The most the user may hold.</param>
	/// <param name="cancellationToken">A <see cref="CancellationToken"/> to observe while waiting for the task to complete.</param>
	/// <returns>
	/// A <see cref="ValueTask{TResult}"/> that returns <see langword="false"/>, with nothing counted, when a growth would
	/// pass a limit. A change that frees is always counted.
	/// </returns>
	ValueTask<bool> TryChangeAsync(
		string userName,
		ISshSftpFileSystem files,
		SshSftpUsage change,
		SshSftpUsage limit,
		CancellationToken cancellationToken = default);
}
