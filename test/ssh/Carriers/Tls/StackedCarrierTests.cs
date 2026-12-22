// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Diagnostics.CodeAnalysis;
using System.Net;
using System.Security.Cryptography.X509Certificates;
using System.Text;

using GoldBull.Ssh.Carriers.Proxy;
using GoldBull.Ssh.Carriers.Tls.Doubles;

namespace GoldBull.Ssh.Carriers.Tls;

/// <summary>
/// TLS inside an HTTP CONNECT tunnel.
/// </summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
[SuppressMessage("Reliability", "CA2000:Dispose objects before losing scope", Justification = "The carrier on top owns the one under it.")]
[Trait("Category", "Pending")]
public sealed class StackedCarrierTests : IDisposable
{
	private const byte TLS_HANDSHAKE = 0x16;

	private readonly CancellationTokenSource _timeout = CancellationTokenSource.CreateLinkedTokenSource(TestContext.Current.CancellationToken);
	private readonly X509Certificate2 _authority = TestCertificates.Authority();

	public StackedCarrierTests() => _timeout.CancelAfter(TimeSpan.FromSeconds(30));

	private CancellationToken Token => _timeout.Token;

	private static DnsEndPoint Server => new(PeerSshServer.HOST, 22);

	[Fact]
	[Trait("Case", "TC-CARRIER-005")]
	public async Task LayersAreSetUp_OutermostFirst()
	{
		using X509Certificate2 certificate = TestCertificates.Server(_authority);
		await using PeerSshServer server = new();
		InMemoryCarrierConnector network = new();
		Task<ISshCarrier> connect = Stack(network).ConnectAsync(Server, Token).AsTask();
		InMemoryCarrier proxy = await network.AcceptAsync(Token);

		string request = await ReadRequestAsync(proxy);
		await proxy.Stream.WriteAsync("HTTP/1.1 200 OK\r\n\r\n"u8.ToArray(), Token);
		TappedCarrier tunnel = new(proxy);
		await using ISshCarrier accepted = await new SshTlsCarrierLayer(new SshTlsServerOptions { Certificate = certificate }).AcceptAsync(tunnel, Token);
		await using ISshCarrier client = await connect;
		(SshConnection connection, _) = await server.ConnectAsync(client, accepted, Token);
		SshRequestReply reply = await connection.SendGlobalRequestAsync(new SshRequest("ping@goldbull.test", default, WantReply: true), Token);

		Assert.StartsWith("CONNECT server.example:22 ", request, StringComparison.Ordinal);
		Assert.Equal(TLS_HANDSHAKE, tunnel.CopySeen()[0]);
		Assert.False(reply.Succeeded);
	}

	[Fact]
	[Trait("Case", "TC-CARRIER-006")]
	public async Task FailureOfEitherLayer_NamesThatLayer()
	{
		using X509Certificate2 wrong = TestCertificates.Server(_authority, host: "other.example");
		InMemoryCarrierConnector network = new();
		SshTlsCarrierConnector stack = Stack(network);

		Task<ISshCarrier> refused = stack.ConnectAsync(Server, Token).AsTask();
		InMemoryCarrier first = await network.AcceptAsync(Token);
		await ReadRequestAsync(first);
		await first.Stream.WriteAsync("HTTP/1.1 403 Forbidden\r\n\r\n"u8.ToArray(), Token);
		SshCarrierException atProxy = await Assert.ThrowsAnyAsync<SshCarrierException>(() => refused);

		Task<ISshCarrier> mistrusted = stack.ConnectAsync(Server, Token).AsTask();
		InMemoryCarrier second = await network.AcceptAsync(Token);
		await ReadRequestAsync(second);
		await second.Stream.WriteAsync("HTTP/1.1 200 OK\r\n\r\n"u8.ToArray(), Token);
		Task<ISshCarrier> serve = new SshTlsCarrierLayer(new SshTlsServerOptions { Certificate = wrong }).AcceptAsync(second, Token).AsTask();
		SshCarrierException atTls = await Assert.ThrowsAnyAsync<SshCarrierException>(() => mistrusted);

		Assert.Equal(SshHttpConnectCarrierConnector.LAYER_NAME, atProxy.Layer);
		Assert.Equal(SshTlsCarrierConnector.LAYER_NAME, atTls.Layer);
	}

	public void Dispose()
	{
		_authority.Dispose();
		_timeout.Dispose();
	}

	private SshTlsCarrierConnector Stack(ISshCarrierConnector network)
	{
		SshTlsClientOptions options = new() { RevocationMode = X509RevocationMode.NoCheck };
		options.TrustedRoots.Add(_authority);
		SshHttpConnectCarrierConnector proxy = new(new SshHttpConnectProxyOptions { Proxy = new DnsEndPoint("proxy.example", 3128) }, network);

		return new SshTlsCarrierConnector(options, proxy);
	}

	private async Task<string> ReadRequestAsync(InMemoryCarrier carrier)
	{
		StringBuilder request = new();
		byte[] octet = new byte[1];

		while (!request.ToString().EndsWith("\r\n\r\n", StringComparison.Ordinal) && await carrier.Stream.ReadAsync(octet, Token) > 0)
		{
			request.Append((char)octet[0]);
		}

		return request.ToString();
	}
}
