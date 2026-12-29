// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Net.Security;
using System.Security.Cryptography;
using System.Security.Cryptography.X509Certificates;

namespace GoldBull.NetTiller.Protocol.NetConf;

/// <summary>
/// The certificate that authenticates one connection (RFC 7589 sections 2 and 7): read from the PEM texts of the credentials, or supplied by the caller, who keeps it.
/// </summary>
/// <remarks>
/// A certificate from PEM text is held in memory and disposed with the connection. The TLS stack of Windows cannot use such a key, so there it is loaded again through PKCS#12, which keeps it in a key file of the user profile while
/// the certificate lives; an abnormal end of the process can leave the file behind. Every failure has a fixed message and no inner exception, so that no part of a secret leaves with it.
/// </remarks>
internal sealed class NetConfClientCertificate : IDisposable
{
	private const string BAD_CERTIFICATE = "The client certificate and its key cannot be read from the PEM texts of the credentials.";

	private const string BAD_SUPPLIED = "The client certificate that was supplied has no private key, or cannot be used.";

	private readonly bool _owned;

	private NetConfClientCertificate(X509Certificate2 leaf, X509Certificate2Collection intermediates, bool owned)
	{
		Leaf = leaf;
		Intermediates = intermediates;
		_owned = owned;
	}

	internal X509Certificate2 Leaf { get; }

	internal X509Certificate2Collection Intermediates { get; }

	/// <summary>Reads the certificate, its key and the rest of its chain from the PEM texts.</summary>
	/// <param name="credentials">The resolved credentials of the call.</param>
	/// <returns>The certificate.</returns>
	/// <exception cref="DeviceAuthenticationException">The texts are missing or cannot be read.</exception>
	[SuppressMessage("Reliability", "CA2000:Dispose objects before losing scope", Justification = "The returned object owns and disposes the certificates.")]
	internal static NetConfClientCertificate FromCredentials(DeviceCredentials credentials)
	{
		// One text may hold the certificate and the key, so each member stands in for the other.
		string? certificate = NotEmpty(credentials.ClientCertificatePem) ?? NotEmpty(credentials.ClientCertificateKeyPem);
		string? key = NotEmpty(credentials.ClientCertificateKeyPem) ?? certificate;
		if (certificate is null || key is null)
		{
			throw Failure(BAD_CERTIFICATE);
		}

		try
		{
			// The first certificate is the one of the client; the rest of a chain is sent with it.
			X509Certificate2 leaf = X509Certificate2.CreateFromPem(certificate, key);
			if (OperatingSystem.IsWindows())
			{
				using X509Certificate2 fromPem = leaf;
				leaf = Reload(fromPem);
			}

			X509Certificate2Collection chain = [];
			chain.ImportFromPem(certificate);
			chain[0].Dispose();
			chain.RemoveAt(0);
			return new(leaf, chain, owned: true);
		}
		catch (Exception ex) when (ex is CryptographicException or ArgumentException)
		{
			throw Failure(BAD_CERTIFICATE);
		}
	}

	/// <summary>Takes a certificate of the caller, which is never disposed here.</summary>
	/// <param name="certificate">A certificate with its private key, for example one of a store or of a hardware module.</param>
	/// <returns>The certificate.</returns>
	/// <exception cref="DeviceAuthenticationException">The certificate has no private key.</exception>
	internal static NetConfClientCertificate FromCaller(X509Certificate2 certificate) =>
		certificate.HasPrivateKey ? new(certificate, [], owned: false) : throw Failure(BAD_SUPPLIED);

	/// <summary>Loads a certificate and its key again through PKCS#12, in the key set of the user, without a lasting or exportable key.</summary>
	/// <param name="certificate">The certificate with its key.</param>
	/// <returns>The loaded copy; the caller disposes it.</returns>
	internal static X509Certificate2 Reload(X509Certificate2 certificate)
	{
		byte[] bytes = certificate.Export(X509ContentType.Pkcs12);
		try
		{
			return X509CertificateLoader.LoadPkcs12(bytes, password: null, X509KeyStorageFlags.UserKeySet);
		}
		finally
		{
			CryptographicOperations.ZeroMemory(bytes);
		}
	}

	/// <summary>Makes what the handshake presents. It is sent whatever issuers the server names.</summary>
	/// <returns>The context.</returns>
	/// <exception cref="DeviceAuthenticationException">The platform cannot use the certificate.</exception>
	internal SslStreamCertificateContext CreateContext()
	{
		try
		{
			return SslStreamCertificateContext.Create(Leaf, Intermediates, offline: true);
		}
		catch (Exception ex) when (ex is CryptographicException or ArgumentException or NotSupportedException)
		{
			throw Failure(_owned ? BAD_CERTIFICATE : BAD_SUPPLIED);
		}
	}

	public void Dispose()
	{
		if (!_owned)
		{
			return;
		}

		Leaf.Dispose();
		foreach (X509Certificate2 intermediate in Intermediates)
		{
			intermediate.Dispose();
		}
	}

	private static string? NotEmpty(string? value) => string.IsNullOrEmpty(value) ? null : value;

	private static DeviceAuthenticationException Failure(string message) => new(message) { DeviceStateImpact = DeviceStateImpact.None };
}
