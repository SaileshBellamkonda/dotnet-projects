// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Diagnostics.CodeAnalysis;
using System.Net;
using System.Text;

using GoldBull.Ssh.Carriers.Proxy.Doubles;

namespace GoldBull.Ssh.Carriers.Proxy;

/// <summary>
/// Reaching a server through an HTTP proxy with CONNECT. The test speaks for the proxy.
/// </summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
[Trait("Category", "Pending")]
public sealed class HttpConnectCarrierTests : IDisposable
{
	private const string OK = "HTTP/1.1 200 OK\r\n\r\n";
	private const string CHALLENGE = "HTTP/1.1 407 Proxy Authentication Required\r\nProxy-Authenticate: Basic realm=\"proxy\"\r\nContent-Length: 0\r\n\r\n";
	private const string USER = "alice";
	private const string PASSWORD = "s3cret-word";

	private readonly CancellationTokenSource _timeout = CancellationTokenSource.CreateLinkedTokenSource(TestContext.Current.CancellationToken);

	public HttpConnectCarrierTests() => _timeout.CancelAfter(TimeSpan.FromSeconds(30));

	private CancellationToken Token => _timeout.Token;

	private static DnsEndPoint Server => new(PeerSshServer.HOST, 22);

	private static string Encoded => Convert.ToBase64String(Encoding.UTF8.GetBytes($"{USER}:{PASSWORD}"));

	[Fact]
	[Trait("Case", "TC-HTTPC-001")]
	public async Task Request_NamesTheTargetAndTheIdentificationFollowsTheAnswer()
	{
		ScriptedProxy proxy = new();
		await using PeerSshServer server = new();
		Task<ISshCarrier> connect = Connect(proxy);
		await using InMemoryCarrier end = await proxy.AcceptAsync(Token);

		string request = await end.ReadRequestAsync(Token);
		await end.SendAsync(OK, Token);
		await using ISshCarrier carrier = await connect;

		Assert.StartsWith("CONNECT server.example:22 HTTP/1.1\r\n", request, StringComparison.Ordinal);
		Assert.Contains("\r\nHost: server.example:22\r\n", request, StringComparison.OrdinalIgnoreCase);
		Task<SshTransport> transport = SshTransport.ConnectAsync(carrier, server.ClientOptions(), Token).AsTask();
		Assert.Equal("SSH-2.0-", await end.ReadTextAsync(8, Token));
	}

	[Fact]
	[Trait("Case", "TC-HTTPC-002")]
	public async Task Ipv6Target_IsWrittenInBrackets()
	{
		ScriptedProxy proxy = new();
		Task<ISshCarrier> connect = Connect(proxy, new IPEndPoint(IPAddress.Parse("2001:db8::1"), 22));
		await using InMemoryCarrier end = await proxy.AcceptAsync(Token);

		string request = await end.ReadRequestAsync(Token);
		await end.SendAsync(OK, Token);
		await using ISshCarrier carrier = await connect;

		Assert.StartsWith("CONNECT [2001:db8::1]:22 HTTP/1.1\r\n", request, StringComparison.Ordinal);
	}

	[Fact]
	[Trait("Case", "TC-HTTPC-003")]
	public Task AnyStatusOfThe200s_StartsTheTunnel() => AssertTunnelAsync("HTTP/1.1 299 Fine\r\n\r\n");

	[Fact]
	[Trait("Case", "TC-HTTPC-004")]
	public async Task RefusalStatus_FailsNamingTheProxyAndTheStatus()
	{
		ScriptedProxy proxy = new();
		Task<ISshCarrier> connect = Connect(proxy);
		await using InMemoryCarrier end = await proxy.AcceptAsync(Token);
		await end.ReadRequestAsync(Token);

		await end.SendAsync("HTTP/1.1 403 Forbidden\r\n\r\n", Token);

		SshHttpConnectException failed = await Assert.ThrowsAsync<SshHttpConnectException>(() => connect);
		Assert.Equal(403, failed.StatusCode);
		Assert.Equal(SshHttpConnectCarrierConnector.LAYER_NAME, failed.Layer);
		Assert.Contains(ScriptedProxy.HOST, failed.Message, StringComparison.Ordinal);
		Assert.Empty(await end.ReadToCloseAsync(Token));
	}

