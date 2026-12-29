// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using GoldBull.Ssh.Protocol.Keys;

namespace GoldBull.Ssh.Client.Connection;

/// <summary>
/// The host key decision of one connection: the verifier first, then, for a key it knows nothing about, the policy the
/// application gave. It keeps the last refusal, so that the caller of the connect learns why, and the keys it trusted,
/// so that they can be looked up again.
/// </summary>
/// <remarks>
/// <para>
/// The policy is asked in the first key exchange only. A key that is not among the pinned ones is not put to it at all.
/// </para>
/// <para>
/// Specification: RFC 4251 sections 4.1 and 9.3.4; RFC 4253 section 9.
/// </para>
/// </remarks>
/// <param name="verifier">What judges the key.</param>
/// <param name="unknownKeys">What is asked about an unknown key; <see langword="null"/> when nothing may accept one.</param>
/// <param name="pinned">
/// Gets the keys of the connections this one takes the place of; none when it takes the place of no connection.
/// </param>
/// <param name="expected">The one key the server has to prove, or <see langword="null"/> for any trusted one.</param>
internal sealed class SshHostKeyCheck(
	ISshHostKeyVerifier verifier,
	ISshUnknownHostKeyPolicy? unknownKeys,
	Func<IReadOnlyList<SshPublicKey>>? pinned = null,
	SshPublicKey? expected = null) : ISshHostKeyVerifier
{
	// The key the policy accepted, so that a later key exchange of this connection does not ask about it again.
	private byte[]? _accepted;

	private (SshHostKeyContext Context, SshHostKeyVerification Verification)? _refused;

	// Every key this connection trusted, with what was asked about it. The array is replaced, never changed, because a
	// later key exchange adds to it while another thread reads it.
	private SshHostKeyContext[] _trusted = [];

	/// <summary>Gets the key the server was trusted with in the first key exchange.</summary>
	public SshPublicKey? Key { get; private set; }

	/// <summary>Gets a value indicating whether a key was refused.</summary>
	public bool Refused => _refused is not null;

	/// <summary>Gets a value that indicates whether the policy, not the verifier, trusted a key of this connection.</summary>
	public bool AcceptedByPolicy => _accepted is not null;

	public async ValueTask<SshHostKeyVerification> VerifyAsync(SshHostKeyContext context, CancellationToken cancellationToken = default)
	{
		SshHostKeyVerification verification = await verifier.VerifyAsync(context, cancellationToken).ConfigureAwait(false);

		// Whatever else is trusted, another key than the expected one is a changed key.
		if (expected is not null && !expected.Blob.Span.SequenceEqual(context.HostKey.Blob.Span)
			&& verification.Decision is SshHostKeyDecision.Trusted or SshHostKeyDecision.Unknown)
		{
			verification = new SshHostKeyVerification
			{
				Decision = SshHostKeyDecision.Changed,
				KnownKey = expected,
				Source = "the expected key of the identity",
			};
		}

		// Only an unknown key is put to the policy: a changed, revoked or rejected one stays refused.
		if (verification.Decision == SshHostKeyDecision.Unknown)
		{
			if (OtherThan(context) is SshPublicKey lost)
			{
				verification = new SshHostKeyVerification
				{
					Decision = SshHostKeyDecision.Changed,
					KnownKey = lost,
					Source = "a lost connection",
				};
			}
			else if (await AcceptsAsync(context, cancellationToken).ConfigureAwait(false))
			{
				verification = new SshHostKeyVerification { Decision = SshHostKeyDecision.Trusted };
			}
		}

		if (verification.Decision != SshHostKeyDecision.Trusted)
		{
			_refused = (context, verification);

			return verification;
		}

		SshPublicKey trusted = new() { KeyType = context.HostKey.KeyType, Blob = context.HostKey.Blob.ToArray() };

		if (!context.IsReExchange)
		{
			Key = trusted;
		}

		Remember(context, trusted);

		return verification;
	}

	/// <summary>
	/// Asks the verifier again about every key this connection trusted. The policy for unknown keys is not asked, so
	/// nobody is prompted.
	/// </summary>
	/// <param name="cancellationToken">A <see cref="CancellationToken"/> to observe while waiting for the task to complete.</param>
	/// <returns>
	/// <see langword="true"/> when a key is now revoked or rejected. An unknown or changed key is no revocation: a key
	/// that the policy accepted stays unknown to the verifier.
	/// </returns>
	public async ValueTask<bool> IsRefusedNowAsync(CancellationToken cancellationToken)
	{
		foreach (SshHostKeyContext trusted in Volatile.Read(ref _trusted))
		{
			SshHostKeyVerification now = await verifier.VerifyAsync(trusted, cancellationToken).ConfigureAwait(false);

			if (now.Decision is SshHostKeyDecision.Revoked or SshHostKeyDecision.Rejected)
			{
				return true;
			}
		}

		return false;
	}

	/// <summary>Gets the failure of the refused key.</summary>
	/// <param name="registry">What knows how a key of its type is fingerprinted.</param>
	/// <param name="cause">How the connection ended.</param>
	public SshHostKeyException Failure(ISshRegistry registry, Exception cause) =>
		Failure(registry, _refused!.Value.Context, _refused.Value.Verification, cause);

	/// <summary>Gets the failure of a key that was refused with <paramref name="verification"/>.</summary>
	/// <param name="registry">What knows how a key of its type is fingerprinted.</param>
	/// <param name="context">What was asked; its host name is empty when the key belongs to no known server.</param>
	/// <param name="verification">The answer.</param>
	/// <param name="cause">How the connection ended.</param>
	public static SshHostKeyException Failure(ISshRegistry registry, SshHostKeyContext context, SshHostKeyVerification verification, Exception cause)
	{
		string server = context.HostName.Length == 0 ? "the server that connected" : $"{context.HostName}:{context.Port}";

		return verification.Decision == SshHostKeyDecision.Changed
			? new SshHostKeyChangedException($"The host key of {server} has changed.", cause)
			{
				HostName = context.HostName,
				Port = context.Port,
				KeyType = context.HostKey.KeyType,
				Fingerprint = Fingerprint(registry, context.HostKey),
				Decision = verification.Decision,
				DisconnectReason = SshDisconnectReason.HostKeyNotVerifiable,
				KnownFingerprint = verification.KnownKey is SshPublicKey known ? Fingerprint(registry, known) : null,
				KnownKeySource = verification.Source,
			}
			: new SshHostKeyException($"The host key of {server} is not trusted: {verification.Decision}.", cause)
			{
				HostName = context.HostName,
				Port = context.Port,
				KeyType = context.HostKey.KeyType,
				Fingerprint = Fingerprint(registry, context.HostKey),
				Decision = verification.Decision,
				DisconnectReason = SshDisconnectReason.HostKeyNotVerifiable,
			};
	}

	private void Remember(SshHostKeyContext context, SshPublicKey key)
	{
		if (_trusted.Any(known => known.HostKey.Blob.Span.SequenceEqual(key.Blob.Span)))
		{
			return;
		}

		SshHostKeyContext asked = new()
		{
			HostName = context.HostName,
			Port = context.Port,
			HostKey = key,
			Algorithm = context.Algorithm,
			RemoteEndPoint = context.RemoteEndPoint,
			IsReExchange = true,
			ServerProvedByKeyExchange = context.ServerProvedByKeyExchange,
		};
		Volatile.Write(ref _trusted, [.. _trusted, asked]);
	}

	// A later exchange of this connection is judged by what this connection showed, not by what was lost before.
	private SshPublicKey? OtherThan(SshHostKeyContext context) =>
		!context.IsReExchange
		&& pinned?.Invoke() is { Count: > 0 } keys
		&& !keys.Any(key => key.Blob.Span.SequenceEqual(context.HostKey.Blob.Span))
			? keys[0]
			: null;

	private async ValueTask<bool> AcceptsAsync(SshHostKeyContext context, CancellationToken cancellationToken)
	{
		if (_accepted is not null && context.HostKey.Blob.Span.SequenceEqual(_accepted))
		{
			return true;
		}

		if (context.IsReExchange || unknownKeys is null || !await unknownKeys.AcceptAsync(context, cancellationToken).ConfigureAwait(false))
		{
			return false;
		}

		_accepted = context.HostKey.Blob.ToArray();

		return true;
	}

	private static string Fingerprint(ISshRegistry registry, SshPublicKey key) =>
		SshFingerprint.Sha256(registry.KeyTypes.TryGet(key.KeyType, out ISshKeyType? type) ? type.GetFingerprintInput(key).Span : key.Blob.Span);
}
