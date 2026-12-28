// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Security.Cryptography.X509Certificates;

namespace GoldBull.NetTiller.Protocol.NetConf;

/// <summary>The client certificate that authenticates a connection (RFC 7589 section 2 requires mutual authentication), from PEM text or from the caller.</summary>
public sealed class NetConfClientCertificateTests : IDisposable
{
	private readonly NetConfTestCertificates _certificates = new();

	public void Dispose() => _certificates.Dispose();

	private static DeviceCredentials Pem(string? certificate, string? key) => new("netops") { ClientCertificatePem = certificate, ClientCertificateKeyPem = key };

	[Fact]
	public void FromCredentials_ReadsTheLeafItsKeyAndTheRestOfTheChain()
	{
		X509Certificate2 root = _certificates.Authority("netconf-client-root");
		X509Certificate2 client = _certificates.Client(issuer: root);

		using NetConfClientCertificate loaded = NetConfClientCertificate.FromCredentials(Pem(client.ExportCertificatePem() + "\n" + root.ExportCertificatePem(), NetConfTestCertificates.KeyPem(client)));

		Assert.Equal(client.Thumbprint, loaded.Leaf.Thumbprint);
		Assert.True(loaded.Leaf.HasPrivateKey);
		Assert.Equal(root.Thumbprint, Assert.Single(loaded.Intermediates).Thumbprint);
	}

	[Theory]
	[InlineData(true)]
	[InlineData(false)]
	public void FromCredentials_TakesOneTextThatHoldsTheCertificateAndTheKey(bool inTheCertificateMember)
	{
		X509Certificate2 client = _certificates.Client();
		string both = client.ExportCertificatePem() + "\n" + NetConfTestCertificates.KeyPem(client);

		using NetConfClientCertificate loaded = NetConfClientCertificate.FromCredentials(inTheCertificateMember ? Pem(both, null) : Pem(null, both));

		Assert.Equal(client.Thumbprint, loaded.Leaf.Thumbprint);
	}

	[Theory]
	[InlineData("netconf-canary-certificate", "netconf-canary-key")]
	[InlineData(null, null)]
	[InlineData("-----BEGIN CERTIFICATE-----\nnetconfcanary\n-----END CERTIFICATE-----", "netconf-canary-key")]
	public void AnUnreadablePem_HasAFixedMessage(string? certificate, string? key)
	{
		DeviceAuthenticationException failure = Assert.Throws<DeviceAuthenticationException>(() => NetConfClientCertificate.FromCredentials(Pem(certificate, key)));

		Assert.Equal("The client certificate and its key cannot be read from the PEM texts of the credentials.", failure.Message);
		Assert.Null(failure.InnerException);
		Assert.DoesNotContain("canary", failure.ToString(), StringComparison.Ordinal);
	}

	[Fact]
	public void AKeyOfAnotherCertificate_IsRefused() =>
		Assert.Throws<DeviceAuthenticationException>(
			() => NetConfClientCertificate.FromCredentials(Pem(_certificates.Client().ExportCertificatePem(), NetConfTestCertificates.KeyPem(_certificates.Client()))));

	[Fact]
	public void TheKeyIsDisposedWithTheConnection()
	{
		X509Certificate2 client = _certificates.Client();
		NetConfClientCertificate loaded = NetConfClientCertificate.FromCredentials(Pem(client.ExportCertificatePem(), NetConfTestCertificates.KeyPem(client)));
		X509Certificate2 leaf = loaded.Leaf;

		loaded.Dispose();

		Assert.Equal(IntPtr.Zero, leaf.Handle);
	}

	[Fact]
	public void ACertificateOfTheCaller_IsUsedAndNeverDisposed()
	{
		X509Certificate2 client = _certificates.Client();

		using (NetConfClientCertificate supplied = NetConfClientCertificate.FromCaller(client))
		{
			Assert.Same(client, supplied.Leaf);
			Assert.NotNull(supplied.CreateContext());
		}

		Assert.NotEqual(IntPtr.Zero, client.Handle);
	}

	[Fact]
	public void ACertificateOfTheCallerWithoutAKey_IsRefused()
	{
		using X509Certificate2 bare = X509CertificateLoader.LoadCertificate(_certificates.Client().RawData);

		Assert.Throws<DeviceAuthenticationException>(() => NetConfClientCertificate.FromCaller(bare));
	}

	// Windows TLS cannot use a key that was only made from PEM, so it is loaded again through PKCS#12; the same step runs here.
	[Fact]
	public void Reload_KeepsTheCertificateAndItsKey()
	{
		X509Certificate2 client = _certificates.Client();
		using X509Certificate2 fromPem = X509Certificate2.CreateFromPem(client.ExportCertificatePem(), NetConfTestCertificates.KeyPem(client));

		using X509Certificate2 reloaded = NetConfClientCertificate.Reload(fromPem);

		Assert.Equal(client.Thumbprint, reloaded.Thumbprint);
		Assert.True(reloaded.HasPrivateKey);
	}
}
