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

	/// <summary>Gets how long one build of a chain may wait for revocation lists and responders, all of them together.</summary>
	/// <value>10 seconds.</value>
	internal static TimeSpan RevocationTimeout { get; } = TimeSpan.FromSeconds(10);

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
			RestConfTrustMode.System => options.AllowUntrustedServerCertificate || (errors == SslPolicyErrors.None && NamesHost(certificate, host)),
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

		if (chain is null || !NamesHost(certificate, host))
		{
			return false;
		}

		X509Certificate2[] sent = [.. chain.ChainPolicy.ExtraStore, .. chain.ChainElements.Skip(1).Select(static element => element.Certificate)];

		// An issuer is public data that anyone can send along, so it counts only with a path from the certificate of the server to it.
		// Revocation is asked for once the signatures lead to the pin, so that only a certificate that the pinned issuer vouches for names an address to ask.
		// The platform asks on a path that ends at a trusted root only, so without the root at hand the status stays unknown.
		return sent.Any(issuer => Matches(options, issuer)
			&& IsSignedUnder(certificate, issuer, sent, root: null)
			&& (!options.CheckRevocation || sent.Any(root => IsSelfIssued(root) && IsSignedUnder(certificate, issuer, sent, root))));
	}

	private static bool IsSelfIssued(X509Certificate2 certificate) => certificate.SubjectName.RawData.AsSpan().SequenceEqual(certificate.IssuerName.RawData);

	// The platform also takes a name from the subject, which RFC 9525 rules out. A name that cannot be compared names nothing.
	private static bool NamesHost(X509Certificate2 certificate, string host)
	{
		try
		{
			return certificate.MatchesHostname(host.Trim('[', ']'), allowWildcards: true, allowCommonName: false);
		}
		catch (Exception ex) when (ex is CryptographicException or ArgumentException)
		{
			return false;
		}
	}

	private static bool Matches(RestConfTlsOptions options, X509Certificate2 certificate)
	{
		string pin = Convert.ToBase64String(SHA256.HashData(certificate.PublicKey.ExportSubjectPublicKeyInfo()));
		return options.ServerCertificatePins.Contains(pin, StringComparer.Ordinal);
	}

	// A path, valid now, from the certificate up to the issuer. Whether anything vouches for the issuer itself does not matter: the pin does. A platform does not take every issuer as an anchor, so the path is built without one and
	// judged element by element.
	// With a root, revocation is checked, and the platform has to accept the whole path up to that root: on a path that ends elsewhere it asks for no list, and says so on the path as a whole or not at all.
	private static bool IsSignedUnder(X509Certificate2 certificate, X509Certificate2 issuer, X509Certificate2[] sent, X509Certificate2? root)
	{
		using X509Chain path = new();
		path.ChainPolicy.ExtraStore.AddRange(sent);
		path.ChainPolicy.DisableCertificateDownloads = true;
		if (root is null)
		{
			path.ChainPolicy.RevocationMode = X509RevocationMode.NoCheck;
			path.ChainPolicy.VerificationFlags = X509VerificationFlags.AllowUnknownCertificateAuthority;
		}
		else
		{
			path.ChainPolicy.RevocationMode = X509RevocationMode.Online;
			path.ChainPolicy.UrlRetrievalTimeout = RevocationTimeout;
			path.ChainPolicy.TrustMode = X509ChainTrustMode.CustomRootTrust;
			_ = path.ChainPolicy.CustomTrustStore.Add(root);
		}

		_ = path.ChainPolicy.ApplicationPolicy.Add(new Oid(SERVER_AUTHENTICATION));
		bool built = path.Build(certificate);
		try
		{
			if (root is not null && !(built && path.ChainElements[^1].Certificate.RawDataMemory.Span.SequenceEqual(root.RawDataMemory.Span)))
			{
				return false;
			}

			// Without a root only the signatures are judged, and nothing vouches for the end of the path.
			X509ChainStatusFlags ignored = root is null ? X509ChainStatusFlags.UntrustedRoot | X509ChainStatusFlags.PartialChain : X509ChainStatusFlags.NoError;

			for (int index = 0; index < path.ChainElements.Count; index++)
			{
				X509ChainElement element = path.ChainElements[index];
				if (element.ChainElementStatus.Any(status => (status.Status & ~ignored) != 0))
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
