// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Diagnostics.CodeAnalysis;
using System.Net;
using System.Net.Sockets;
using System.Text;

using GoldBull.Ssh.Carriers.Proxy.Doubles;

namespace GoldBull.Ssh.Carriers.Proxy;

/// <summary>What the proxy carriers do with a proxy that is not to be trusted, and with a target that they cannot name.</summary>
/// <remarks>Specification: RFC 1928 sections 3 to 6; RFC 1929 section 2; RFC 9110 sections 9.3.6, 11.7.1 and 15.2.</remarks>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class ProxyCarrierTests : IDisposable
{
	private const string OK = "HTTP/1.1 200 OK\r\n\r\n";
	private const string PASSWORD = "s3cret-word";

	private static readonly byte[] Succeeded = [5, 0, 0, 1, 0, 0, 0, 0, 0, 0];

	private readonly CancellationTokenSource _timeout = CancellationTokenSource.CreateLinkedTokenSource(TestContext.Current.CancellationToken);

	public ProxyCarrierTests() => _timeout.CancelAfter(TimeSpan.FromSeconds(30));

	private CancellationToken Token => _timeout.Token;

	private static DnsEndPoint Server => new(PeerSshServer.HOST, 22);

	private static NetworkCredential Alice => new("alice", PASSWORD);

	// What a proxy would be told must mean one host and nothing else, so nothing is written for any other target.
	[Theory]
	[InlineData("host:1")]
	[InlineData("user@host")]
	[InlineData("host/path")]
	[InlineData("caf\u00e9.example")]
	[InlineData("host\r\n")]
	[InlineData("not::an::address")]
	[Trait("Case", "TC-HTTPC-016")]
	public async Task TargetThatIsNoHostName_IsRefusedBeforeTheProxyIsReached(string host)
	{
		ScriptedProxy proxy = new();

		foreach (ISshCarrierConnector connector in new ISshCarrierConnector[] { Socks(proxy), Http(proxy) })
		{
			await Assert.ThrowsAnyAsync<SshCarrierException>(() => connector.ConnectAsync(new DnsEndPoint(host, 22), Token).AsTask());
		}

		Assert.Empty(proxy.Targets);
	}

	[Fact]
	[Trait("Case", "TC-HTTPC-017")]
	public async Task TargetBeyondWhatTheProtocolsCarry_IsRefused()
	{
		ScriptedProxy proxy = new();

		foreach (ISshCarrierConnector connector in new ISshCarrierConnector[] { Socks(proxy), Http(proxy) })
		{
			await Assert.ThrowsAnyAsync<SshCarrierException>(() => connector.ConnectAsync(new DnsEndPoint(new string('a', 256), 22), Token).AsTask());
			await Assert.ThrowsAnyAsync<SshCarrierException>(() => connector.ConnectAsync(new DnsEndPoint(PeerSshServer.HOST, 0), Token).AsTask());
			await Assert.ThrowsAnyAsync<SshCarrierException>(() => connector.ConnectAsync(new IPEndPoint(IPAddress.Loopback, 0), Token).AsTask());
			await Assert.ThrowsAnyAsync<SshCarrierException>(() => connector.ConnectAsync(new OtherEndPoint(), Token).AsTask());
		}

		Assert.Empty(proxy.Targets);
	}

	[Theory]
	[InlineData("192.0.2.7", new byte[] { 1, 192, 0, 2, 7 })]
	[InlineData("2001:db8::1", new byte[] { 4, 0x20, 1, 0x0d, 0xb8, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 1 })]
	[Trait("Case", "TC-SOCKS-025")]
	public async Task AddressTarget_IsSentAsAnAddress(string host, byte[] expected)
	{
		ArgumentNullException.ThrowIfNull(expected);

		foreach (EndPoint target in new EndPoint[] { new DnsEndPoint(host, 2222), new IPEndPoint(IPAddress.Parse(host), 2222) })
		{
			ScriptedProxy proxy = new();
			Task<ISshCarrier> connect = Socks(proxy).ConnectAsync(target, Token).AsTask();
			await using InMemoryCarrier end = await GreetedAsync(proxy);

			Assert.Equal([5, 1, 0, .. expected, 8, 174], await end.ReadAsync(expected.Length + 5, Token));
			await end.SendAsync(Succeeded, Token);
			await using ISshCarrier carrier = await connect;
			Assert.Equal(target, carrier.RemoteEndPoint);
		}
	}

	// The reply is read to its end and no further, whatever the kind of the address in it.
	[Theory]
	[InlineData(new byte[] { 1, 10, 0, 0, 1 })]
	[InlineData(new byte[] { 3, 5, (byte)'p', (byte)'r', (byte)'o', (byte)'x', (byte)'y' })]
	[InlineData(new byte[] { 3, 0 })]
	[InlineData(new byte[] { 4, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 1 })]
	[Trait("Case", "TC-SOCKS-025")]
	public async Task BytesBehindTheReply_AreTheFirstOfTheCarrier(byte[] bound)
	{
		ScriptedProxy proxy = new();
		Task<ISshCarrier> connect = Socks(proxy).ConnectAsync(Server, Token).AsTask();
		await using InMemoryCarrier end = await GreetedAsync(proxy);
		await end.ReadConnectByNameAsync(Token);

		await end.SendAsync([5, 0, 0, .. bound, 0, 22, .. "SSH-2.0-peer\r\n"u8], Token);
		await using ISshCarrier carrier = await connect;

		Assert.Equal("SSH-2.0-peer\r\n", await carrier.ReadTextAsync(14, Token));
	}

	[Theory]
	[InlineData(new byte[] { 4, 0 })]
	[InlineData(new byte[] { 5, 2 })]
	[InlineData(new byte[] { 5, 1 })]
	[InlineData(new byte[] { 5 })]
	[Trait("Case", "TC-SOCKS-024")]
	public async Task ChoiceThatWasNotOffered_FailsBeforeTheRequest(byte[] choice)
	{
		ScriptedProxy proxy = new();
		Task<ISshCarrier> connect = Socks(proxy).ConnectAsync(Server, Token).AsTask();
		await using InMemoryCarrier end = await proxy.AcceptAsync(Token);
		await end.ReadGreetingAsync(Token);

		await end.SendAsync(choice, Token);
		await end.CompleteWritesAsync(Token);

		await AssertFailsAsync(connect, SshSocks5CarrierConnector.LAYER_NAME);
		Assert.Empty(await end.ReadToCloseAsync(Token));
	}

	[Theory]
	[InlineData(new byte[] { 4, 0, 0, 1, 0, 0, 0, 0, 0, 0 })]
	[InlineData(new byte[] { 5, 0, 1, 1, 0, 0, 0, 0, 0, 0 })]
	[InlineData(new byte[] { 5, 0, 0, 2, 0, 0, 0, 0, 0, 0 })]
	[InlineData(new byte[] { 5, 0, 0, 1, 0, 0 })]
	[InlineData(new byte[] { 5, 0, 0, 3, 200, 1 })]
	[Trait("Case", "TC-SOCKS-026")]
	public async Task ReplyThatCannotBeRead_Fails(byte[] reply)
	{
		ScriptedProxy proxy = new();
		Task<ISshCarrier> connect = Socks(proxy).ConnectAsync(Server, Token).AsTask();
		await using InMemoryCarrier end = await GreetedAsync(proxy);
		await end.ReadConnectByNameAsync(Token);

		await end.SendAsync(reply, Token);
		await end.CompleteWritesAsync(Token);

		await AssertFailsAsync(connect, SshSocks5CarrierConnector.LAYER_NAME);
		Assert.Empty(await end.ReadToCloseAsync(Token));
	}

	[Theory]
	[InlineData(new byte[] { 1, 1 })]
	[InlineData(new byte[] { 5, 0 })]
	[Trait("Case", "TC-SOCKS-027")]
	public async Task RefusedPassword_FailsWithoutARequestAndIsInNoMessage(byte[] status)
	{
		RecordingLogger logger = new();
		ScriptedProxy proxy = new();
		Task<ISshCarrier> connect = Socks(proxy, Alice, logger).ConnectAsync(Server, Token).AsTask();
		await using InMemoryCarrier end = await proxy.AcceptAsync(Token);
		await end.ReadGreetingAsync(Token);
		await end.SendAsync([5, 2], Token);
		await end.ReadAsync(19, Token);

		await end.SendAsync(status, Token);

		SshCarrierException failed = await AssertFailsAsync(connect, SshSocks5CarrierConnector.LAYER_NAME);
		Assert.Empty(await end.ReadToCloseAsync(Token));
		Assert.DoesNotContain(PASSWORD, failed.ToString() + logger.Text, StringComparison.Ordinal);
		Assert.Contains(ScriptedProxy.HOST, failed.Message, StringComparison.Ordinal);
	}

	[Fact]
	[Trait("Case", "TC-SOCKS-026")]
	public async Task SilentSocksProxy_IsGivenUpAfterThirtySeconds()
	{
		ManualTimeProvider time = new();
		ScriptedProxy proxy = new();
		SshSocks5CarrierConnector connector = new(new SshSocks5ProxyOptions { Proxy = ScriptedProxy.Address, TimeProvider = time }, proxy);
		Task<ISshCarrier> connect = connector.ConnectAsync(Server, Token).AsTask();
		await using InMemoryCarrier end = await proxy.AcceptAsync(Token);
		await end.ReadGreetingAsync(Token);

		time.Advance(TimeSpan.FromSeconds(30));

		await AssertFailsAsync(connect, SshSocks5CarrierConnector.LAYER_NAME);
		Assert.Empty(await end.ReadToCloseAsync(Token));
	}

	// The caller's own cancellation is not a failure of the proxy.
	[Fact]
	[Trait("Case", "TC-CARRIER-004")]
	public async Task CancelledConnect_IsCancelled()
	{
		ScriptedProxy proxy = new();
		using CancellationTokenSource asked = CancellationTokenSource.CreateLinkedTokenSource(Token);
		Task<ISshCarrier> connect = Http(proxy).ConnectAsync(Server, asked.Token).AsTask();
		await using InMemoryCarrier end = await proxy.AcceptAsync(Token);
		await end.ReadRequestAsync(Token);

		await asked.CancelAsync();

		await Assert.ThrowsAnyAsync<OperationCanceledException>(() => connect);
		Assert.Empty(await end.ReadToCloseAsync(Token));
	}

	// An interim answer comes before the one that counts (RFC 9110 section 15.2).
	[Fact]
	[Trait("Case", "TC-HTTPC-003")]
	public async Task InterimAnswer_IsReadPast()
	{
		ScriptedProxy proxy = new();
		Task<ISshCarrier> connect = Http(proxy).ConnectAsync(Server, Token).AsTask();
		await using InMemoryCarrier end = await proxy.AcceptAsync(Token);
		await end.ReadRequestAsync(Token);

		await end.SendAsync("HTTP/1.1 100 Continue\r\n\r\nHTTP/1.1 200 OK\r\n\r\nSSH-2.0-peer\r\n", Token);
		await using ISshCarrier carrier = await connect;

		Assert.Equal("SSH-2.0-peer\r\n", await carrier.ReadTextAsync(14, Token));
		Assert.Equal(Server, carrier.RemoteEndPoint);
	}

	[Theory]
	[InlineData("HTTP/1.1 200 OK\n\n")]
	[InlineData("HTTP/1.1 101 Switching Protocols\r\n\r\n")]
	[InlineData("HTTP/2.0 200 OK\r\n\r\n")]
	[InlineData("HTTP/1.1 2000 OK\r\n\r\n")]
	[InlineData("HTTP/1.1 099 Low\r\n\r\n")]
	[InlineData("\r\nHTTP/1.1 200 OK\r\n\r\n")]
	[InlineData("SSH-2.0-peer\r\n\r\n")]
	[Trait("Case", "TC-HTTPC-021")]
	public async Task AnswerThatIsNoAnswer_Fails(string answer)
	{
		ScriptedProxy proxy = new();
		Task<ISshCarrier> connect = Http(proxy).ConnectAsync(Server, Token).AsTask();
		await using InMemoryCarrier end = await proxy.AcceptAsync(Token);
		await end.ReadRequestAsync(Token);

		await end.SendAsync(answer, Token);

		await AssertFailsAsync(connect, SshHttpConnectCarrierConnector.LAYER_NAME);
	}

	[Fact]
	[Trait("Case", "TC-HTTPC-022")]
	public async Task InterimAnswersWithoutEnd_FailAtTheLimit()
	{
		ScriptedProxy proxy = new();
		SshHttpConnectCarrierConnector connector = new(
			new SshHttpConnectProxyOptions { Proxy = ScriptedProxy.Address, MaximumResponseHeaderLength = 256 }, proxy);
		Task<ISshCarrier> connect = connector.ConnectAsync(Server, Token).AsTask();
		await using InMemoryCarrier end = await proxy.AcceptAsync(Token);
		await end.ReadRequestAsync(Token);

		await end.SendAsync(string.Concat(Enumerable.Repeat("HTTP/1.1 100 Continue\r\n\r\n", 20)), Token);

		await AssertFailsAsync(connect, SshHttpConnectCarrierConnector.LAYER_NAME);
	}

	// Only a challenge of the Basic scheme gets the password, however the schemes are listed.
	[Theory]
	[InlineData("Proxy-Authenticate: Negotiate, Basic realm=\"a\"", true)]
	[InlineData("Proxy-Authenticate: Negotiate\r\nproxy-authenticate: basic", true)]
	[InlineData("Proxy-Authenticate: Digest realm=\"a\",\r\n\tBasic realm=\"b\"", true)]
	[InlineData("Proxy-Authenticate: Digest qop=\"auth, Basic realm\"", false)]
	[InlineData("Proxy-Authenticate: Digest realm=\"a\\\", Basic\"", false)]
	[InlineData("Proxy-Authenticate: Basics realm=\"a\"", false)]
	[InlineData("Proxy-Authenticate: Bearer", false)]
	[InlineData("WWW-Authenticate: Basic realm=\"a\"", false)]
	[Trait("Case", "TC-HTTPC-012")]
	public async Task Credential_GoesOnlyToABasicChallenge(string fields, bool sent)
	{
		ScriptedProxy proxy = new();
		Task<ISshCarrier> connect = Http(proxy, Alice).ConnectAsync(Server, Token).AsTask();
		await using InMemoryCarrier first = await proxy.AcceptAsync(Token);
		await first.ReadRequestAsync(Token);

		await first.SendAsync($"HTTP/1.1 407 Proxy Authentication Required\r\n{fields}\r\n\r\n", Token);

		if (sent)
		{
			await using InMemoryCarrier second = await proxy.AcceptAsync(Token);
			Assert.Contains("\r\nProxy-Authorization: Basic ", await second.ReadRequestAsync(Token), StringComparison.Ordinal);
			await second.SendAsync(OK, Token);
			await using ISshCarrier carrier = await connect;
		}
		else
		{
			SshCarrierException failed = await AssertFailsAsync(connect, SshHttpConnectCarrierConnector.LAYER_NAME);
			Assert.Equal(407, Assert.IsType<SshHttpConnectException>(failed).StatusCode);
			Assert.Single(proxy.Targets);
		}

		Assert.Empty(await first.ReadToCloseAsync(Token));
	}

	// A proxy reached through another: what fails below keeps its own name.
	[Fact]
	[Trait("Case", "TC-CARRIER-006")]
	public async Task ProxyBehindAProxy_FailsNamingTheLayerThatFailed()
	{
		ScriptedProxy proxy = new();
		SshSocks5CarrierConnector below = Socks(proxy);
		SshHttpConnectCarrierConnector above = new(new SshHttpConnectProxyOptions { Proxy = new DnsEndPoint("inner.example", 8080) }, below);
		Task<ISshCarrier> connect = above.ConnectAsync(Server, Token).AsTask();
		await using InMemoryCarrier end = await GreetedAsync(proxy);
		Assert.Equal(("inner.example", 8080), await end.ReadConnectByNameAsync(Token));

		await end.SendReplyAsync(5, Token);

		await AssertFailsAsync(connect, SshSocks5CarrierConnector.LAYER_NAME);
	}

	[Fact]
	[Trait("Case", "TC-SOCKS-025")]
	public async Task WithoutAConnectorOfItsOwn_TheProxyIsReachedOverTcp()
	{
		using TcpListener listener = new(IPAddress.Loopback, 0);
		listener.Start();
		SshSocks5CarrierConnector connector = new(new SshSocks5ProxyOptions { Proxy = listener.LocalEndpoint });
		Task<ISshCarrier> connect = connector.ConnectAsync(Server, Token).AsTask();
		using Socket proxy = await listener.AcceptSocketAsync(Token);
		await using NetworkStream stream = new(proxy);
		byte[] greeting = new byte[3];
		await stream.ReadExactlyAsync(greeting, Token);
		await stream.WriteAsync(new byte[] { 5, 0 }, Token);
		await stream.ReadExactlyAsync(new byte[7 + PeerSshServer.HOST.Length], Token);
		await stream.WriteAsync((byte[])[.. Succeeded, .. "hello"u8], Token);
		await using ISshCarrier carrier = await connect;

		Assert.Equal("hello", await carrier.ReadTextAsync(5, Token));
		await carrier.CompleteWritesAsync(Token);
		Assert.Equal(0, await stream.ReadAsync(new byte[1], Token));
	}

	[Fact]
	[Trait("Case", "TC-CARRIER-004")]
	public async Task ProxyThatNothingListensOn_FailsNamingTheProxyLayer()
	{
		using Socket taken = new(AddressFamily.InterNetwork, SocketType.Stream, ProtocolType.Tcp);
		taken.Bind(new IPEndPoint(IPAddress.Loopback, 0));
		SshHttpConnectCarrierConnector connector = new(new SshHttpConnectProxyOptions { Proxy = taken.LocalEndPoint! });

		await AssertFailsAsync(connector.ConnectAsync(Server, Token).AsTask(), SshHttpConnectCarrierConnector.LAYER_NAME);
	}

	// What fails above TCP on the way to the proxy, such as TLS to it, is not the proxy refusing.
	[Fact]
	[Trait("Case", "TC-CARRIER-006")]
	public async Task LayerAboveTcpThatFailsOnTheWayToTheProxy_KeepsItsName()
	{
		SshCarrierException below = new("The certificate is not trusted.") { Layer = "tls" };
		SshHttpConnectCarrierConnector connector = new(
			new SshHttpConnectProxyOptions { Proxy = ScriptedProxy.Address }, new UnreachableProxy(below));

		Assert.Same(below, await AssertFailsAsync(connector.ConnectAsync(Server, Token).AsTask(), "tls"));
	}

	[Theory]
	[InlineData("", PASSWORD)]
	[InlineData("alice", "")]
	[InlineData("", "")]
	[Trait("Case", "TC-SOCKS-027")]
	public void CredentialSocksCannotCarry_IsRefused(string user, string password)
	{
		ScriptedProxy proxy = new();

		Assert.Throws<ArgumentException>(() => Socks(proxy, new NetworkCredential(user, password)));
		Assert.Throws<ArgumentException>(() => Socks(proxy, new NetworkCredential(new string('u', 256), PASSWORD)));
		Assert.Throws<ArgumentException>(() => Socks(proxy, new NetworkCredential("alice", new string('\u00e9', 128))));

		// Half a character, which an attribute cannot carry, has no UTF-8 form.
		Assert.Throws<ArgumentException>(() => Socks(proxy, new NetworkCredential("alice", new string('\ud800', 1))));
		Assert.Throws<ArgumentException>(() => Http(proxy, new NetworkCredential("alice", new string('\ud800', 1))));
	}

	[Fact]
	[Trait("Case", "TC-CARRIER-004")]
	public void SettingsThatCannotBeUsed_AreRefused()
	{
		Assert.Throws<ArgumentException>(() => new SshSocks5CarrierConnector(new SshSocks5ProxyOptions { Proxy = new OtherEndPoint() }));
		Assert.Throws<ArgumentException>(() => new SshHttpConnectCarrierConnector(new SshHttpConnectProxyOptions { Proxy = new OtherEndPoint() }));
		Assert.Throws<ArgumentException>(
			() => new SshSocks5CarrierConnector(new SshSocks5ProxyOptions { Proxy = ScriptedProxy.Address, HandshakeTimeout = TimeSpan.Zero }));
		Assert.Throws<ArgumentException>(
			() => new SshHttpConnectCarrierConnector(new SshHttpConnectProxyOptions { Proxy = ScriptedProxy.Address, MaximumResponseHeaderLength = 0 }));
	}

	// Both connects run over a real TCP connection, since that is what the warning is about.
	[Theory]
	[InlineData(false)]
	[InlineData(true)]
	[Trait("Case", "TC-CARRIER-004")]
	public async Task CredentialSentOverPlainTcp_IsWarnedOfOnce(bool socks)
	{
		using TcpListener listener = new(IPAddress.Loopback, 0);
		listener.Start();
		RecordingLogger logger = new();
		IPEndPoint address = (IPEndPoint)listener.LocalEndpoint;
		ISshCarrierConnector connector = socks
			? new SshSocks5CarrierConnector(new SshSocks5ProxyOptions { Proxy = address, Credential = Alice, Logger = logger })
			: new SshHttpConnectCarrierConnector(new SshHttpConnectProxyOptions { Proxy = address, Credential = Alice, Logger = logger });

		for (int connect = 0; connect < 2; connect++)
		{
			Task<ISshCarrier> connecting = connector.ConnectAsync(Server, Token).AsTask();
			await (socks ? AnswerSocksAsync(listener) : AnswerHttpAsync(listener));
			await using ISshCarrier carrier = await connecting;
		}

		Assert.Single(logger.Text.Split('\n'), static line => line.Contains("not encrypted", StringComparison.Ordinal));
		Assert.DoesNotContain(PASSWORD, logger.Text, StringComparison.Ordinal);
	}

	// A connector of the caller's own may well encrypt, so nothing is said of it.
	[Fact]
	[Trait("Case", "TC-CARRIER-004")]
	public async Task CredentialSentThroughAnotherConnector_IsNotWarnedOf()
	{
		RecordingLogger logger = new();
		ScriptedProxy proxy = new();
		Task<ISshCarrier> connect = Socks(proxy, Alice, logger).ConnectAsync(Server, Token).AsTask();
		await using InMemoryCarrier end = await proxy.AcceptAsync(Token);
		await end.ReadGreetingAsync(Token);
		await end.SendAsync([5, 2], Token);
		await end.ReadAsync(19, Token);
		await end.SendAsync([1, 0], Token);
		await end.ReadConnectByNameAsync(Token);
		await end.SendAsync(Succeeded, Token);
		await using ISshCarrier carrier = await connect;

		Assert.DoesNotContain("not encrypted", logger.Text, StringComparison.Ordinal);
	}

	public void Dispose() => _timeout.Dispose();

	// A SOCKS5 proxy that asks for the password and takes it: greeting, password and request of the test's sizes.
	private async Task AnswerSocksAsync(TcpListener listener)
	{
		using TcpClient accepted = await listener.AcceptTcpClientAsync(Token);
		NetworkStream stream = accepted.GetStream();
		await stream.ReadExactlyAsync(new byte[4], Token);
		await stream.WriteAsync(new byte[] { 5, 2 }, Token);
		await stream.ReadExactlyAsync(new byte[19], Token);
		await stream.WriteAsync(new byte[] { 1, 0 }, Token);
		await stream.ReadExactlyAsync(new byte[21], Token);
		await stream.WriteAsync(Succeeded, Token);
	}

	// An HTTP proxy that challenges the first request and opens the tunnel for the second.
	private async Task AnswerHttpAsync(TcpListener listener)
	{
		using (TcpClient challenged = await listener.AcceptTcpClientAsync(Token))
		{
			await ReadHeadAsync(challenged.GetStream());
			await challenged.GetStream().WriteAsync(
				"HTTP/1.1 407 Proxy Authentication Required\r\nProxy-Authenticate: Basic realm=\"proxy\"\r\nContent-Length: 0\r\n\r\n"u8.ToArray(),
				Token);
		}

		using TcpClient accepted = await listener.AcceptTcpClientAsync(Token);
		await ReadHeadAsync(accepted.GetStream());
		await accepted.GetStream().WriteAsync(Encoding.ASCII.GetBytes(OK), Token);
	}

	private async Task ReadHeadAsync(NetworkStream stream)
	{
		StringBuilder head = new();
		byte[] octet = new byte[1];

		while (!head.ToString().EndsWith("\r\n\r\n", StringComparison.Ordinal) && await stream.ReadAsync(octet, Token) > 0)
		{
			head.Append((char)octet[0]);
		}
	}

	private static SshSocks5CarrierConnector Socks(ScriptedProxy proxy, NetworkCredential? credential = null, RecordingLogger? logger = null) =>
		new(new SshSocks5ProxyOptions { Proxy = ScriptedProxy.Address, Credential = credential, Logger = logger }, proxy);

	private static SshHttpConnectCarrierConnector Http(ScriptedProxy proxy, NetworkCredential? credential = null) =>
		new(new SshHttpConnectProxyOptions { Proxy = ScriptedProxy.Address, Credential = credential }, proxy);

	private static async Task<SshCarrierException> AssertFailsAsync(Task<ISshCarrier> connect, string layer)
	{
		SshCarrierException failed = await Assert.ThrowsAnyAsync<SshCarrierException>(() => connect);
		Assert.Equal(layer, failed.Layer);

		return failed;
	}

	// Takes the connect of a client that offers no authentication, and chooses that.
	private async Task<InMemoryCarrier> GreetedAsync(ScriptedProxy proxy)
	{
		InMemoryCarrier end = await proxy.AcceptAsync(Token);
		await end.ReadGreetingAsync(Token);
		await end.SendAsync([5, 0], Token);

		return end;
	}

	private sealed class OtherEndPoint : EndPoint;
}