	[Fact]
	[Trait("Case", "TC-HTTPC-005")]
	public async Task Redirect_IsNotFollowed()
	{
		ScriptedProxy proxy = new();
		Task<ISshCarrier> connect = Connect(proxy);
		await using InMemoryCarrier end = await proxy.AcceptAsync(Token);
		await end.ReadRequestAsync(Token);

		await end.SendAsync("HTTP/1.1 302 Found\r\nLocation: http://other.example:3128/\r\n\r\n", Token);

		SshHttpConnectException failed = await Assert.ThrowsAsync<SshHttpConnectException>(() => connect);
		Assert.Equal(302, failed.StatusCode);
		Assert.Single(proxy.Targets);
	}

	[Fact]
	[Trait("Case", "TC-HTTPC-006")]
	public Task BodyFramingFields_AreIgnored() =>
		AssertTunnelAsync("HTTP/1.1 200 OK\r\nContent-Length: 10\r\nTransfer-Encoding: chunked\r\n\r\n");

	[Fact]
	[Trait("Case", "TC-HTTPC-007")]
	public Task DataInTheSameReadAsTheAnswer_IsNotLost() => AssertTunnelAsync(OK);

	[Fact]
	[Trait("Case", "TC-HTTPC-008")]
	public async Task NothingIsSent_BeforeTheAnswer()
	{
		ScriptedProxy proxy = new();
		Task<ISshCarrier> connect = Connect(proxy);
		await using InMemoryCarrier end = await proxy.AcceptAsync(Token);
		await end.ReadRequestAsync(Token);
		Task<byte[]> early = end.ReadAsync(1, Token);

		Assert.NotSame(early, await Task.WhenAny(early, Task.Delay(TimeSpan.FromMilliseconds(200), Token)));
		Assert.False(connect.IsCompleted);
		await end.SendAsync(OK, Token);
		await using ISshCarrier carrier = await connect;
		await carrier.SendAsync("now", Token);

		Assert.Equal("n"u8.ToArray(), await early);
	}

	[Fact]
	[Trait("Case", "TC-HTTPC-009")]
	public async Task Challenge_IsAnsweredOnceAndTheTunnelStarts()
	{
		ScriptedProxy proxy = new();
		Task<ISshCarrier> connect = Connect(proxy, credential: new NetworkCredential(USER, PASSWORD));
		await using InMemoryCarrier first = await proxy.AcceptAsync(Token);
		string unauthenticated = await first.ReadRequestAsync(Token);
		await first.SendAsync(CHALLENGE, Token);

		(InMemoryCarrier end, string retry) = await NextRequestAsync(proxy, first);
		await end.SendAsync(OK, Token);
		await using ISshCarrier carrier = await connect;

		Assert.DoesNotContain("Proxy-Authorization", unauthenticated, StringComparison.OrdinalIgnoreCase);
		Assert.Contains("\r\nProxy-Authorization: Basic ", retry, StringComparison.OrdinalIgnoreCase);
	}

	[Fact]
	[Trait("Case", "TC-HTTPC-010")]
	public async Task SecondChallenge_FailsAfterOneAttemptWithCredentials()
	{
		ScriptedProxy proxy = new();
		Task<ISshCarrier> connect = Connect(proxy, credential: new NetworkCredential(USER, PASSWORD));
		await using InMemoryCarrier first = await proxy.AcceptAsync(Token);
		await first.ReadRequestAsync(Token);
		await first.SendAsync(CHALLENGE, Token);
		(InMemoryCarrier end, _) = await NextRequestAsync(proxy, first);

		await end.SendAsync(CHALLENGE, Token);

		SshHttpConnectException failed = await Assert.ThrowsAsync<SshHttpConnectException>(() => connect);
		Assert.Equal(407, failed.StatusCode);
		Assert.Empty(await end.ReadToCloseAsync(Token));
		Assert.InRange(proxy.Targets.Count, 1, 2);
	}

