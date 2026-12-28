// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Net;
using System.Net.Security;
using System.Net.Sockets;
using System.Security.Cryptography.X509Certificates;

namespace GoldBull.NetTiller.Protocol.RestConf;

/// <summary>
/// Tests of a pin on an issuer over real TLS connections on the loopback address: what the handshake hands to the judgement is the name that was asked for and the certificates that the server sent.
/// </summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
[SuppressMessage("Reliability", "CA2025:Ensure tasks using 'IDisposable' instances complete before the instances are disposed", Justification = "Each test awaits its tasks before what they use is disposed.")]
public sealed class RestConfHttpExchangePinTests
{
	/// <summary>
	/// Verifies that a certificate that the pinned issuer signed for the address or the name of the device is accepted.
	/// </summary>
	/// <param name="host">The host of the request, which the certificate names.</param>
	[Theory]
	[InlineData("127.0.0.1")]
	[InlineData("localhost")]
	public async Task ACertificateOfThePinnedIssuer_ThatNamesTheHost_IsAccepted(string host) =>
		Assert.Equal(204, (await SendAsync(host, host, intermediate: true)).StatusCode);

	/// <summary>
	/// Verifies that a certificate that the pinned issuer signed for another host is a rejected identity.
	/// </summary>
	/// <param name="host">The host of the request.</param>
	/// <param name="named">The host that the certificate names.</param>
	[Theory]
	[InlineData("127.0.0.1", "other.example.com")]
	[InlineData("127.0.0.1", "127.0.0.2")]
	[InlineData("localhost", "other.example.com")]
	public async Task ACertificateOfThePinnedIssuer_ThatNamesAnotherHost_IsRejected(string host, string named) =>
		_ = await Assert.ThrowsAsync<DeviceHostKeyException>(() => SendAsync(host, named, intermediate: true));

	/// <summary>
	/// Verifies that a pin on a root that the server leaves out, as TLS allows (RFC 8446 section 4.4.2), accepts nothing: a pin is a hash, so the certificate has to arrive.
	/// </summary>
	[Fact]
	public async Task APinOnARootThatIsNotSent_IsARejectedIdentity() =>
		_ = await Assert.ThrowsAsync<DeviceHostKeyException>(() => SendAsync("localhost", "localhost", intermediate: false));

	/// <summary>
	/// Verifies that the judgement of a pin asks no address that a certificate names for the issuer that the server leaves out.
	/// </summary>
	[Fact]
	public async Task APinnedServer_WhoseCertificatesNameAnAddress_IsJudgedWithoutAskingIt()
	{
		using TcpListener named = new(IPAddress.Loopback, 0);
		named.Start();
		Uri address = new($"http://127.0.0.1:{((IPEndPoint)named.LocalEndpoint).Port}/named");

		Assert.Equal(204, (await SendAsync("localhost", "localhost", intermediate: true, address)).StatusCode);

		// A download is made while the handshake is judged, so it would be waiting here by now.
		Assert.False(named.Pending());
	}

	/// <summary>
	/// Verifies that with the revocation check a pin on an issuer whose root is not at hand accepts nothing, and asks no address: the status cannot be learned.
	/// </summary>
	[Fact]
	public async Task APinOnAnIssuerWithoutItsRoot_IsARejectedIdentity_WithTheRevocationCheck()
	{
		using TcpListener named = new(IPAddress.Loopback, 0);
		named.Start();
		Uri address = new($"http://127.0.0.1:{((IPEndPoint)named.LocalEndpoint).Port}/named");

		_ = await Assert.ThrowsAsync<DeviceHostKeyException>(() => SendAsync("localhost", "localhost", intermediate: true, address, checkRevocation: true));

		Assert.False(named.Pending());
	}

	// The server sends its certificate and the issuer; the client pins the issuer only.
	private static async Task<RestConfMessage> SendAsync(string host, string named, bool intermediate, Uri? lookup = null, bool checkRevocation = false)
	{
		using TestCertificates certificates = new();
		X509Certificate2 root = certificates.Authority("root");
		X509Certificate2 issuer = intermediate ? certificates.Authority("issuer", root, lookup: lookup) : root;
		SslStreamCertificateContext context = SslStreamCertificateContext.Create(certificates.Server(named, issuer, lookup: lookup), [issuer], offline: true);

		// The server of the framework never sends a self-signed root.
		Assert.Equal(intermediate ? 1 : 0, context.IntermediateCertificates.Count);
		using TcpListener listener = new(IPAddress.Loopback, 0);
		listener.Start();
		Task server = AnswerAsync(listener, context, TestContext.Current.CancellationToken);
		RestConfOptions options = new();
		options.Tls.TrustMode = RestConfTrustMode.PinnedOnly;
		options.Tls.ServerCertificatePins.Add(TestCertificates.Pin(issuer));
		options.Tls.CheckRevocation = checkRevocation;
		using RestConfHttpExchange exchange = new(options, TimeProvider.System);
		RestConfMessage request = new()
		{
			Method = HttpMethod.Get,
			Address = new Uri($"https://{host}:{((IPEndPoint)listener.LocalEndpoint).Port}/restconf/data"),
			Headers = RestConfMessage.HeadersOf(),
		};

		try
		{
			return await exchange.SendAsync(request, TestContext.Current.CancellationToken);
		}
		finally
		{
			// A client that refuses the certificate ends the handshake, which the server sees as a failure of its own.
			_ = await Record.ExceptionAsync(() => server);
		}
	}

	private static async Task AnswerAsync(TcpListener listener, SslStreamCertificateContext certificate, CancellationToken cancellationToken)
	{
		using Socket socket = await listener.AcceptSocketAsync(cancellationToken);
		await using NetworkStream network = new(socket, ownsSocket: false);
		await using SslStream tls = new(network, leaveInnerStreamOpen: true);
		await tls.AuthenticateAsServerAsync(new SslServerAuthenticationOptions { ServerCertificateContext = certificate }, cancellationToken);
		_ = await tls.ReadAtLeastAsync(new byte[4096], 1, cancellationToken: cancellationToken);
		await tls.WriteAsync("HTTP/1.1 204 No Content\r\nConnection: close\r\n\r\n"u8.ToArray(), cancellationToken);
		await tls.FlushAsync(cancellationToken);
	}
}
