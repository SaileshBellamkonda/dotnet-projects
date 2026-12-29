// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using Microsoft.Extensions.Logging;

namespace GoldBull.Ssh.Certificates.Types;

/// <summary>
/// Accepts the host certificates of trusted authorities, and leaves everything else to the known hosts.
/// </summary>
/// <remarks>
/// <para>
/// A certificate is accepted when an authority of the options, or one the known hosts name for the host and port, signed
/// it, it is a host certificate with no critical option, it is valid now and it lists the name the client used, compared
/// without regard to ASCII case and without wildcards. An authority of the options must also cover that name with its
/// <see cref="SshCertificateAuthority.Scope"/>. A certificate that cannot be accepted is logged, and the key it certifies
/// is then judged as a plain host key is: by the trusted keys of the known hosts, and an unknown one is for the caller's
/// policy.
/// </para>
/// <para>
/// Nothing is left to the plain key rules when the certificate is revoked, by its authority or by the
/// <see cref="SshCertificateTrustOptions.RevocationChecker"/>, when the known hosts revoke the key or the authority, or
/// when the certificate is not a host certificate.
/// </para>
/// <para>
/// A kept connection is asked about again before it is used: a certificate revoked in the meantime ends it. One that
/// has only run out stays in use; the next key exchange of the connection judges it as a new connection would, and the
/// policy for unknown keys is not asked then.
/// </para>
/// <para>
/// A client offers the certificate algorithms that
/// <see cref="SshCertificateAlgorithmsBuilderExtensions.AddCertificates"/> adds after the plain ones, so a server with
/// both shows its plain key. To be shown the certificate, move them ahead with
/// <see cref="SshAlgorithmsBuilderExtensions.UpdateAlgorithmOrder"/>.
/// </para>
/// <para>
/// Specification: draft-ietf-sshm-cert-03 sections 2.4, 3.3 and 6.
/// </para>
/// </remarks>
public sealed class SshCertificateHostKeyVerifier : ISshHostKeyVerifier
{
	private readonly SshCertificateTrust _trust;
	private readonly ISshKnownHostStore? _knownHosts;
	private readonly TimeProvider _timeProvider;
	private readonly ILogger<SshCertificateHostKeyVerifier>? _logger;

	/// <summary>Creates the verifier.</summary>
	/// <param name="options">What is trusted.</param>
	/// <param name="knownHosts">
	/// The keys and authorities known for each host, or <see langword="null"/> to accept certificates only.
	/// </param>
	/// <param name="timeProvider">The clock of the validity, or <see langword="null"/> for the system's.</param>
	/// <param name="logger">The log, or <see langword="null"/> to log nothing.</param>
	/// <exception cref="ArgumentNullException">Thrown when <paramref name="options"/> is <see langword="null"/>.</exception>
	/// <exception cref="ArgumentException">Thrown when an authority has no scope and does not allow any principal.</exception>
	public SshCertificateHostKeyVerifier(
		SshCertificateTrustOptions options,
		ISshKnownHostStore? knownHosts = null,
		TimeProvider? timeProvider = null,
		ILogger<SshCertificateHostKeyVerifier>? logger = null)
	{
		_trust = new SshCertificateTrust(options);
		_knownHosts = knownHosts;
		_timeProvider = timeProvider ?? TimeProvider.System;
		_logger = logger;
	}