	[Fact]
	[Trait("Case", "TC-HTTPC-011")]
	public async Task ChallengeWithoutCredentials_FailsWithoutARetry()
	{
		ScriptedProxy proxy = new();
		Task<ISshCarrier> connect = Connect(proxy);
		await using InMemoryCarrier end = await proxy.AcceptAsync(Token);
		await end.ReadRequestAsync(Token);

		await end.SendAsync(CHALLENGE, Token);

		SshHttpConnectException failed = await Assert.ThrowsAsync<SshHttpConnectException>(() => connect);
		Assert.Equal(407, failed.StatusCode);
		Assert.Empty(await end.ReadToCloseAsync(Token));
		Assert.Single(proxy.Targets);
	}

	[Fact]
	[Trait("Case", "TC-HTTPC-012")]
	public async Task StatusWithoutAChallenge_GetsNoCredential()
	{
		ScriptedProxy proxy = new();
		Task<ISshCarrier> connect = Connect(proxy, credential: new NetworkCredential(USER, PASSWORD));
		await using InMemoryCarrier end = await proxy.AcceptAsync(Token);
		await end.ReadRequestAsync(Token);

		await end.SendAsync("HTTP/1.1 407 Proxy Authentication Required\r\n\r\n", Token);

		await Assert.ThrowsAsync<SshHttpConnectException>(() => connect);
		Assert.Empty(await end.ReadToCloseAsync(Token));
		Assert.Single(proxy.Targets);
	}

	[Theory]
	[InlineData("ali:ce", PASSWORD)]
	[InlineData(USER, "s3cret\u0007")]
	[Trait("Case", "TC-HTTPC-013")]
	public void CredentialBasicCannotCarry_IsRefused(string user, string password)
	{
		ScriptedProxy proxy = new();

		Assert.Throws<ArgumentException>(() => Connector(proxy, new NetworkCredential(user, password)));
		Assert.Empty(proxy.Targets);
	}

	[Fact]
	[Trait("Case", "TC-HTTPC-014")]
	public async Task Credential_IsSentAsBase64OfUserAndPassword()
	{
		ScriptedProxy proxy = new();
		Task<ISshCarrier> connect = Connect(proxy, credential: new NetworkCredential(USER, PASSWORD));
		await using InMemoryCarrier first = await proxy.AcceptAsync(Token);
		await first.ReadRequestAsync(Token);
		await first.SendAsync(CHALLENGE, Token);

		(InMemoryCarrier end, string retry) = await NextRequestAsync(proxy, first);
		await end.SendAsync(OK, Token);
		await using ISshCarrier carrier = await connect;

		Assert.Contains($"\r\nProxy-Authorization: Basic {Encoded}\r\n", retry, StringComparison.Ordinal);
	}

	[Fact]
	[Trait("Case", "TC-HTTPC-015")]
	public async Task Credential_ReachesNeitherALogNorTheServer()
	{
		RecordingLogger logger = new();
		ScriptedProxy proxy = new();
		await using PeerSshServer server = new();
		Task<ISshCarrier> connect = Connect(proxy, credential: new NetworkCredential(USER, PASSWORD), logger: logger);
		await using InMemoryCarrier first = await proxy.AcceptAsync(Token);
		await first.ReadRequestAsync(Token);
		await first.SendAsync(CHALLENGE, Token);
		(InMemoryCarrier end, _) = await NextRequestAsync(proxy, first);
		await end.SendAsync(OK, Token);
		await using ISshCarrier carrier = await connect;
		TappedCarrier target = new(end);

		(SshConnection client, _) = await server.ConnectAsync(carrier, target, Token);
		SshRequestReply reply = await client.SendGlobalRequestAsync(new SshRequest("ping@goldbull.test", default, WantReply: true), Token);

		Assert.False(reply.Succeeded);
		string seen = Encoding.Latin1.GetString(target.CopySeen());
		Assert.DoesNotContain(PASSWORD, seen, StringComparison.Ordinal);
		Assert.DoesNotContain(Encoded, seen, StringComparison.Ordinal);
		Assert.NotEmpty(logger.Text);
		Assert.DoesNotContain(PASSWORD, logger.Text, StringComparison.Ordinal);
		Assert.DoesNotContain(Encoded, logger.Text, StringComparison.Ordinal);
	}

