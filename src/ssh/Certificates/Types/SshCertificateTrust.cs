// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Text;

namespace GoldBull.Ssh.Certificates.Types;

/// <summary>What a verifier trusts, as it was when the verifier was made, and the checks every role shares.</summary>
/// <remarks>Specification: draft-ietf-sshm-cert-03 sections 3.1 and 6.</remarks>
internal sealed class SshCertificateTrust
{
	private readonly Authority[] _authorities;
	private readonly string[] _authorityAlgorithms;
	private readonly string[] _keyTypes;
	private readonly ISshCertificateRevocationChecker? _revocation;

	public SshCertificateTrust(SshCertificateTrustOptions options)
	{
		ArgumentNullException.ThrowIfNull(options);
		_authorities = [.. options.Authorities.Select(Read)];
		_authorityAlgorithms = [.. options.AuthorityAlgorithms];
		_keyTypes = [.. options.KeyTypes];
		_revocation = options.RevocationChecker;
		Limits = new SshCertificateLimits
		{
			MaximumPrincipals = options.Limits.MaximumPrincipals,
			MaximumPrincipalLength = options.Limits.MaximumPrincipalLength,
			MinimumRsaKeySize = options.Limits.MinimumRsaKeySize,
		};
	}

	/// <summary>Gets the limits a certificate is read with.</summary>
	public SshCertificateLimits Limits { get; }

	/// <summary>Judges a certificate for one principal.</summary>
	/// <param name="certificate">The parsed certificate.</param>
	/// <param name="role">The role it must have.</param>
	/// <param name="principal">The user or host name it must list and its authority must cover.</param>
	/// <param name="isHostName">Whether the name is a host's, which is compared without regard to ASCII case.</param>
	/// <param name="now">The present.</param>
	/// <param name="pinned">
	/// Authorities trusted for this principal only, beside those of the options, with where each comes from.
	/// </param>
	/// <param name="cancellationToken">A <see cref="CancellationToken"/> of the revocation check.</param>
	/// <returns>The judgement.</returns>
	public async ValueTask<SshCertificateJudgement> JudgeAsync(
		SshCertificate certificate,
		SshCertificateRole role,
		string principal,
		bool isHostName,
		DateTimeOffset now,
		IReadOnlyList<(SshPublicKey Key, string? Source)> pinned,
		CancellationToken cancellationToken)
	{
		ReadOnlyMemory<byte> signatureKey = certificate.SignatureKey.Blob;
		Authority[] configured = [.. _authorities.Where(authority => authority.Key.Span.SequenceEqual(signatureKey.Span))];
		(SshPublicKey Key, string? Source)[] stored = [.. pinned.Where(entry => entry.Key.Blob.Span.SequenceEqual(signatureKey.Span))];

		// Gap EXP-G43.
		if (configured.Length == 0 && stored.Length == 0)
		{
			return new SshCertificateJudgement("its authority is not trusted");
		}

		// The signature comes before anything the certificate says is believed.
		if (Verify(certificate) is { } fault)
		{
			return new SshCertificateJudgement(fault);
		}

		// Revocation before all else: a certificate that has also run out is still a revoked one.
		// Gap EXP-G42.
		if (configured.Any(authority => authority.Revoked.Contains(certificate.Serial))
			|| (_revocation is not null && await _revocation.IsRevokedAsync(certificate, cancellationToken).ConfigureAwait(false)))
		{
			return new SshCertificateJudgement("it is revoked", IsSigned: true, IsRevoked: true);
		}

		string? refusal = Unfit(certificate, role, principal, isHostName, now)
			?? (stored.Length > 0 || configured.Any(authority => authority.Covers(principal, isHostName))
				? null
				: "the name is outside the scope of its authority");

		return new SshCertificateJudgement(refusal, IsSigned: true, Source: stored.Length > 0 ? stored[0].Source : null);
	}

	private static Authority Read(SshCertificateAuthority authority)
	{
		if (authority?.PublicKey is not { } key)
		{
			throw new ArgumentException("An authority has no key.", nameof(authority));
		}

		return authority.Scope.Count == 0 && !authority.AllowsAnyPrincipal
			? throw new ArgumentException("An authority has no scope and does not allow any principal.", nameof(authority))
			: new Authority(key.Blob.ToArray(), [.. authority.Scope], authority.RevokedSerials);
	}

	// Ignoring ASCII case is for host names; other characters have to be the same ones.
	// Gap EXP-G3.
	private static bool SameName(string listed, string name, bool isHostName) =>
		string.Equals(listed, name, StringComparison.Ordinal) || (isHostName && Ascii.EqualsIgnoreCase(listed, name));

	private string? Unfit(SshCertificate certificate, SshCertificateRole role, string principal, bool isHostName, DateTimeOffset now)
	{
		if (!_keyTypes.Contains(certificate.Format.Name, StringComparer.Ordinal))
		{
			return "its type is not accepted";
		}

		if (certificate.Role != role)
		{
			return "it has another role";
		}

		ulong seconds = (ulong)Math.Max(0, now.ToUnixTimeSeconds());

		// Gap EXP-G1.
		if (seconds < certificate.ValidAfter || (certificate.ValidBefore != ulong.MaxValue && seconds >= certificate.ValidBefore))
		{
			return "it is not valid now";
		}

		// Gap EXP-G4.
		return certificate.Principals.Any(listed => SameName(listed, principal, isHostName))
			? null
			: "the name is not one of its principals";
	}

	private string? Verify(SshCertificate certificate)
	{
		string algorithm;

		try
		{
			SshDataReader reader = new(certificate.Signature.Span);
			algorithm = reader.ReadName();
		}
		catch (SshException)
		{
			return "the signature of the authority cannot be read";
		}

		if (!_authorityAlgorithms.Contains(algorithm, StringComparer.Ordinal))
		{
			return "the authority signed with an algorithm that is not accepted";
		}

		return SshCertificateKeys.Verify(certificate.SignatureKey, algorithm, certificate.SignedData.Span, certificate.Signature.Span)
			? null
			: "the signature of the authority does not verify";
	}

	// The revoked serials are the live set of the options; all else is a copy.
	private sealed record Authority(ReadOnlyMemory<byte> Key, string[] Scope, ISet<ulong> Revoked)
	{
		// An authority without a scope was accepted only because it allows any principal.
		// Gap EXP-G40.
		public bool Covers(string principal, bool ignoreCase) =>
			Scope.Length == 0 || Scope.Any(pattern => SshCertificatePatterns.Matches(pattern, principal, ignoreCase));
	}
}
