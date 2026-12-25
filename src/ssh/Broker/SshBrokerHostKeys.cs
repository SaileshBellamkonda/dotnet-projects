// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Ssh.Broker;

/// <summary>
/// The verifier a shared connection is made with: it keeps what was asked about every key it trusted, so that those keys
/// can be looked up again before the connection is used again.
/// </summary>
/// <remarks>
/// <para>
/// Specification: RFC 4251 section 4.1.
/// </para>
/// </remarks>
/// <param name="verifier">What judges the key in the key exchanges of the connection.</param>
internal sealed class SshBrokerHostKeys(ISshHostKeyVerifier verifier) : ISshHostKeyVerifier
{
	private readonly ISshHostKeyVerifier _made = verifier;

	// Replaced, never changed: a later key exchange adds to it while another thread reads it.
	private SshHostKeyContext[] _trusted = [];
	private ISshHostKeyVerifier _latest = verifier;

	/// <summary>Sets the verifier of the newest identity for the target, which is the one a lookup asks.</summary>
	public ISshHostKeyVerifier Latest
	{
		set => Volatile.Write(ref _latest, value);
	}

	public async ValueTask<SshHostKeyVerification> VerifyAsync(SshHostKeyContext context, CancellationToken cancellationToken = default)
	{
		SshHostKeyVerification verification = await _made.VerifyAsync(context, cancellationToken).ConfigureAwait(false);

		if (verification.Decision == SshHostKeyDecision.Trusted
			&& !_trusted.Any(known => known.HostKey.Blob.Span.SequenceEqual(context.HostKey.Blob.Span)))
		{
			Volatile.Write(ref _trusted, [.. _trusted, Kept(context)]);
		}

		return verification;
	}

	/// <summary>Asks again about every key the connection trusted.</summary>
	/// <param name="cancellationToken">A <see cref="CancellationToken"/> to observe while waiting for the task to complete.</param>
	/// <returns><see langword="true"/> when a key is now revoked or rejected.</returns>
	public async ValueTask<bool> IsRefusedNowAsync(CancellationToken cancellationToken)
	{
		ISshHostKeyVerifier asked = Volatile.Read(ref _latest);

		foreach (SshHostKeyContext trusted in Volatile.Read(ref _trusted))
		{
			SshHostKeyVerification now = await asked.VerifyAsync(trusted, cancellationToken).ConfigureAwait(false);

			if (now.Decision is SshHostKeyDecision.Revoked or SshHostKeyDecision.Rejected)
			{
				return true;
			}
		}

		return false;
	}

	private static SshHostKeyContext Kept(SshHostKeyContext context) => new()
	{
		HostName = context.HostName,
		Port = context.Port,
		HostKey = new SshPublicKey { KeyType = context.HostKey.KeyType, Blob = context.HostKey.Blob.ToArray() },
		Algorithm = context.Algorithm,
		RemoteEndPoint = context.RemoteEndPoint,
		IsReExchange = true,
		ServerProvedByKeyExchange = context.ServerProvedByKeyExchange,
	};
}
