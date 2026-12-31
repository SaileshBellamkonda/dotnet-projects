// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Net;
using System.Security.Cryptography;
using System.Security.Cryptography.X509Certificates;

namespace GoldBull.NetTiller.Protocol.Gnmi.Loopback;

/// <summary>
/// The certificate of one loopback device and of its one client, made in memory and valid for a day.
/// </summary>
/// <remarks>
/// Both certificates are loaded again through PKCS#12, because the TLS stack of Windows refuses a key that was made in memory and not loaded.
/// </remarks>
internal sealed class LoopbackCertificates : IDisposable
{
	private const string CLIENT_USAGE = "1.3.6.1.5.5.7.3.2";

	private const string SERVER_USAGE = "1.3.6.1.5.5.7.3.1";

	/// <summary>Initializes a new instance of the <see cref="LoopbackCertificates"/> class.</summary>
	public LoopbackCertificates()
	{
		Server = Make("CN=localhost", SERVER_USAGE, loopbackNames: true);
		Client = Make("CN=gnmi-client", CLIENT_USAGE, loopbackNames: false);
	}

	/// <summary>Gets the self-signed certificate of the device, for 127.0.0.1 and localhost, with its key.</summary>
	public X509Certificate2 Server { get; }

	/// <summary>Gets the self-signed certificate of the client, with its key.</summary>
	public X509Certificate2 Client { get; }

	/// <summary>Gets the certificate of the client as PEM, the form a credential carries it in.</summary>
	public string ClientCertificatePem => Client.ExportCertificatePem();

	/// <summary>Gets the private key of the client as unencrypted PKCS#8 PEM.</summary>
	public string ClientKeyPem
	{
		get
		{
			using ECDsa key = Client.GetECDsaPrivateKey()!;
			return key.ExportPkcs8PrivateKeyPem();
		}
	}

	/// <inheritdoc/>
	public void Dispose()
	{
		Server.Dispose();
		Client.Dispose();
	}

	private static X509Certificate2 Make(string subject, string usage, bool loopbackNames)
	{
		using ECDsa key = ECDsa.Create(ECCurve.NamedCurves.nistP256);
		CertificateRequest request = new(subject, key, HashAlgorithmName.SHA256);
		request.CertificateExtensions.Add(new X509EnhancedKeyUsageExtension([new Oid(usage)], critical: false));
		if (loopbackNames)
		{
			SubjectAlternativeNameBuilder names = new();
			names.AddIpAddress(IPAddress.Loopback);
			names.AddDnsName("localhost");
			request.CertificateExtensions.Add(names.Build());
		}

		DateTimeOffset now = DateTimeOffset.UtcNow;
		using X509Certificate2 made = request.CreateSelfSigned(now.AddMinutes(-5), now.AddDays(1));

		return X509CertificateLoader.LoadPkcs12(made.Export(X509ContentType.Pkcs12), password: null, X509KeyStorageFlags.Exportable);
	}
}
