// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Ssh.Sftp.Server;

/// <summary>
/// A ledger in the memory of one server.
/// </summary>
/// <remarks>
/// <para>
/// The first time a user is asked about, what is below the home folder of the session is counted. From then on only what
/// goes through the server is counted.
/// </para>
/// <para>
/// Specification: none (GoldBull design).
/// </para>
/// </remarks>
public sealed class SshSftpQuotaLedger : ISshSftpQuotaLedger
{
	/// <inheritdoc/>
	public ValueTask<bool> TryChangeAsync(
		string userName,
		ISshSftpFileSystem files,
		SshSftpUsage change,
		SshSftpUsage limit,
		CancellationToken cancellationToken = default) => throw new NotImplementedException();
}
