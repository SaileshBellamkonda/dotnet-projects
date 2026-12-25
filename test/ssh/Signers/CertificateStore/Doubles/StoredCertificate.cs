// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Diagnostics.CodeAnalysis;
using System.Security.Cryptography;
using System.Security.Cryptography.X509Certificates;

namespace GoldBull.Ssh.Signers.CertificateStore.Doubles;

/// <summary>A throwaway certificate in the current user's store, removed with its key when disposed.</summary>
internal sealed class StoredCertificate : IDisposable
{
	private readonly X509Certificate2 _certificate;

	private StoredCertificate(X509Certificate2 certificate, SshPublicKey publicKey)
	{
		_certificate = certificate;
		PublicKey = publicKey;

		using X509Store store = Open();
		store.Add(certificate);
	}

	public string Thumbprint => _certificate.Thumbprint;

	public SshPublicKey PublicKey { get; }

	public static StoredCertificate Rsa(bool exportable = true)
	{
		using RSA key = RSA.Create(3072);
		CertificateRequest request = new(Name(), key, HashAlgorithmName.SHA256, RSASignaturePadding.Pkcs1);

		return new StoredCertificate(Persisted(request, exportable), TestBlobs.Rsa(key));
	}

	public static StoredCertificate Ecdsa(bool exportable = true, ECCurve? curve = null)
	{
		using ECDsa key = ECDsa.Create(curve ?? ECCurve.NamedCurves.nistP256);
		CertificateRequest request = new(Name(), key, HashAlgorithmName.SHA256);

		return new StoredCertificate(Persisted(request, exportable), TestBlobs.Ecdsa(key));
	}

	/// <summary>A certificate stored without its private key.</summary>
	[SuppressMessage("Reliability", "CA2000:Dispose objects before losing scope", Justification = "The stored certificate owns it.")]
	public static StoredCertificate WithoutPrivateKey()
	{
		using ECDsa key = ECDsa.Create(ECCurve.NamedCurves.nistP256);
		CertificateRequest request = new(Name(), key, HashAlgorithmName.SHA256);
		using X509Certificate2 certificate = request.CreateSelfSigned(DateTimeOffset.UtcNow.AddDays(-1), DateTimeOffset.UtcNow.AddDays(1));

		return new StoredCertificate(X509CertificateLoader.LoadCertificate(certificate.RawData), TestBlobs.Ecdsa(key));
	}

	public void Dispose()
	{
		using (X509Store store = Open())
		{
			store.Remove(_certificate);
		}

		DeleteKeyContainer();
		_certificate.Dispose();
	}

	private static X500DistinguishedName Name() => new($"CN=GoldBull signer test {Guid.NewGuid():N}");

	// The store keeps a key only when the certificate was loaded with a persisted key set.
	private static X509Certificate2 Persisted(CertificateRequest request, bool exportable)
	{
		using X509Certificate2 certificate = request.CreateSelfSigned(DateTimeOffset.UtcNow.AddDays(-1), DateTimeOffset.UtcNow.AddDays(1));
		X509KeyStorageFlags flags = X509KeyStorageFlags.PersistKeySet | X509KeyStorageFlags.UserKeySet;

		return X509CertificateLoader.LoadPkcs12(
			certificate.Export(X509ContentType.Pkcs12),
			password: null,
			exportable ? flags | X509KeyStorageFlags.Exportable : flags);
	}

	private static X509Store Open()
	{
		X509Store store = new(StoreName.My, StoreLocation.CurrentUser);
		store.Open(OpenFlags.ReadWrite);

		return store;
	}

	// Windows keeps the key apart from the certificate; elsewhere removing the certificate removes both.
	private void DeleteKeyContainer()
	{
		if (!OperatingSystem.IsWindows() || !_certificate.HasPrivateKey)
		{
			return;
		}

		using AsymmetricAlgorithm? key = (AsymmetricAlgorithm?)_certificate.GetRSAPrivateKey() ?? _certificate.GetECDsaPrivateKey();

		if (key is RSACng rsa)
		{
			rsa.Key.Delete();
		}
		else if (key is ECDsaCng ecdsa)
		{
			ecdsa.Key.Delete();
		}
	}
}
