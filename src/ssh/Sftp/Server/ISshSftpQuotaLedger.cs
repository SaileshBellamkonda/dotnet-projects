// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Ssh.Sftp.Server;

/// <summary>
/// Counts the bytes and entries of each user, across all sessions, for quotas.
/// </summary>
/// <remarks>
/// <para>
/// A server asks before it grows a file or makes an entry, and tells what it freed. One ledger serves every session, so a
/// check and the count it allows are one step. The bytes of a user are those of each of their file names, so a file with
/// two names counts twice. Files, links and folders are the entries. A server with its own ledger asks it about every change, with or without a quota in its
/// settings. A consumer with several servers, or with a file system that knows what a user holds, replaces the built-in
/// <see cref="SshSftpQuotaLedger"/>.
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
	/// <param name="change">What the operation adds or frees; nothing, before an operation that only frees.</param>
	/// <param name="limit">The most the user may hold; <see cref="long.MaxValue"/> where the settings set none.</param>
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

	/// <summary>Gets what a user holds.</summary>
	/// <param name="userName">The user.</param>
	/// <param name="files">The files of the session that asks, for a ledger that counts what is already there.</param>
	/// <param name="cancellationToken">A <see cref="CancellationToken"/> to observe while waiting for the task to complete.</param>
	/// <returns>A <see cref="ValueTask{TResult}"/> that returns the bytes and files of the user.</returns>
	ValueTask<SshSftpUsage> GetUsageAsync(string userName, ISshSftpFileSystem files, CancellationToken cancellationToken = default);
}
