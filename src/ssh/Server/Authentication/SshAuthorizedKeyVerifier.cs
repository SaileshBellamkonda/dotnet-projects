// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Net;

namespace GoldBull.Ssh.Server.Authentication;

/// <summary>Accepts the public keys that the authorized key store lists for the user.</summary>
/// <remarks>
/// <para>
/// A key that has expired, or whose <c>from</c> list does not name the client, is not accepted. The list is matched by
/// address only: an entry that is not an IP address admits nobody, and neither does a client without an address. The
/// other restrictions of a key are handed on for what follows the authentication to apply.
/// </para>
/// <para>
/// Specification: RFC 4819 section 4.1.
/// </para>
/// </remarks>
internal sealed class SshAuthorizedKeyVerifier(ISshAuthorizedKeyStore store, TimeProvider timeProvider) : ISshPublicKeyVerifier
{
	private const string FROM = "from";

	/// <inheritdoc />
	public async ValueTask<SshPublicKeyVerification> VerifyAsync(SshPublicKeyAttempt attempt, CancellationToken cancellationToken = default)
	{
		ArgumentNullException.ThrowIfNull(attempt);
		IReadOnlyList<SshAuthorizedKey> keys = await store.FindAsync(attempt.UserName, cancellationToken).ConfigureAwait(false);
		DateTimeOffset now = timeProvider.GetUtcNow();
		SshAuthorizedKey? match = keys.FirstOrDefault(entry => entry.Key.Blob.Span.SequenceEqual(attempt.PublicKey.Blob.Span)
			&& (entry.Expires is not DateTimeOffset expires || expires > now)
			&& entry.Options.All(option => option.Name != FROM || Lists(option.Value, attempt.RemoteEndPoint)));

		return match is null
			? new SshPublicKeyVerification()
			: new SshPublicKeyVerification { Accepted = true, Options = match.Options };
	}

	private static bool Lists(string hosts, EndPoint? remoteEndPoint)
	{
		if (remoteEndPoint is not IPEndPoint client)
		{
			return false;
		}

		IPAddress address = Plain(client.Address);

		return hosts.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
			.Any(host => IPAddress.TryParse(host, out IPAddress? listed) && Plain(listed).Equals(address));
	}

	private static IPAddress Plain(IPAddress address) => address.IsIPv4MappedToIPv6 ? address.MapToIPv4() : address;
}
