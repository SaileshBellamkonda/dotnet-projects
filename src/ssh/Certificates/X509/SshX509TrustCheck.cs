// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Security.Cryptography.X509Certificates;

namespace GoldBull.Ssh.Certificates.X509;

/// <summary>The checks both verifiers make, taken from their options once.</summary>
/// <remarks>Specification: RFC 6187 sections 2.1 and 5.</remarks>
internal sealed class SshX509TrustCheck
{
	private readonly ISshX509ChainValidator _validator;
	private readonly ISshX509RevocationChecker _revocation;

	public SshX509TrustCheck(SshX509TrustOptions options)
	{
		ArgumentNullException.ThrowIfNull(options);
		Time = options.TimeProvider;
		Limits = new SshX509Limits
		{
			// Gap KEY-G4.
			MaximumCertificates = options.Limits.MaximumCertificates,
			MaximumCertificateLength = options.Limits.MaximumCertificateLength,
		};
		_validator = options.ChainValidator ?? new SshX509ChainValidator(options.TrustedRoots, options.TimeProvider);
		_revocation = options.RevocationChecker ?? new SshX509OcspRevocationChecker(
			options.OcspClient ?? new SshX509HttpOcspClient(OwnClient()),
			options.OcspTimeout,
			options.TimeProvider)
		{
			AcceptsCertificatesWithoutResponder = options.AcceptsCertificatesWithoutResponder,
		};
	}

	public SshX509Limits Limits { get; }

	public TimeProvider Time { get; }

	/// <summary>Validates the chain of a key.</summary>
	/// <returns>The path to the root, or why the chain is refused.</returns>
	public async ValueTask<(IReadOnlyList<X509Certificate2> Path, string? Refusal)> CheckChainAsync(
		SshX509PublicKey key,
		SshX509Purpose purpose,
		CancellationToken cancellationToken)
	{
		if (!SshX509Format.TryGet(key.Format, out SshX509Format? format) || !format.IsLongEnough(key.Certificates[0]))
		{
			return ([], "the key is too short");
		}

		SshX509ChainResult result = await _validator.ValidateAsync(key.Certificates, purpose, cancellationToken).ConfigureAwait(false);

		if (!result.IsTrusted)
		{
			return ([], result.Reason ?? "the chain is not trusted");
		}

		// A validator that trusts without saying how leaves nothing to check revocation against.
		return result.Path.Count > 0 && result.Path[0].RawData.AsSpan().SequenceEqual(key.Certificates[0].RawData)
			? (result.Path, null)
			: ([], "the validator gave no path from the certificate");
	}

	/// <summary>Checks every certificate of a path below its root.</summary>
	/// <returns><see langword="null"/>, or why the chain is refused.</returns>
	public async ValueTask<string?> CheckRevocationAsync(
		IReadOnlyList<X509Certificate2> path,
		IReadOnlyList<ReadOnlyMemory<byte>> stapledResponses,
		CancellationToken cancellationToken)
	{
		for (int index = 0; index + 1 < path.Count; index++)
		{
			SshX509RevocationStatus status = await _revocation
				.CheckAsync(path[index], path[index + 1], stapledResponses, cancellationToken)
				.ConfigureAwait(false);

			if (status != SshX509RevocationStatus.Good)
			{
				return status == SshX509RevocationStatus.Revoked ? "a certificate is revoked" : "the revocation status cannot be had";
			}
		}

		return null;
	}

	// A responder's address comes from a certificate, so redirects are not followed and nothing of the caller goes along.
	// The lifetime of a pooled connection, which lets a moved responder be found again, is GoldBull design.
	[SuppressMessage("Reliability", "CA2000:Dispose objects before losing scope", Justification = "Lives as long as the verifier.")]
	private static HttpClient OwnClient() => new(new SocketsHttpHandler
	{
		ActivityHeadersPropagator = null,
		AllowAutoRedirect = false,
		PooledConnectionLifetime = TimeSpan.FromMinutes(5),
		UseCookies = false,
	});
}
