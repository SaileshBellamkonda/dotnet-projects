// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Net.Security;
using System.Security.Cryptography;
using System.Security.Cryptography.X509Certificates;

namespace GoldBull.NetTiller.Protocol.RestConf;

/// <summary>
/// Judges the certificate of a server by the TLS options.
/// </summary>
internal static class RestConfServerTrust
{
	private const string SERVER_AUTHENTICATION = "1.3.6.1.5.5.7.3.1";

	/// <summary>Tells whether a server is trusted.</summary>
	/// <param name="options">The TLS options.</param>
	/// <param name="host">The host name or address that the connection was made to.</param>
	/// <param name="certificate">The certificate of the server, whose key the handshake proved.</param>
	/// <param name="chain">The chain that the TLS stack built; it holds what the server sent beside its certificate.</param>
	/// <param name="errors">What the validation of the platform found.</param>
	/// <returns><see langword="true"/> when the server is trusted.</returns>
	internal static bool IsTrusted(RestConfTlsOptions options, string host, X509Certificate2? certificate, X509Chain? chain, SslPolicyErrors errors)
	{
		if (certificate is null || (errors & SslPolicyErrors.RemoteCertificateNotAvailable) != 0)
		{
			return false;
		}

		return options.TrustMode switch
		{
			RestConfTrustMode.System => errors == SslPolicyErrors.None || options.AllowUntrustedServerCertificate,
			RestConfTrustMode.PinnedOnly => IsPinned(options, host, certificate, chain),
			RestConfTrustMode.SystemAndPinned => errors == SslPolicyErrors.None && IsPinned(options, host, certificate, chain),
			_ => false,
		};
	}

	private static bool IsPinned(RestConfTlsOptions options, string host, X509Certificate2 certificate, X509Chain? chain)
	{
		// The handshake proved that the server holds the key, so a pin on it needs nothing more.
		if (Matches(options, certificate))
		{
			return true;
		}

		if (chain is null || !certificate.MatchesHostname(host))
		{
			return false;
		}

		X509Certificate2[] sent = [.. chain.ChainPolicy.ExtraStore, .. chain.ChainElements.Skip(1).Select(static element => element.Certificate)];

		// An issuer is public data that anyone can send along, so it counts only with a path from the certificate of the server to it.
		return sent.Any(issuer => Matches(options, issuer) && IsSignedUnder(certificate, issuer, sent));
	}

	private static bool Matches(RestConfTlsOptions options, X509Certificate2 certificate)
	{
		string pin = Convert.ToBase64String(SHA256.HashData(certificate.PublicKey.ExportSubjectPublicKeyInfo()));
		return options.ServerCertificatePins.Contains(pin, StringComparer.Ordinal);
	}

	// A path, valid now, from the certificate up to the issuer. Whether anything vouches for the issuer itself does not matter: the pin does. A platform does not take every issuer as an anchor, so the path is built without one and
	// judged element by element.
	private static bool IsSignedUnder(X509Certificate2 certificate, X509Certificate2 issuer, X509Certificate2[] sent)
	{
		using X509Chain path = new();
		path.ChainPolicy.ExtraStore.AddRange(sent);
		path.ChainPolicy.DisableCertificateDownloads = true;
		path.ChainPolicy.RevocationMode = X509RevocationMode.NoCheck;
		path.ChainPolicy.VerificationFlags = X509VerificationFlags.AllowUnknownCertificateAuthority;
		_ = path.ChainPolicy.ApplicationPolicy.Add(new Oid(SERVER_AUTHENTICATION));
		_ = path.Build(certificate);
		try
		{
			for (int index = 0; index < path.ChainElements.Count; index++)
			{
				X509ChainElement element = path.ChainElements[index];
				if (element.ChainElementStatus.Any(static status => (status.Status & ~(X509ChainStatusFlags.UntrustedRoot | X509ChainStatusFlags.PartialChain)) != 0))
				{
					return false;
				}

				if (index > 0 && element.Certificate.RawDataMemory.Span.SequenceEqual(issuer.RawDataMemory.Span))
				{
					return true;
				}
			}

			return false;
		}
		finally
		{
			foreach (X509ChainElement element in path.ChainElements)
			{
				element.Certificate.Dispose();
			}
		}
	}
}