	/// <inheritdoc/>
	public async ValueTask<SshHostKeyVerification> VerifyAsync(SshHostKeyContext context, CancellationToken cancellationToken = default)
	{
		ArgumentNullException.ThrowIfNull(context);

		IReadOnlyList<SshKnownHost> entries = _knownHosts is null
			? []
			: await _knownHosts.FindAsync(context.HostName, context.Port, cancellationToken).ConfigureAwait(false);

		if (entries.FirstOrDefault(entry => entry.Kind == SshKnownHostKind.Revoked && Holds(context.HostKey, entry.Key)) is { } revoked)
		{
			return new SshHostKeyVerification { Decision = SshHostKeyDecision.Revoked, Source = revoked.Source };
		}

		if (!SshCertificateFormat.TryGet(context.HostKey.KeyType, out _))
		{
			return Plain(entries, context, context.HostKey);
		}

		string address = context.RemoteEndPoint?.ToString() ?? "an unknown address";
		SshCertificate certificate;

		try
		{
			certificate = SshCertificate.Parse(context.HostKey.Blob, _trust.Limits);
		}
		catch (SshKeyException)
		{
			SshCertificateLog.HostCertificateNotRead(_logger, address);

			return new SshHostKeyVerification { Decision = SshHostKeyDecision.Rejected };
		}

		// The key exchange proved the server by itself, so the key is not what is trusted here.
		if (context.ServerProvedByKeyExchange)
		{
			return Plain(entries, context, certificate.SubjectKey);
		}

		SshCertificateJudgement judgement = await JudgeAsync(certificate, context, entries, cancellationToken).ConfigureAwait(false);

		if (judgement.Refusal is null)
		{
			return new SshHostKeyVerification { Decision = SshHostKeyDecision.Trusted, Source = judgement.Source };
		}

		SshCertificateLog.HostCertificateNotAccepted(
			_logger, address, judgement.Refusal, certificate.Serial, SshFingerprint.Sha256(certificate.SignatureKey.Blob.Span));

		// A revocation is no case for the plain key, and a certificate of another role is never a host key.
		// Gaps EXP-G6, EXP-G41.
		if (judgement.IsRevoked)
		{
			return new SshHostKeyVerification { Decision = SshHostKeyDecision.Revoked };
		}

		return certificate.Role == SshCertificateRole.Host
			? Plain(entries, context, certificate.SubjectKey)
			: new SshHostKeyVerification { Decision = SshHostKeyDecision.Rejected };
	}

	// A certificate holds the fields of the key it certifies and the blob of its authority, so a revocation of either
	// is found inside it. A match anywhere else could only refuse more.
	private static bool Holds(SshPublicKey presented, SshPublicKey revoked)
	{
		SshDataReader reader = new(revoked.Blob.Span);
		_ = reader.ReadString();
		ReadOnlySpan<byte> fields = revoked.Blob.Span[^reader.Remaining..];

		return presented.Blob.Span.SequenceEqual(revoked.Blob.Span)
			|| (!fields.IsEmpty && presented.Blob.Span.IndexOf(fields) >= 0);
	}

	// The rules of the known hosts for a key without a certificate, the revoked ones apart.
	private static SshHostKeyVerification Plain(IReadOnlyList<SshKnownHost> entries, SshHostKeyContext context, SshPublicKey key)
	{
		if (context.ServerProvedByKeyExchange)
		{
			return new SshHostKeyVerification { Decision = SshHostKeyDecision.Trusted };
		}

		SshKnownHost[] trusted = [.. entries.Where(static entry => entry.Kind == SshKnownHostKind.Trusted)];

		// What a policy accepted before may have been stored as it was presented, certificate and all.
		if (Array.Find(trusted, entry => entry.Key.Blob.Span.SequenceEqual(key.Blob.Span)
			|| entry.Key.Blob.Span.SequenceEqual(context.HostKey.Blob.Span)) is { } known)
		{
			return new SshHostKeyVerification { Decision = SshHostKeyDecision.Trusted, Source = known.Source };
		}

		SshKnownHost? other = trusted.OrderBy(entry => entry.Key.KeyType == key.KeyType ? 0 : 1).FirstOrDefault();

		return other is null
			? new SshHostKeyVerification { Decision = SshHostKeyDecision.Unknown }
			: new SshHostKeyVerification { Decision = SshHostKeyDecision.Changed, KnownKey = other.Key, Source = other.Source };
	}

	private async ValueTask<SshCertificateJudgement> JudgeAsync(
		SshCertificate certificate,
		SshHostKeyContext context,
		IReadOnlyList<SshKnownHost> entries,
		CancellationToken cancellationToken)
	{
		// No certificate lists a server that has no name.
		if (context.HostName.Length == 0)
		{
			return new SshCertificateJudgement("the client used no host name");
		}

		SshCertificateJudgement judgement = await _trust.JudgeAsync(
			certificate,
			SshCertificateRole.Host,
			context.HostName,
			isHostName: true,
			_timeProvider.GetUtcNow(),
			[.. entries.Where(static entry => entry.Kind == SshKnownHostKind.CertificateAuthority).Select(static entry => (entry.Key, entry.Source))],
			cancellationToken).ConfigureAwait(false);

		// The draft defines no critical option for a host certificate, so none is one this library knows.
		return judgement.Refusal is null && certificate.CriticalOptions.Count > 0
			? judgement with { Refusal = "it has a critical option, and none is known for a host certificate" }
			: judgement;
	}
}