	[Theory]
	[InlineData("server.example\r\nX-Injected: 1")]
	[InlineData("server example")]
	[InlineData("server\0example")]
	[Trait("Case", "TC-HTTPC-016")]
	public async Task TargetThatWouldChangeTheRequest_IsRefused(string host)
	{
		ScriptedProxy proxy = new();
		SshHttpConnectCarrierConnector connector = Connector(proxy);

		await Assert.ThrowsAnyAsync<SshCarrierException>(() => connector.ConnectAsync(new DnsEndPoint(host, 22), Token).AsTask());

		Assert.Empty(proxy.Targets);
	}

	// An endpoint type of .NET cannot hold a port above 65535, so only port 0 can reach the connector.
	[Fact]
	[Trait("Case", "TC-HTTPC-017")]
	public async Task PortZero_IsRefused()
	{
		ScriptedProxy proxy = new();
		SshHttpConnectCarrierConnector connector = Connector(proxy);

		await Assert.ThrowsAnyAsync<SshCarrierException>(() => connector.ConnectAsync(new DnsEndPoint(PeerSshServer.HOST, 0), Token).AsTask());

		Assert.Throws<ArgumentOutOfRangeException>(static () => new DnsEndPoint(PeerSshServer.HOST, 65536));
		Assert.Empty(proxy.Targets);
	}

	[Fact]
	[Trait("Case", "TC-HTTPC-018")]
	public Task BareCrInTheAnswer_Fails() => AssertAnswerFailsAsync("HTTP/1.1 200 OK\rX-Field: 1\r\n\r\n");

	[Fact]
	[Trait("Case", "TC-HTTPC-019")]
	public async Task EveryCrOfARequest_IsFollowedByLf()
	{
		ScriptedProxy proxy = new();
		Task<ISshCarrier> connect = Connect(proxy, credential: new NetworkCredential(USER, PASSWORD));
		await using InMemoryCarrier first = await proxy.AcceptAsync(Token);
		string request = await first.ReadRequestAsync(Token);
		await first.SendAsync(CHALLENGE, Token);
		(InMemoryCarrier end, string retry) = await NextRequestAsync(proxy, first);
		await end.SendAsync(OK, Token);
		await using ISshCarrier carrier = await connect;

		foreach (string sent in new[] { request, retry })
		{
			Assert.DoesNotContain('\r', sent.Replace("\r\n", string.Empty, StringComparison.Ordinal));
		}
	}

	[Theory]
	[InlineData("HTTP/1.1 200 \r\n\r\n")]
	[InlineData("HTTP/1.1 200 The tunnel to the server that was asked for is now open and ready\r\n\r\n")]
	[Trait("Case", "TC-HTTPC-020")]
	public Task ReasonPhrase_IsIgnored(string answer) => AssertTunnelAsync(answer);

	[Theory]
	[InlineData("HTTP/1.1 OK\r\n\r\n")]
	[InlineData("\u0001\u0002\u0003\u0004\r\n\r\n")]
	[Trait("Case", "TC-HTTPC-021")]
	public Task MalformedStatusLine_Fails(string answer) => AssertAnswerFailsAsync(answer);

	[Fact]
	[Trait("Case", "TC-HTTPC-022")]
	public async Task HeaderSectionWithoutEnd_FailsAtTheLimit()
	{
		StringBuilder flood = new("HTTP/1.1 200 OK\r\n");

		while (flood.Length < 17 * 1024)
		{
			flood.Append("X-Fill: aaaaaaaaaaaaaaaa\r\n");
		}

		// The clock stands still, so the failure cannot be the time limit.
		await AssertAnswerFailsAsync(flood.ToString(), new ManualTimeProvider());
	}

	[Fact]
	[Trait("Case", "TC-HTTPC-023")]
	public async Task SilentProxy_IsGivenUpAfterThirtySeconds()
	{
		ManualTimeProvider time = new();
		ScriptedProxy proxy = new();
		Task<ISshCarrier> connect = Connect(proxy, time: time);
		await using InMemoryCarrier end = await proxy.AcceptAsync(Token);
		await end.ReadRequestAsync(Token);

		time.Advance(TimeSpan.FromSeconds(30));

		await Assert.ThrowsAnyAsync<SshCarrierException>(() => connect);
		Assert.Empty(await end.ReadToCloseAsync(Token));
	}

