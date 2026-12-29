// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Globalization;
using System.Net;
using System.Net.Security;
using System.Security.Cryptography;
using System.Security.Cryptography.X509Certificates;

namespace GoldBull.NetTiller.Protocol.NetConf;

/// <summary>
/// Judges the certificate of a server by the TLS options (RFC 7589 sections 5 and 6, identity rules of RFC 9525).
/// </summary>
internal static class NetConfServerTrust
{
	internal const string REFUSED_MESSAGE = "The NETCONF server identity is not trusted.";

	private const string SERVER_AUTHENTICATION = "1.3.6.1.5.5.7.3.1";

	private const X509ChainStatusFlags UNANCHORED = X509ChainStatusFlags.UntrustedRoot | X509ChainStatusFlags.PartialChain;

	/// <summary>Tells whether a server is trusted.</summary>
	/// <param name="options">The TLS options.</param>
	/// <param name="host">The name that the certificate has to hold: the configured server name, else the host that the caller gave, never an address that the name resolved to.</param>
	/// <param name="certificate">The certificate of the server, whose key the handshake proved.</param>
	/// <param name="chain">The chain that the TLS stack built; it holds what the server sent beside its certificate.</param>
	/// <param name="errors">What the validation of the platform found.</param>
	/// <returns><see langword="true"/> when the server is trusted.</returns>
	internal static bool IsTrusted(NetConfTlsOptions options, string host, X509Certificate2? certificate, X509Chain? chain, SslPolicyErrors errors)
	{
		if (certificate is null || (errors & SslPolicyErrors.RemoteCertificateNotAvailable) != 0)
		{
			return false;
		}

		return options.TrustMode switch
		{
			// The platform accepts a match of the common name, so the name is judged here as well.
			NetConfTrustMode.System => options.AllowUntrustedServerCertificate || (errors == SslPolicyErrors.None && HoldsName(certificate, host)),
			NetConfTrustMode.PinnedOnly => IsPinned(options, certificate) || (HoldsName(certificate, host) && IsUnderPinnedAuthority(options, certificate, chain)),
			NetConfTrustMode.SystemAndPinned => errors == SslPolicyErrors.None && HoldsName(certificate, host) && (IsPinned(options, certificate) || IsUnderPinnedAuthority(options, certificate, chain)),
			_ => false,
		};
	}

	/// <summary>Makes the failure of a server that is not trusted. It holds nothing of the certificate or the endpoint.</summary>
	/// <returns>The exception.</returns>
	internal static DeviceHostKeyException Refusal() => new(REFUSED_MESSAGE);

	// DNS-ID or IP-ID of the subject alternative names only; a wildcard stands for one left-most label.
	private static bool HoldsName(X509Certificate2 certificate, string host)
	{
		try
		{
			string name = host.Trim('[', ']');
			int zone = name.IndexOf('%', StringComparison.Ordinal);
			if (zone >= 0 && IPAddress.TryParse(name, out _))
			{
				name = name[..zone];
			}

			if (!IPAddress.TryParse(name, out _))
			{
				name = new IdnMapping().GetAscii(name);
			}

			return certificate.MatchesHostname(name, allowWildcards: true, allowCommonName: false);
		}
		catch (Exception ex) when (ex is ArgumentException or CryptographicException)
		{
			return false;
		}
	}

	// A pin is public data, so an ordinary comparison tells nothing that is secret.
	private static bool IsPinned(NetConfTlsOptions options, X509Certificate2 certificate) =>
		options.ServerCertificatePins.Contains(Convert.ToBase64String(SHA256.HashData(certificate.PublicKey.ExportSubjectPublicKeyInfo())), StringComparer.Ordinal);

	private static bool IsUnderPinnedAuthority(NetConfTlsOptions options, X509Certificate2 certificate, X509Chain? chain)
	{
		if (chain is null)
		{
			return false;
		}

		X509Certificate2[] sent = [.. chain.ChainPolicy.ExtraStore, .. chain.ChainElements.Skip(1).Select(static element => element.Certificate)];

		// An authority certificate is public data that anyone can send along, so it counts only with a path from the certificate of the server to it.
		return sent.Any(issuer => IsPinned(options, issuer) && IsSignedUnder(options, certificate, issuer, sent));
	}

	private static bool IsSelfIssued(X509Certificate2 certificate) => certificate.SubjectName.RawData.AsSpan().SequenceEqual(certificate.IssuerName.RawData);

	// A path, valid now, from the certificate up to the authority, judged element by element. With revocation asked for, the build has to succeed against a root that is at hand, as the anchor: a platform asks no revocation for a path
	// that ends anywhere else, and may report no error for it, so the statuses of such a path say nothing. The anchor vouches for nothing here, the path counts only up to the pinned authority.
	private static bool IsSignedUnder(NetConfTlsOptions options, X509Certificate2 certificate, X509Certificate2 authority, X509Certificate2[] sent)
	{
		X509Certificate2[] roots = [.. sent.Where(IsSelfIssued)];
		using X509Chain path = new();
		path.ChainPolicy.ExtraStore.AddRange(sent);
		path.ChainPolicy.TrustMode = X509ChainTrustMode.CustomRootTrust;
		path.ChainPolicy.CustomTrustStore.AddRange(roots);
		path.ChainPolicy.DisableCertificateDownloads = true;
		path.ChainPolicy.RevocationMode = options.CheckRevocation ? X509RevocationMode.Online : X509RevocationMode.NoCheck;
		path.ChainPolicy.RevocationFlag = X509RevocationFlag.ExcludeRoot;
		path.ChainPolicy.UrlRetrievalTimeout = options.HandshakeTimeout;
		path.ChainPolicy.VerificationFlags = options.CheckRevocation ? X509VerificationFlags.NoFlag : X509VerificationFlags.AllowUnknownCertificateAuthority;
		_ = path.ChainPolicy.ApplicationPolicy.Add(new Oid(SERVER_AUTHENTICATION));
		bool built = path.Build(certificate);
		try
		{
			if (options.CheckRevocation && !(built && path.ChainElements.Count > 0 && roots.Any(root => IsSame(root, path.ChainElements[^1].Certificate))))
			{
				return false;
			}

			for (int index = 0; index < path.ChainElements.Count; index++)
			{
				X509ChainElement element = path.ChainElements[index];
				if (element.ChainElementStatus.Any(static status => (status.Status & ~UNANCHORED) != 0))
				{
					return false;
				}

				if (index > 0 && IsSame(authority, element.Certificate))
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

	private static bool IsSame(X509Certificate2 first, X509Certificate2 second) => first.RawDataMemory.Span.SequenceEqual(second.RawDataMemory.Span);
}
