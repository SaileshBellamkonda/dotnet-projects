// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Globalization;

using GoldBull.Ssh.Server.Authorization;

namespace GoldBull.Ssh.Server.Authentication;

/// <summary>Accepts the public keys that the authorized key store lists for the user.</summary>
/// <remarks>
/// <para>
/// A key that has expired, or whose <c>from</c> list does not name the client, is not accepted. The list is matched by
/// address only: an entry that is not an IP address admits nobody, and neither does a client without an address. The
/// other restrictions of a key are handed on, and the server applies them to what is asked after the login.
/// </para>
/// <para>
/// Specification: RFC 4819 section 4.1.
/// </para>
/// </remarks>
internal sealed class SshAuthorizedKeyVerifier(ISshAuthorizedKeyStore store, TimeProvider timeProvider) : ISshPublicKeyVerifier
{
	/// <inheritdoc />
	public async ValueTask<SshPublicKeyVerification> VerifyAsync(SshPublicKeyAttempt attempt, CancellationToken cancellationToken = default)
	{
		ArgumentNullException.ThrowIfNull(attempt);
		IReadOnlyList<SshAuthorizedKey> keys = await store.FindAsync(attempt.UserName, cancellationToken).ConfigureAwait(false);
		DateTimeOffset now = timeProvider.GetUtcNow();
		SshAuthorizedKey? match = keys.FirstOrDefault(entry => entry.Key.Blob.Span.SequenceEqual(attempt.PublicKey.Blob.Span)
			&& (entry.Expires is not DateTimeOffset expires || expires > now)
			&& SshKeyRestrictions.Admits(entry.Options, attempt.RemoteEndPoint));

		return match is null
			? new SshPublicKeyVerification()
			: new SshPublicKeyVerification { Accepted = true, Options = Restrictions(match) };
	}

	// The login record carries options only, so the time limit goes with them.
	private static IReadOnlyList<SshAuthorizedKeyOption> Restrictions(SshAuthorizedKey key) =>
		key.Expires is DateTimeOffset expires
			? [.. key.Options, new SshAuthorizedKeyOption(SshRestrictionNames.EXPIRES, expires.ToString("O", CultureInfo.InvariantCulture), IsCritical: true)]
			: key.Options;
}