	[Fact]
	[Trait("Case", "TC-HTTPC-024")]
	public async Task ProxyThatClosesInsideTheHeaderSection_FailsNamingTheLayer()
	{
		ScriptedProxy proxy = new();
		Task<ISshCarrier> connect = Connect(proxy);
		await using InMemoryCarrier end = await proxy.AcceptAsync(Token);
		await end.ReadRequestAsync(Token);
		await end.SendAsync("HTTP/1.1 200 OK\r\nX-Field: ", Token);

		await end.CompleteWritesAsync(Token);

		SshCarrierException failed = await Assert.ThrowsAnyAsync<SshCarrierException>(() => connect);
		Assert.Equal(SshHttpConnectCarrierConnector.LAYER_NAME, failed.Layer);
	}

	[Fact]
	[Trait("Case", "TC-HTTPC-025")]
	public async Task ProxyThatCloses_HasItsDataDeliveredFirst()
	{
		ScriptedProxy proxy = new();
		Task<ISshCarrier> connect = Connect(proxy);
		await using InMemoryCarrier end = await proxy.AcceptAsync(Token);
		await end.ReadRequestAsync(Token);
		await end.SendAsync(OK, Token);
		await using ISshCarrier carrier = await connect;
		await end.SendAsync("last words", Token);

		await end.CompleteWritesAsync(Token);

		Assert.Equal("last words", Encoding.ASCII.GetString(await carrier.ReadToCloseAsync(Token)));
	}

	public void Dispose() => _timeout.Dispose();

	private static SshHttpConnectCarrierConnector Connector(
		ScriptedProxy proxy,
		NetworkCredential? credential = null,
		RecordingLogger? logger = null,
		TimeProvider? time = null) => new(
			new SshHttpConnectProxyOptions
			{
				Proxy = ScriptedProxy.Address,
				Credential = credential,
				Logger = logger,
				TimeProvider = time ?? TimeProvider.System,
			},
			proxy);

	private Task<ISshCarrier> Connect(
		ScriptedProxy proxy,
		EndPoint? target = null,
		NetworkCredential? credential = null,
		RecordingLogger? logger = null,
		TimeProvider? time = null) => Connector(proxy, credential, logger, time).ConnectAsync(target ?? Server, Token).AsTask();

	// A client may send the retry on the same connection or on a new one, so the test takes whichever it uses.
	private async Task<(InMemoryCarrier End, string Request)> NextRequestAsync(ScriptedProxy proxy, InMemoryCarrier current)
	{
		string request = await current.ReadRequestAsync(Token);

		if (request.Length > 0)
		{
			return (current, request);
		}

		InMemoryCarrier next = await proxy.AcceptAsync(Token);

		return (next, await next.ReadRequestAsync(Token));
	}

	private async Task AssertTunnelAsync(string answer)
	{
		ScriptedProxy proxy = new();
		Task<ISshCarrier> connect = Connect(proxy);
		await using InMemoryCarrier end = await proxy.AcceptAsync(Token);
		await end.ReadRequestAsync(Token);

		await end.SendAsync(answer + "SSH-2.0-peer\r\n", Token);
		await using ISshCarrier carrier = await connect;

		Assert.Equal("SSH-2.0-peer\r\n", await carrier.ReadTextAsync(14, Token));
	}

	private async Task AssertAnswerFailsAsync(string answer, TimeProvider? time = null)
	{
		ScriptedProxy proxy = new();
		Task<ISshCarrier> connect = Connect(proxy, time: time);
		await using InMemoryCarrier end = await proxy.AcceptAsync(Token);
		await end.ReadRequestAsync(Token);

		await end.SendAsync(answer, Token);

		SshCarrierException failed = await Assert.ThrowsAnyAsync<SshCarrierException>(() => connect);
		Assert.Equal(SshHttpConnectCarrierConnector.LAYER_NAME, failed.Layer);
	}
}
