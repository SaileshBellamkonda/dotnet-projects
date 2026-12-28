// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Net;
using System.Net.Security;
using System.Security.Cryptography;
using System.Security.Cryptography.X509Certificates;

namespace GoldBull.NetTiller.Protocol.RestConf;

/// <summary>
/// Tests of the trust in the certificate of a server, over certificates that are made for the run.
/// </summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class RestConfServerTrustTests : IDisposable
{
	private const string HOST = "device.example.com";

	private const SslPolicyErrors UNTRUSTED = SslPolicyErrors.RemoteCertificateChainErrors;

	private const SslPolicyErrors EVERYTHING = SslPolicyErrors.RemoteCertificateChainErrors | SslPolicyErrors.RemoteCertificateNameMismatch;

	private readonly TestCertificates _certificates = new();

	/// <inheritdoc/>
	public void Dispose() => _certificates.Dispose();

	private static RestConfTlsOptions Options(RestConfTrustMode mode, params X509Certificate2[] pinned)
	{
		// The certificates of these tests name nowhere to ask; RestConfCertificateValidationTests judges revocation.
		RestConfTlsOptions options = new() { TrustMode = mode, CheckRevocation = false };
		foreach (X509Certificate2 certificate in pinned)
		{
			options.ServerCertificatePins.Add(TestCertificates.Pin(certificate));
		}

		return options;
	}

	// What the TLS stack hands over: the certificate of the server, and a chain that holds what the server sent beside it.
	private static bool Judge(RestConfTlsOptions options, X509Certificate2 leaf, SslPolicyErrors errors, params X509Certificate2[] sent)
	{
		using X509Chain chain = new();
		chain.ChainPolicy.DisableCertificateDownloads = true;
		chain.ChainPolicy.RevocationMode = X509RevocationMode.NoCheck;
		chain.ChainPolicy.ExtraStore.AddRange(sent);
		_ = chain.Build(leaf);
		return RestConfServerTrust.IsTrusted(options, HOST, leaf, chain, errors);
	}

	/// <summary>
	/// Verifies that with the trust of the platform its result stands.
	/// </summary>
	/// <param name="errors">What the platform found.</param>
	/// <param name="trusted">Whether the server is trusted.</param>
	[Theory]
	[InlineData(SslPolicyErrors.None, true)]
	[InlineData(UNTRUSTED, false)]
	[InlineData(SslPolicyErrors.RemoteCertificateNameMismatch, false)]
	public void System_TakesTheResultOfThePlatform(SslPolicyErrors errors, bool trusted) =>
		Assert.Equal(trusted, Judge(Options(RestConfTrustMode.System), _certificates.SelfSigned(HOST), errors));

	/// <summary>
	/// Verifies that a pin on the certificate of the server identifies it, whatever its name and its validity period.
	/// </summary>
	[Fact]
	public void ALeafPin_SkipsNameAndValidity()
	{
		X509Certificate2 leaf = _certificates.SelfSigned("other.example.com", expired: true);

		Assert.True(Judge(Options(RestConfTrustMode.PinnedOnly, leaf), leaf, EVERYTHING));
	}

	/// <summary>
	/// Verifies that a certificate that no pin names is refused, whatever the platform found.
	/// </summary>
	[Fact]
	public void PinnedOnly_WithoutAMatch_Refuses()
	{
		X509Certificate2 pinned = _certificates.SelfSigned(HOST);

		Assert.False(Judge(Options(RestConfTrustMode.PinnedOnly, pinned), _certificates.SelfSigned(HOST), SslPolicyErrors.None));
	}

	/// <summary>
	/// Verifies that a pin on the root or on an intermediate accepts a certificate that it signed for the host.
	/// </summary>
	/// <param name="intermediate">Whether the intermediate is pinned.</param>
	[Theory]
	[InlineData(false)]
	[InlineData(true)]
	public void AnIssuerPin_AcceptsACertificateThatItSigned(bool intermediate)
	{
		X509Certificate2 root = _certificates.Authority("root");
		X509Certificate2 issuer = _certificates.Authority("issuer", root);
		X509Certificate2 leaf = _certificates.Server(HOST, issuer);

		Assert.True(Judge(Options(RestConfTrustMode.PinnedOnly, intermediate ? issuer : root), leaf, EVERYTHING, issuer, root));
	}

	/// <summary>
	/// Verifies that the pinned authority being sent beside a certificate that it did not sign does not make that certificate trusted.
	/// </summary>
	[Fact]
	public void AnIssuerPin_RefusesALeafItDidNotSign()
	{
		X509Certificate2 root = _certificates.Authority("root");
		X509Certificate2 impostor = _certificates.Authority("root");
		RestConfTlsOptions options = Options(RestConfTrustMode.PinnedOnly, root);

		Assert.False(Judge(options, _certificates.SelfSigned(HOST), EVERYTHING, root));
		Assert.False(Judge(options, _certificates.Server(HOST, impostor), EVERYTHING, impostor, root));
	}

	/// <summary>
	/// Verifies that an authority that copies the name and the key identifier of the pinned one signs nothing that is accepted: the signature is verified.
	/// </summary>
	[Fact]
	public void AnIssuerPin_RefusesAForgedKeyIdentifier()
	{
		X509Certificate2 root = _certificates.Authority("root");
		X509Certificate2 impostor = _certificates.Authority("root", claiming: root);

		Assert.False(Judge(Options(RestConfTrustMode.PinnedOnly, root), _certificates.Server(HOST, impostor), EVERYTHING, root));
		Assert.False(Judge(Options(RestConfTrustMode.PinnedOnly, root), _certificates.Server(HOST, impostor), EVERYTHING, impostor, root));
	}

	/// <summary>
	/// Verifies that an issuer pin keeps the host name.
	/// </summary>
	[Fact]
	public void AnIssuerPin_RefusesAnotherName()
	{
		X509Certificate2 root = _certificates.Authority("root");

		Assert.False(Judge(Options(RestConfTrustMode.PinnedOnly, root), _certificates.Server("other.example.com", root), UNTRUSTED, root));
	}

	/// <summary>
	/// Verifies that an issuer pin keeps the validity period.
	/// </summary>
	[Fact]
	public void AnIssuerPin_RefusesAnExpiredLeaf()
	{
		X509Certificate2 root = _certificates.Authority("root");

		Assert.False(Judge(Options(RestConfTrustMode.PinnedOnly, root), _certificates.Server(HOST, root, expired: true), UNTRUSTED, root));
	}

	/// <summary>
	/// Verifies that a certificate that the authority issued to a client does not stand for a server.
	/// </summary>
	[Fact]
	public void AnIssuerPin_RefusesACertificateOfAClient()
	{
		X509Certificate2 root = _certificates.Authority("root");

		Assert.False(Judge(Options(RestConfTrustMode.PinnedOnly, root), _certificates.Server(HOST, root, usage: "1.3.6.1.5.5.7.3.2"), UNTRUSTED, root));
	}

	/// <summary>
	/// Verifies that both the platform and a pin are needed.
	/// </summary>
	[Fact]
	public void SystemAndPinned_NeedsBoth()
	{
		X509Certificate2 root = _certificates.Authority("root");
		X509Certificate2 leaf = _certificates.Server(HOST, root);

		Assert.True(Judge(Options(RestConfTrustMode.SystemAndPinned, leaf), leaf, SslPolicyErrors.None));
		Assert.True(Judge(Options(RestConfTrustMode.SystemAndPinned, root), leaf, SslPolicyErrors.None, root));
		Assert.False(Judge(Options(RestConfTrustMode.SystemAndPinned, leaf), leaf, UNTRUSTED));
		Assert.False(Judge(Options(RestConfTrustMode.SystemAndPinned, _certificates.SelfSigned(HOST)), leaf, SslPolicyErrors.None, root));
	}

	/// <summary>
	/// Verifies that the name that is asked for may be written as an address in brackets or end in a dot, and that a name that cannot be compared names nothing and throws nothing.
	/// </summary>
	/// <param name="named">What the certificate names.</param>
	/// <param name="host">The host that was asked for.</param>
	/// <param name="trusted">Whether the server is trusted.</param>
	[Theory]
	[InlineData("::1", "[::1]", true)]
	[InlineData(HOST, HOST + ".", true)]
	[InlineData("*.example.com", HOST, true)]
	[InlineData(HOST, "", false)]
	[InlineData(HOST, "not a host", false)]
	public void TheNameThatIsAskedFor_IsComparedAsWritten(string named, string host, bool trusted) =>
		Assert.Equal(trusted, RestConfServerTrust.IsTrusted(Options(RestConfTrustMode.System), host, _certificates.SelfSigned(named), chain: null, SslPolicyErrors.None));

	/// <summary>
	/// Verifies that a server without a certificate is never trusted, and that the option that accepts any certificate does so.
	/// </summary>
	[Fact]
	public void TheUntrustedOption_AcceptsACertificate_ButNotItsAbsence()
	{
		RestConfTlsOptions options = new() { AllowUntrustedServerCertificate = true };

		Assert.True(Judge(options, _certificates.SelfSigned("other.example.com"), EVERYTHING));
		Assert.False(RestConfServerTrust.IsTrusted(options, HOST, certificate: null, chain: null, SslPolicyErrors.RemoteCertificateNotAvailable));
	}
}
