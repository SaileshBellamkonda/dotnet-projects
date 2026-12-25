// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Buffers.Binary;

namespace GoldBull.Ssh.Client.Connection;

/// <summary>
/// Judges a host key by the entries of a known-hosts store.
/// </summary>
/// <remarks>
/// <para>
/// A client uses one over its registered <see cref="ISshKnownHostStore"/> when no other verifier is selected, and it
/// refuses every key when no store is registered. Construct one to judge the host of one connection by another store,
/// through <see cref="SshHostTrust"/>.
/// </para>
/// <para>
/// The entries of the host name and port decide: a revoked key is <see cref="SshHostKeyDecision.Revoked"/>, even when
/// an entry also trusts it; a trusted key is <see cref="SshHostKeyDecision.Trusted"/>; another trusted key makes it
/// <see cref="SshHostKeyDecision.Changed"/>, with the stored key and where it is; and no entry leaves it
/// <see cref="SshHostKeyDecision.Unknown"/>. It never adds an entry.
/// </para>
/// <para>
/// A revoked key is also <see cref="SshHostKeyDecision.Revoked"/> where the presented key holds its fields, as a
/// certificate holds the key it certifies and the key of its authority. Accepting certificates takes a verifier that
/// reads them: this one trusts a certificate only when the store holds it as it is.
/// </para>
/// <para>
/// Where the key exchange proved the server by itself (<see cref="SshHostKeyContext.ServerProvedByKeyExchange"/>), the
/// host key is not what authenticates the server: a key that is not revoked is trusted, known or not.
/// </para>
/// <para>
/// Specification: RFC 4251 sections 4.1 and 9.3.4; RFC 4462 section 2.1.
/// </para>
/// </remarks>
public sealed class SshKnownHostVerifier : ISshHostKeyVerifier
{
	private readonly ISshKnownHostStore _store;

	/// <summary>
	/// Initializes a new instance of the <see cref="SshKnownHostVerifier"/> class.
	/// </summary>
	/// <param name="store">The store of the keys.</param>
	/// <exception cref="ArgumentNullException">Thrown when <paramref name="store"/> is <see langword="null"/>.</exception>
	public SshKnownHostVerifier(ISshKnownHostStore store)
	{
		ArgumentNullException.ThrowIfNull(store);
		_store = store;
	}

	/// <inheritdoc/>
	public async ValueTask<SshHostKeyVerification> VerifyAsync(SshHostKeyContext context, CancellationToken cancellationToken = default)
	{
		ArgumentNullException.ThrowIfNull(context);

		IReadOnlyList<SshKnownHost> entries = await _store.FindAsync(context.HostName, context.Port, cancellationToken).ConfigureAwait(false);
		SshPublicKey key = context.HostKey;

		if (entries.FirstOrDefault(entry => entry.Kind == SshKnownHostKind.Revoked && Holds(key, entry.Key)) is SshKnownHost revoked)
		{
			return new SshHostKeyVerification { Decision = SshHostKeyDecision.Revoked, Source = revoked.Source };
		}

		// A new key is no alarm here: the exchange, verified already, is what proved the server (RFC 4462 section 2.1).
		if (context.ServerProvedByKeyExchange)
		{
			return new SshHostKeyVerification { Decision = SshHostKeyDecision.Trusted };
		}

		if (Entry(entries, SshKnownHostKind.Trusted, key) is SshKnownHost trusted)
		{
			return new SshHostKeyVerification { Decision = SshHostKeyDecision.Trusted, Source = trusted.Source };
		}

		// The entry of the same key type is the one a person is most likely to look for.
		SshKnownHost? other = entries
			.Where(static entry => entry.Kind == SshKnownHostKind.Trusted)
			.OrderBy(entry => entry.Key.KeyType == key.KeyType ? 0 : 1)
			.FirstOrDefault();

		return other is null
			? new SshHostKeyVerification { Decision = SshHostKeyDecision.Unknown }
			: new SshHostKeyVerification { Decision = SshHostKeyDecision.Changed, KnownKey = other.Key, Source = other.Source };
	}

	// A key that wraps another, as a certificate does, holds its fields after the type name: what was revoked stays
	// revoked inside it. A match anywhere else could only refuse more.
	private static bool Holds(SshPublicKey presented, SshPublicKey revoked)
	{
		ReadOnlySpan<byte> blob = revoked.Blob.Span;
		int name = blob.Length >= sizeof(uint) ? (int)Math.Min(BinaryPrimitives.ReadUInt32BigEndian(blob), (uint)blob.Length) : blob.Length;
		ReadOnlySpan<byte> fields = blob[Math.Min(blob.Length, sizeof(uint) + name)..];

		return presented.Blob.Span.SequenceEqual(blob) || (!fields.IsEmpty && presented.Blob.Span.IndexOf(fields) >= 0);
	}

	private static SshKnownHost? Entry(IReadOnlyList<SshKnownHost> entries, SshKnownHostKind kind, SshPublicKey key) =>
		entries.FirstOrDefault(entry => entry.Kind == kind && entry.Key.Blob.Span.SequenceEqual(key.Blob.Span));
}
