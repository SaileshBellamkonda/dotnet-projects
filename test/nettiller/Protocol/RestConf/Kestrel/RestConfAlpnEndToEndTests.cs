// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Net;
using System.Net.Security;
using System.Net.Sockets;
using System.Reflection;
using System.Security.Cryptography.X509Certificates;
using System.Text;

using GoldBull.NetTiller.Protocol.RestConf.Kestrel;

using static GoldBull.NetTiller.Protocol.RestConf.RestConfEndToEnd;

namespace GoldBull.NetTiller.Protocol.RestConf;

/// <summary>
/// Tests of what the client offers in ALPN, against a real Kestrel service, directly and through a proxy.
/// </summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
[SuppressMessage("Reliability", "CA2000:Dispose objects before losing scope", Justification = "The fixtures and harnesses are disposed by their declarations.")]
public sealed class RestConfAlpnEndToEndTests
{
	/// <summary>
	/// Verifies that the client names the protocol that it speaks in ALPN. A server can close a connection that names none, and .NET names none for HTTP/1.1 unless the client does the handshake itself.
	/// </summary>
	/// <param name="allowHttp2">The option.</param>
	/// <param name="protocol">The protocol that the handshake settles on.</param>
	[Theory]
	[InlineData(false, "http/1.1")]
	[InlineData(true, "h2")]
	public async Task TheProtocol_IsOfferedInAlpn(bool allowHttp2, string protocol)
	{
		await using RestConfKestrelFixture fixture = await StartAsync();
		await using RestConfContractHarness harness = Harness(options =>
		{
			options.AllowHttp2 = allowHttp2;
			Pinned(TestCertificates.Pin(fixture.Certificate))(options);
		});

		RestConfResponse response = await GetAsync(harness, fixture);

		Assert.Equal(200, response.StatusCode);
		Assert.Equal(protocol, Assert.Single(fixture.NegotiatedProtocols));
	}

	/// <summary>
	/// Verifies that a request through a proxy of either kind is served: the proxy is spoken to in its own protocol, and TLS runs end to end with the device.
	/// </summary>
	/// <param name="scheme">The kind of the proxy.</param>
	/// <param name="asked">What the proxy is asked for.</param>
	[Theory]
	[InlineData("http", "CONNECT device.invalid:443 HTTP/1.1")]
	[InlineData("socks5", "device.invalid:443")]
	[SuppressMessage("Reliability", "CA2025:Do not pass IDisposable instances into unawaited tasks", Justification = "The task of the proxy is awaited before the listener is disposed.")]
	public async Task AProxy_CarriesTheRequestToTheDevice(string scheme, string asked)
	{
		await using RestConfKestrelFixture fixture = await StartAsync();
		using TcpListener proxy = new(IPAddress.Loopback, 0);
		proxy.Start();
		Task<string> tunnel = scheme == "http" ? ConnectProxyAsync(proxy, fixture.Port, Token) : SocksProxyAsync(proxy, fixture.Port, Token);
		RestConfOptions options = new() { UseProxy = true };
		Pinned(TestCertificates.Pin(fixture.Certificate))(options);
		SocketsHttpHandler handler = RestConfHttpExchange.CreateHandler(options);

		// A proxy is never used for a loopback name, so the device has another one; the proxy leads to the service.
		handler.Proxy = new WebProxy($"{scheme}://127.0.0.1:{((IPEndPoint)proxy.LocalEndpoint).Port}");
		using (RestConfHttpExchange exchange = new(handler, options, TimeProvider.System))
		{
			RestConfMessage answer = await exchange.SendAsync(new() { Method = HttpMethod.Get, Address = new Uri("https://device.invalid/restconf/data") }, Token);
			Assert.NotEqual(0, answer.StatusCode);
		}

		Assert.Equal(asked, await tunnel.WaitAsync(TimeSpan.FromSeconds(10), Token));
		_ = Assert.Single(fixture.NegotiatedProtocols);
	}

	/// <summary>
	/// Verifies that the handshake of an HTTP/1.1 connection has every TLS setting that the exchange gives its handler, so that one that is added later is not lost there.
	/// </summary>
	[Fact]
	public void TheHandshake_HasEverySettingOfTheExchange()
	{
		using TestCertificates certificates = new();
		X509Certificate2 client = certificates.Client("netops");
		DeviceCredentials credentials = new() { ClientCertificatePem = client.ExportCertificatePem(), ClientCertificateKeyPem = TestCertificates.KeyPem(client) };
		RestConfOptions options = new();
		options.Tls.CheckRevocation = true;
		SocketsHttpHandler handler = RestConfHttpExchange.CreateHandler(options);
		using RestConfHttpExchange exchange = new(handler, options, TimeProvider.System, RestConfAuthentication.Create(RestConfAuthenticationMode.Certificate, credentials));
		SslClientAuthenticationOptions untouched = new();

		SslClientAuthenticationOptions handshake = RestConfHttp11Connector.Handshake(handler.SslOptions, "device.invalid");

		// What the exchange set is what differs from options that nobody touched.
		PropertyInfo[] given =
		[
			.. typeof(SslClientAuthenticationOptions).GetProperties().Where(property => !Equals(property.GetValue(handler.SslOptions), property.GetValue(untouched))),
		];
		Assert.Superset(
			new HashSet<string> { "CertificateChainPolicy", "ClientCertificateContext", "EnabledSslProtocols", "RemoteCertificateValidationCallback" },
			new HashSet<string>(given.Select(static property => property.Name)));
		Assert.All(given, property => Assert.True(Equals(property.GetValue(handler.SslOptions), property.GetValue(handshake)), $"The handshake does not have {property.Name}."));
	}

