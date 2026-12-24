// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Ssh.Certificates.Types;

/// <summary>What a verifier trusts, as it was when the verifier was made, and the checks every role shares.</summary>
/// <remarks>Specification: draft-ietf-sshm-cert-03 sections 3.1 and 6.</remarks>
internal sealed class SshCertificateTrust
{
	private readonly Authority[] _authorities;
	private readonly string[] _authorityAlgorithms;
	private readonly string[] _keyTypes;

	public SshCertificateTrust(SshCertificateTrustOptions options)
	{
		ArgumentNullException.ThrowIfNull(options);
		_authorities = [.. options.Authorities.Select(Read)];
		_authorityAlgorithms = [.. options.AuthorityAlgorithms];
		_keyTypes = [.. options.KeyTypes];
		Limits = new SshCertificateLimits
		{
			MaximumPrincipals = options.Limits.MaximumPrincipals,
			MaximumPrincipalLength = options.Limits.MaximumPrincipalLength,
			MinimumRsaKeySize = options.Limits.MinimumRsaKeySize,
		};
	}

	/// <summary>Gets the limits a certificate is read with.</summary>
	public SshCertificateLimits Limits { get; }

	/// <summary>Says why a certificate is not accepted for a role and a name.</summary>
	/// <param name="certificate">The certificate, read with <see cref="Limits"/>.</param>
	/// <param name="role">The role the decision needs.</param>
	/// <param name="principal">The user or host name the certificate has to list.</param>
	/// <param name="ignoreCase">Whether the name is matched whatever its case, as a host name is.</param>
	/// <param name="now">The time the certificate has to be valid at.</param>
	/// <param name="signed">Receives whether a trusted authority signed the certificate.</param>
	/// <returns>The reason, or <see langword="null"/>. The critical options are for the caller to apply.</returns>
	public string? Refusal(
		SshCertificate certificate,
		SshCertificateRole role,
		string principal,
		bool ignoreCase,
		DateTimeOffset now,
		out bool signed)
	{
		signed = false;

		if (!_keyTypes.Contains(certificate.Format.Name, StringComparer.Ordinal))
		{
			return "its type is not accepted";
		}

		Authority[] signers = [.. _authorities.Where(authority => authority.Key.Span.SequenceEqual(certificate.SignatureKey.Blob.Span))];

		if (signers.Length == 0)
		{
			return "its authority is not trusted";
		}

		// The signature comes before anything the certificate says is believed.
		if (Verify(certificate) is { } fault)
		{
			return fault;
		}

		signed = true;

		if (certificate.Role != role)
		{
			return "it has another role";
		}

		ulong seconds = (ulong)Math.Max(0, now.ToUnixTimeSeconds());

		if (seconds < certificate.ValidAfter || (certificate.ValidBefore != ulong.MaxValue && seconds >= certificate.ValidBefore))
		{
			return "it is not valid now";
		}

		if (signers.Any(authority => authority.Revoked.Contains(certificate.Serial)))
		{
			return "it is revoked";
		}

		StringComparison comparison = ignoreCase ? StringComparison.OrdinalIgnoreCase : StringComparison.Ordinal;

		if (!certificate.Principals.Any(listed => string.Equals(listed, principal, comparison)))
		{
			return "the name is not one of its principals";
		}

		return signers.Any(authority => authority.Covers(principal, ignoreCase)) ? null : "the name is outside the scope of its authority";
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
		public bool Covers(string principal, bool ignoreCase) =>
			Scope.Length == 0 || Scope.Any(pattern => SshCertificatePatterns.Matches(pattern, principal, ignoreCase));
	}
}
