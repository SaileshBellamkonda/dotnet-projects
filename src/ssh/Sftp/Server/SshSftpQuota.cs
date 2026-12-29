// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Ssh.Sftp.Server;

/// <summary>The quota of the user of one session.</summary>
/// <remarks>
/// <para>
/// Specification: none (GoldBull design).
/// </para>
/// </remarks>
/// <param name="ledger">What counts.</param>
/// <param name="userName">The user.</param>
/// <param name="files">The files of the session, as they are.</param>
/// <param name="limit">The most the user may hold.</param>
/// <param name="gates">The gates of the users.</param>
internal sealed class SshSftpQuota(
	ISshSftpQuotaLedger ledger,
	string userName,
	ISshSftpFileSystem files,
	SshSftpUsage limit,
	SshSftpQuotaGates gates) : IDisposable
{
	private readonly SshSftpQuotaGates.Lease _lease = gates.Join(userName);
	private readonly IDisposable? _kept = (ledger as SshSftpQuotaLedger)?.Join(userName);

	public SshSftpUsage Limit => limit;

	/// <summary>Gets or sets the token of the session, for a wait of a call that has none of its own.</summary>
	public CancellationToken Session { get; set; }

	/// <inheritdoc cref="SshSftpQuotaGates.Lease.HoldAsync"/>
	public ValueTask<IDisposable> HoldNamesAsync(CancellationToken cancellationToken, params string[] names) =>
		_lease.HoldAsync(cancellationToken, names);

	/// <inheritdoc cref="SshSftpQuotaGates.Lease.AloneAsync"/>
	public ValueTask<IDisposable> AloneAsync(CancellationToken cancellationToken) => _lease.AloneAsync(cancellationToken);

	/// <summary>Counts a growth, or refuses it.</summary>
	/// <exception cref="SshSftpException">
	/// Thrown with <see cref="SshSftpStatusCode.QuotaExceeded"/> when it would pass a limit.
	/// </exception>
	public async ValueTask HoldAsync(long bytes, long count, CancellationToken cancellationToken)
	{
		if (!await ledger.TryChangeAsync(userName, files, new SshSftpUsage(bytes, count), limit, cancellationToken).ConfigureAwait(false))
		{
			throw new SshSftpException("The quota is used up.") { Status = SshSftpStatusCode.QuotaExceeded };
		}
	}

	/// <summary>Counts what is there already, past a limit if need be.</summary>
	public async ValueTask CountAsync(long bytes, long count) => _ = await ledger.TryChangeAsync(
		userName, files, new SshSftpUsage(bytes, count), new SshSftpUsage(long.MaxValue, long.MaxValue), CancellationToken.None).ConfigureAwait(false);

	/// <summary>Has the built-in ledger count the user again once no session of theirs is left.</summary>
	/// <remarks>A ledger of a consumer keeps what it counted.</remarks>
	public void CountAnewLater() => (ledger as SshSftpQuotaLedger)?.CountAnewLater(userName);

	// What is gone is gone whether or not the request goes on, so it is counted without its token.
	public async ValueTask FreeAsync(long bytes, long count)
	{
		if (bytes > 0 || count > 0)
		{
			_ = await ledger.TryChangeAsync(userName, files, new SshSftpUsage(-bytes, -count), limit, CancellationToken.None).ConfigureAwait(false);
		}
	}

	public ValueTask<SshSftpUsage> UsageAsync(CancellationToken cancellationToken) => ledger.GetUsageAsync(userName, files, cancellationToken);

	public void Dispose()
	{
		_kept?.Dispose();
		_lease.Dispose();
	}
}