	/// <summary>
	/// Verifies that the certificate of a device that is named by an IPv6 address is checked against the address without the brackets of the URI.
	/// </summary>
	[Fact]
	[SuppressMessage("Reliability", "CA2025:Do not pass IDisposable instances into unawaited tasks", Justification = "The task of the server is awaited before what it uses is disposed.")]
	public async Task AnIpv6Address_IsCheckedWithoutItsBrackets()
	{
		Assert.SkipUnless(Socket.OSSupportsIPv6, "The system has no IPv6.");
		await using RestConfKestrelFixture fixture = await StartAsync();
		using TcpListener listener = new(IPAddress.IPv6Loopback, 0);
		listener.Start();
		Task server = AnswerAsync(listener, fixture.Certificate, Token);
		SocketsHttpHandler handler = RestConfHttpExchange.CreateHandler(new RestConfOptions());
		string? checkedName = null;
#pragma warning disable CA5359 // The server of the test has a certificate of its own, made for this run.
		handler.SslOptions.RemoteCertificateValidationCallback = (sender, _, _, _) =>
		{
			checkedName = ((SslStream)sender).TargetHostName;
			return true;
		};
#pragma warning restore CA5359
		using RestConfHttpExchange exchange = new(handler, new RestConfOptions(), TimeProvider.System);
		Uri address = new($"https://[::1]:{((IPEndPoint)listener.LocalEndpoint).Port}/restconf/data");

		RestConfMessage answer = await exchange.SendAsync(new() { Method = HttpMethod.Get, Address = address }, Token);
		await server;

		Assert.Equal((204, "::1"), (answer.StatusCode, checkedName));
	}

	// Answers one request with status 204.
	private static async Task AnswerAsync(TcpListener listener, X509Certificate2 certificate, CancellationToken cancellationToken)
	{
		using TcpClient client = await listener.AcceptTcpClientAsync(cancellationToken);
		await using SslStream tls = new(client.GetStream());
		await tls.AuthenticateAsServerAsync(new SslServerAuthenticationOptions { ServerCertificate = certificate }, cancellationToken);
		_ = await tls.ReadAtLeastAsync(new byte[4096], 1, cancellationToken: cancellationToken);
		await tls.WriteAsync("HTTP/1.1 204 No Content\r\n\r\n"u8.ToArray(), cancellationToken);
	}

	// Serves one CONNECT: answers it and copies the bytes both ways until a side closes. Returns the request line.
	private static async Task<string> ConnectProxyAsync(TcpListener proxy, int port, CancellationToken cancellationToken)
	{
		using TcpClient client = await proxy.AcceptTcpClientAsync(cancellationToken);
		NetworkStream near = client.GetStream();
		StringBuilder head = new();
		byte[] one = new byte[1];
		while (!head.ToString().EndsWith("\r\n\r\n", StringComparison.Ordinal))
		{
			await near.ReadExactlyAsync(one, cancellationToken);
			_ = head.Append((char)one[0]);
		}

		await RelayAsync(near, "HTTP/1.1 200 Connection Established\r\n\r\n"u8.ToArray(), port, cancellationToken);
		return head.ToString().Split("\r\n")[0];
	}

	// Serves one SOCKS5 CONNECT without authentication (RFC 1928) for a domain name. Returns the name and port that were asked for, or what arrived in place of SOCKS.
	private static async Task<string> SocksProxyAsync(TcpListener proxy, int port, CancellationToken cancellationToken)
	{
		using TcpClient client = await proxy.AcceptTcpClientAsync(cancellationToken);
		NetworkStream near = client.GetStream();
		byte[] greeting = new byte[2];
		await near.ReadExactlyAsync(greeting, cancellationToken);
		if (greeting[0] != 5)
		{
			return $"first byte {greeting[0]}";
		}

		await near.ReadExactlyAsync(new byte[greeting[1]], cancellationToken);
		await near.WriteAsync(new byte[] { 5, 0 }, cancellationToken);

		// Version, command, reserved, the type of the address (3 is a name) and the length of the name.
		byte[] request = new byte[5];
		await near.ReadExactlyAsync(request, cancellationToken);
		byte[] destination = new byte[request[4] + 2];
		await near.ReadExactlyAsync(destination, cancellationToken);

		await RelayAsync(near, [5, 0, 0, 1, 0, 0, 0, 0, 0, 0], port, cancellationToken);
		return $"{Encoding.ASCII.GetString(destination, 0, request[4])}:{(destination[^2] << 8) | destination[^1]}";
	}

	// Connects to the service, sends the client the answer that opens the tunnel and copies the bytes both ways until a side closes.
	private static async Task RelayAsync(NetworkStream near, byte[] opened, int port, CancellationToken cancellationToken)
	{
		using TcpClient service = new();
		await service.ConnectAsync(IPAddress.Loopback, port, cancellationToken);
		await near.WriteAsync(opened, cancellationToken);
		NetworkStream far = service.GetStream();
		_ = await Task.WhenAny(near.CopyToAsync(far, cancellationToken), far.CopyToAsync(near, cancellationToken));
	}
}
