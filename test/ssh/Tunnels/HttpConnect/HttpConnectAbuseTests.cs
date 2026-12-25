// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

// Specification: RFC 9110 sections 9.3.6 and 11.7; RFC 9112 sections 2 to 6; RFC 7617 section 2.

using System.Diagnostics.CodeAnalysis;
using System.Net.Sockets;
using System.Text;

using GoldBull.Ssh.Tunnels.HttpConnect.Doubles;

namespace GoldBull.Ssh.Tunnels.HttpConnect;

/// <summary>What the endpoint does with a local client that is not to be trusted, and what it says about it.</summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class HttpConnectAbuseTests : IDisposable
{
	private const string TARGET = "db.example.com:5432";
	private const string REQUEST = "CONNECT db.example.com:5432 HTTP/1.1\r\nHost: db.example.com:5432\r\n\r\n";
	private const string PASSWORD = "s3cret";

	private readonly CancellationTokenSource _timeout = CancellationTokenSource.CreateLinkedTokenSource(TestContext.Current.CancellationToken);

	public HttpConnectAbuseTests() => _timeout.CancelAfter(TimeSpan.FromSeconds(30));

	private CancellationToken Token => _timeout.Token;

	// Each of these reads one way to one program and another way to the next, or is no CONNECT of HTTP/1.
	[Theory]
	[InlineData("CONNECT a:1 HTTP/1.1\nHost: a:1\n\n")]
	[InlineData("CONNECT a:1 HTTP/1.1\r\nHost: a:1\n\r\n\r\n")]
	[InlineData("CONNECT a:1 HTTP/1.1\r\nHost: a:1\rX: y\r\n\r\n")]
	[InlineData("CONNECT a:1 HTTP/1.1\r\nHost: a:1\r\nX: one\r\n two\r\n\r\n")]
	[InlineData("CONNECT a:1 HTTP/1.1\r\nHost : a:1\r\n\r\n")]
	[InlineData("CONNECT a:1 HTTP/1.1\r\nHost: a:1\r\nno colon\r\n\r\n")]
	[InlineData("CONNECT a:1 HTTP/1.1\r\nHost: a:1\r\nX: a\0b\r\n\r\n")]
	[InlineData("CONNECT a:1 HTTP/1.1\r\nHost: a:1\r\nContent-Length: 5\r\n\r\n")]
	[InlineData("CONNECT a:1 HTTP/1.1\r\nHost: a:1\r\nContent-Length: 0\r\nContent-Length: 0\r\n\r\n")]
	[InlineData("CONNECT a:1 HTTP/1.1\r\nHost: a:1\r\nTransfer-Encoding: chunked\r\n\r\n")]
	[InlineData("CONNECT a:1 HTTP/1.1\r\n\r\n")]
	[InlineData("CONNECT a:1 HTTP/1.1\r\nHost: a:1\r\nHost: b:1\r\n\r\n")]
	[InlineData("CONNECT a:1 HTTP/1.1\r\nHost: a:1\r\nProxy-Authorization: Basic YTpi\r\nProxy-Authorization: Basic Yzpk\r\n\r\n")]
	[InlineData("CONNECT  a:1 HTTP/1.1\r\nHost: a:1\r\n\r\n")]
	[InlineData("CONNECT a:1\tHTTP/1.1\r\nHost: a:1\r\n\r\n")]
	[InlineData("CONNECT a:1 HTTP/1.1 \r\nHost: a:1\r\n\r\n")]
	[InlineData("CONNECT a:1\r\nHost: a:1\r\n\r\n")]
	[InlineData("CONNECT http://a:1/ HTTP/1.1\r\nHost: a:1\r\n\r\n")]
	[InlineData("CONNECT user@a:1 HTTP/1.1\r\nHost: a:1\r\n\r\n")]
	[InlineData("CONNECT ::1:80 HTTP/1.1\r\nHost: a:1\r\n\r\n")]
	[InlineData("CONNECT [a]:80 HTTP/1.1\r\nHost: a:1\r\n\r\n")]
	[InlineData("CONNECT a%2eb:80 HTTP/1.1\r\nHost: a:1\r\n\r\n")]
	[InlineData("CONNECT a\u00e9:80 HTTP/1.1\r\nHost: a:1\r\n\r\n")]
	[InlineData("CONNECT a:0 HTTP/1.1\r\nHost: a:1\r\n\r\n")]
	[InlineData("CONNECT a:+80 HTTP/1.1\r\nHost: a:1\r\n\r\n")]
	[InlineData("CONNECT a HTTP/1.1\r\nHost: a:1\r\n\r\n")]
	[InlineData("CONNECT :80 HTTP/1.1\r\nHost: a:1\r\n\r\n")]
	[Trait("Case", "TC-HTTPC-027")]
	public async Task RequestThatCanBeReadTwoWays_GetsStatus400(string request)
	{
		await AssertRefusedAsync(request, "HTTP/1.1 400 ");
	}

	[Theory]
	[InlineData("GET http://db.example.com/ HTTP/1.1\r\nHost: db.example.com\r\n\r\n", "HTTP/1.1 405 ")]
	[InlineData("OPTIONS * HTTP/1.1\r\nHost: db.example.com\r\n\r\n", "HTTP/1.1 405 ")]
	[InlineData("connect a:1 HTTP/1.1\r\nHost: a:1\r\n\r\n", "HTTP/1.1 405 ")]
	[InlineData("CONNECT a:1 HTTP/2.0\r\nHost: a:1\r\n\r\n", "HTTP/1.1 505 ")]
	[Trait("Case", "TC-HTTPC-027")]
	public async Task OtherMethodOrVersion_IsRefused(string request, string status)
	{
		string answer = await AssertRefusedAsync(request, status);

		if (status == "HTTP/1.1 405 ")
		{
			Assert.Contains("\r\nAllow: CONNECT\r\n", answer, StringComparison.Ordinal);
		}
	}

	[Theory]
	[InlineData("CONNECT db.example.com:5432 HTTP/1.0\r\n\r\n", "db.example.com", 5432)]
	[InlineData("\r\nCONNECT db.example.com:5432 HTTP/1.1\r\nhost: db.example.com\r\nContent-Length: 0\r\n\r\n", "db.example.com", 5432)]
	[InlineData("CONNECT [2001:db8::1]:443 HTTP/1.1\r\nHost: [2001:db8::1]:443\r\n\r\n", "2001:db8::1", 443)]
	[InlineData("CONNECT my_host-1.example.:65535 HTTP/1.1\r\nHost: other\r\n\r\n", "my_host-1.example.", 65535)]
	[Trait("Case", "TC-HTTPC-027")]
	public async Task WellFormedRequest_OpensTheTunnelToItsTarget(string request, string host, int port)
	{
		await using ProxyEndpoint endpoint = await ProxyEndpoint.StartAsync(Token);
		using RawClient client = await RawClient.DialAsync(endpoint.Binding.Port, Token);

		await client.SendAsync(request, Token);

		Assert.Equal("HTTP/1.1 200 Connection established\r\n\r\n", await client.ReadHeaderAsync(Token));
		Assert.Equal(new SshForwardingEndpoint(host, port), Assert.Single(endpoint.Channels.Targets));
	}

	[Fact]
	[Trait("Case", "TC-HTTPC-027")]
	public async Task HeaderSectionBeyondTheBound_GetsStatus431()
	{
		SshHttpConnectForwardingOptions options = new() { MaximumRequestHeaderLength = 256 };
		await using ProxyEndpoint endpoint = await ProxyEndpoint.StartAsync(Token, options);
		using RawClient client = await RawClient.DialAsync(endpoint.Binding.Port, Token);

		await client.SendAsync($"CONNECT a:1 HTTP/1.1\r\nHost: a:1\r\nX: {new string('x', 1000)}", Token);

		Assert.StartsWith("HTTP/1.1 431 ", await client.ReadHeaderAsync(Token), StringComparison.Ordinal);
		await client.ReadToCloseAsync(Token);
		Assert.Empty(endpoint.Channels.Targets);
	}

	// The bytes after the header section are the tunnel's, however they arrive.
	[Fact]
	[Trait("Case", "TC-HTTPC-031")]
	public async Task DataSentWithTheRequest_GoesThroughTheTunnel()
	{
		await using ProxyEndpoint endpoint = await ProxyEndpoint.StartAsync(Token);
		using RawClient client = await RawClient.DialAsync(endpoint.Binding.Port, Token);

		await client.SendAsync(REQUEST + "early data", Token);

		Assert.StartsWith("HTTP/1.1 200 ", await client.ReadHeaderAsync(Token), StringComparison.Ordinal);
		Assert.Equal("early data", await client.ReadTextAsync("early data".Length, Token));
	}

	[Fact]
	[Trait("Case", "TC-HTTPC-027")]
	public async Task HandshakeThatNeverFinishes_IsClosedAfterThirtySeconds()
	{
		WatchedTimeProvider time = new(TimeSpan.FromSeconds(30));
		await using ProxyEndpoint endpoint = await ProxyEndpoint.StartAsync(Token, new SshHttpConnectForwardingOptions { TimeProvider = time });
		using RawClient slow = await RawClient.DialAsync(endpoint.Binding.Port, Token);
		await slow.SendAsync("CONNECT a:1 HTTP/1.1\r\n", Token);
		await time.Set.WaitAsync(Token);
		Task<int> closed = slow.ReadToCloseAsync(Token);

		time.Advance(TimeSpan.FromSeconds(29));
		Assert.NotSame(closed, await Task.WhenAny(closed, Task.Delay(TimeSpan.FromMilliseconds(200), Token)));
		time.Advance(TimeSpan.FromSeconds(1));

		Assert.Equal(0, await closed);
	}

	[Fact]
	[Trait("Case", "TC-HTTPC-027")]
	public async Task RequestCutOffByTheClient_IsReleased()
	{
		await using ProxyEndpoint endpoint = await ProxyEndpoint.StartAsync(Token);
		using RawClient client = await RawClient.DialAsync(endpoint.Binding.Port, Token);
		await client.SendAsync("CONNECT a:1 HTT", Token);

		client.EndWrites();

		Assert.Equal(0, await client.ReadToCloseAsync(Token));
		Assert.Empty(endpoint.Channels.Targets);
	}

	[Fact]
	[Trait("Case", "TC-HTTPC-027")]
	public async Task ClientBeyondTheWaitingLimit_IsClosedAtOnce()
	{
		await using ProxyEndpoint endpoint = await ProxyEndpoint.StartAsync(Token, new SshHttpConnectForwardingOptions { MaximumPendingClients = 1 });
		using RawClient first = await RawClient.DialAsync(endpoint.Binding.Port, Token);
		await first.SendAsync("CONNECT ", Token);

		using (RawClient second = await RawClient.DialAsync(endpoint.Binding.Port, Token))
		{
			Assert.Equal(0, await second.ReadToCloseAsync(Token));
		}

		// The one that is served leaves the room to the next.
		await first.SendAsync(REQUEST["CONNECT ".Length..], Token);
		Assert.StartsWith("HTTP/1.1 200 ", await first.ReadHeaderAsync(Token), StringComparison.Ordinal);
		using ProxyAnswer third = await endpoint.ConnectToAsync(TARGET, Token);
		Assert.Equal(200, third.Status);
	}

	[Theory]
	[InlineData(SshChannelOpenFailureReason.AdministrativelyProhibited, "HTTP/1.1 403 ")]
	[InlineData(SshChannelOpenFailureReason.ConnectFailed, "HTTP/1.1 502 ")]
	[InlineData(SshChannelOpenFailureReason.ResourceShortage, "HTTP/1.1 503 ")]
	[Trait("Case", "TC-HTTPC-026")]
	public async Task ChannelThatTheServerRefuses_IsAnsweredWithAStatus(SshChannelOpenFailureReason reason, string status)
	{
		await using ProxyEndpoint endpoint = new();
		endpoint.Channels.Refusal = reason;
		ISshConnection connection = await endpoint.ConnectAsync(Token);
		await using SshHttpConnectForwarding forwarding = await connection.ForwardHttpConnectAsync(cancellationToken: Token);
		using RawClient client = await RawClient.DialAsync(forwarding.Binding.Port, Token);

		await client.SendAsync(REQUEST, Token);

		Assert.StartsWith(status, await client.ReadHeaderAsync(Token), StringComparison.Ordinal);
		await client.ReadToCloseAsync(Token);
	}

	// Each wrong guess costs a second, during which it keeps its place among the waiting clients.
	[Fact]
	[Trait("Case", "TC-HTTPC-030")]
	public async Task WrongPassword_IsAnsweredAfterOneSecondAndKeepsItsPlace()
	{
		WatchedTimeProvider time = new(TimeSpan.FromSeconds(1));
		SshHttpConnectForwardingOptions options = WithPassword([], time);
		options.MaximumPendingClients = 1;
		await using ProxyEndpoint endpoint = await ProxyEndpoint.StartAsync(Token, options);
		using RawClient client = await RawClient.DialAsync(endpoint.Binding.Port, Token);
		await client.SendAsync(Authorized(Basic("alice", "guess")), Token);

		Task<string> answer = client.ReadHeaderAsync(Token);
		Assert.Same(time.Set, await Task.WhenAny(time.Set, answer));
		time.Advance(TimeSpan.FromMilliseconds(999));

		using (RawClient other = await RawClient.DialAsync(endpoint.Binding.Port, Token))
		{
			Assert.Equal(0, await other.ReadToCloseAsync(Token));
		}

		Assert.False(answer.IsCompleted);
		time.Advance(TimeSpan.FromMilliseconds(1));
		Assert.StartsWith("HTTP/1.1 407 ", await answer, StringComparison.Ordinal);
	}

	// A client asks without credentials first to learn the scheme, which costs nothing; so does the right password.
	[Theory]
	[InlineData(null, "HTTP/1.1 407 ")]
	[InlineData("s3cret", "HTTP/1.1 200 ")]
	[Trait("Case", "TC-HTTPC-029")]
	public async Task RequestThatIsNoWrongGuess_IsAnsweredAtOnce(string? password, string status)
	{
		WatchedTimeProvider time = new(TimeSpan.FromSeconds(1));
		await using ProxyEndpoint endpoint = await ProxyEndpoint.StartAsync(Token, WithPassword([], time));
		using RawClient client = await RawClient.DialAsync(endpoint.Binding.Port, Token);

		// The clock never moves here, so an answer that waited for it would not come.
		await client.SendAsync(password is null ? REQUEST : Authorized(Basic("alice", password)), Token);

		Assert.StartsWith(status, await client.ReadHeaderAsync(Token), StringComparison.Ordinal);
		Assert.False(time.Set.IsCompleted);
	}

	[Theory]
	[InlineData(true)]
	[InlineData(false)]
	[Trait("Case", "TC-HTTPC-030")]
	public async Task DelayedRefusal_IsGivenUpWithTheHandshake(bool timedOut)
	{
		WatchedTimeProvider time = new(TimeSpan.FromSeconds(1));
		SshHttpConnectForwardingOptions options = WithPassword([], time);
		options.HandshakeTimeout = TimeSpan.FromMilliseconds(500);
		await using ProxyEndpoint endpoint = new();
		ISshConnection connection = await endpoint.ConnectAsync(Token);
		await using SshHttpConnectForwarding forwarding = await connection.ForwardHttpConnectAsync(options, Token);
		using RawClient client = await RawClient.DialAsync(forwarding.Binding.Port, Token);
		await client.SendAsync(Authorized(Basic("alice", "guess")), Token);
		await time.Set.WaitAsync(Token);

		if (timedOut)
		{
			time.Advance(TimeSpan.FromMilliseconds(500));
		}
		else
		{
			await forwarding.DisposeAsync();
		}

		Assert.Equal(0, await client.ReadToCloseAsync(Token));
	}

	[Theory]
	[InlineData("basic YWxpY2U6czNjcmV0", "HTTP/1.1 200 ", 1)]
	[InlineData("Basic   YWxpY2U6czNjcmV0", "HTTP/1.1 200 ", 1)]
	[InlineData("Bearer YWxpY2U6czNjcmV0", "HTTP/1.1 407 ", 0)]
	[InlineData("Basic", "HTTP/1.1 407 ", 0)]
	[InlineData("Basic not*base64", "HTTP/1.1 407 ", 0)]
	[InlineData("Basic YWxpY2U=", "HTTP/1.1 407 ", 0)]
	[InlineData("Basic YWwJaWNlOnMzY3JldA==", "HTTP/1.1 407 ", 0)]
	[InlineData("Basic YWxpY2U6czMHY3JldA==", "HTTP/1.1 407 ", 0)]
	[InlineData("Basic //46cw==", "HTTP/1.1 407 ", 0)]
	[Trait("Case", "TC-HTTPC-031")]
	public async Task BasicCredentials_AreCheckedOnlyWhenWellFormed(string authorization, string status, int checks)
	{
		List<string> asked = [];
		await using ProxyEndpoint endpoint = await ProxyEndpoint.StartAsync(Token, WithPassword(asked, TimeProvider.System));
		using RawClient client = await RawClient.DialAsync(endpoint.Binding.Port, Token);

		await client.SendAsync(Authorized(authorization), Token);

		Assert.StartsWith(status, await client.ReadHeaderAsync(Token), StringComparison.Ordinal);
		Assert.Equal(checks, asked.Count);
	}

	[Fact]
	[Trait("Case", "TC-HTTPC-029")]
	public void Challenge_QuotesTheRealm()
	{
		SshHttpConnectBasicAuthenticator authenticator = new("the \"inner\" \\ one", static (_, _, _) => ValueTask.FromResult(true));

		Assert.Equal("Basic realm=\"the \\\"inner\\\" \\\\ one\", charset=\"UTF-8\"", authenticator.Challenge);
		Assert.Throws<ArgumentException>(() => new SshHttpConnectBasicAuthenticator("a\r\nb", static (_, _, _) => ValueTask.FromResult(true)));
	}

	// A line break in it would add fields to the answer.
	[Theory]
	[InlineData("")]
	[InlineData("Token\r\nSet-Cookie: a=b")]
	[Trait("Case", "TC-HTTPC-032")]
	public async Task ChallengeThatIsNoFieldValue_IsRefusedAtStart(string challenge)
	{
		await using ProxyEndpoint endpoint = new();
		ISshConnection connection = await endpoint.ConnectAsync(Token);
		SshHttpConnectForwardingOptions options = new() { Authenticator = new Challenging(challenge) };

		await Assert.ThrowsAsync<ArgumentException>(() => connection.ForwardHttpConnectAsync(options, Token).AsTask());
	}

	[Theory]
	[InlineData("")]
	[InlineData("::")]
	[InlineData("example.com")]
	[InlineData("192.0.2.1")]
	[Trait("Case", "TC-HTTPC-028")]
	public async Task BindingThatOtherHostsCanReach_NeedsAnAuthenticator(string address)
	{
		await using ProxyEndpoint endpoint = new();
		ISshConnection connection = await endpoint.ConnectAsync(Token);
		SshHttpConnectForwardingOptions options = new() { Binding = new SshForwardingEndpoint(address, 0) };

		await Assert.ThrowsAsync<ArgumentException>(() => connection.ForwardHttpConnectAsync(options, Token).AsTask());
	}

	// The default leaves room for the application's own channels, whatever the clients of the endpoint hold open.
	[Fact]
	[Trait("Case", "TC-CONN-019")]
	public async Task TunnelBeyondTheForwardingLimit_GetsStatus503()
	{
		await using ProxyEndpoint endpoint = new();
		ISshConnection connection = await endpoint.ConnectAsync(Token);
		await using SshHttpConnectForwarding forwarding = await connection.ForwardHttpConnectAsync(cancellationToken: Token);
		List<RawClient> open = [];

		try
		{
			for (int index = 0; index < 64; index++)
			{
				open.Add(await RawClient.DialAsync(forwarding.Binding.Port, Token));
				await open[^1].SendAsync(REQUEST, Token);
				Assert.StartsWith("HTTP/1.1 200 ", await open[^1].ReadHeaderAsync(Token), StringComparison.Ordinal);
			}

			using RawClient over = await RawClient.DialAsync(forwarding.Binding.Port, Token);
			await over.SendAsync(REQUEST, Token);

			Assert.StartsWith("HTTP/1.1 503 ", await over.ReadHeaderAsync(Token), StringComparison.Ordinal);
		}
		finally
		{
			open.ForEach(static client => client.Dispose());
		}
	}

	[Fact]
	[Trait("Case", "TC-FWD-032")]
	public async Task DisposedEndpoint_ClosesWaitingClientsAndKeepsTunnels()
	{
		await using ProxyEndpoint endpoint = new();
		ISshConnection connection = await endpoint.ConnectAsync(Token);
		SshHttpConnectForwarding forwarding = await connection.ForwardHttpConnectAsync(cancellationToken: Token);
		using RawClient tunnel = await RawClient.DialAsync(forwarding.Binding.Port, Token);
		await tunnel.SendAsync(REQUEST, Token);
		Assert.StartsWith("HTTP/1.1 200 ", await tunnel.ReadHeaderAsync(Token), StringComparison.Ordinal);
		using RawClient waiting = await RawClient.DialAsync(forwarding.Binding.Port, Token);
		await waiting.SendAsync("CONNECT ", Token);

		await forwarding.DisposeAsync();

		Assert.Equal(0, await waiting.ReadToCloseAsync(Token));
		await tunnel.SendAsync("still here", Token);
		Assert.Equal("still here", await tunnel.ReadTextAsync("still here".Length, Token));
		await Assert.ThrowsAnyAsync<SocketException>(() => RawClient.DialAsync(forwarding.Binding.Port, Token));
	}

	[Fact]
	[Trait("Case", "TC-FWD-032")]
	public async Task EndOfTheConnection_EndsTheEndpointAndItsTunnels()
	{
		System.Reflection.FieldInfo trace = typeof(SshDuplexRelay).GetField("Trace", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Static)!;

		for (int round = 0; round < 40; round++)
		{
			System.Collections.Concurrent.ConcurrentQueue<string> steps = new();
			trace.SetValue(null, (Action<string>)steps.Enqueue);
			using CancellationTokenSource limit = new(TimeSpan.FromSeconds(10));
			CancellationToken token = limit.Token;
			using Recorded recorded = new();
			await using ProxyEndpoint endpoint = new();
			ISshConnection connection = await endpoint.ConnectAsync(token);
			await using SshHttpConnectForwarding forwarding = await connection.ForwardHttpConnectAsync(new SshHttpConnectForwardingOptions { Logger = recorded }, token);
			using RawClient tunnel = await RawClient.DialAsync(forwarding.Binding.Port, token);
			await tunnel.SendAsync(REQUEST, token);
			Assert.StartsWith("HTTP/1.1 200 ", await tunnel.ReadHeaderAsync(token), StringComparison.Ordinal);

			await connection.DisposeAsync();

			await forwarding.Closed.WaitAsync(token);

			try
			{
				await tunnel.ReadToCloseAsync(token);
			}
			catch (OperationCanceledException)
			{
				Assert.Fail($"Round {round}: the tunnel stayed open.\n{string.Join('\n', steps)}");
			}

			await Assert.ThrowsAnyAsync<SocketException>(() => RawClient.DialAsync(forwarding.Binding.Port, token));
		}
	}

	[Fact]
	[Trait("Case", "TC-HTTPC-030")]
	public async Task LogsSpansAndMetrics_HoldNoCredentialAndNoDestination()
	{
		string name = $"{Guid.NewGuid():N}.invalid";
		string user = $"user-{Guid.NewGuid():N}";
		string password = $"secret-{Guid.NewGuid():N}";
		using Recorded recorded = new();
		SshHttpConnectForwardingOptions options = new()
		{
			Logger = recorded,
			Authenticator = new SshHttpConnectBasicAuthenticator(
				"goldbull",
				static (_, offered, _) => ValueTask.FromResult(offered.Span.StartsWith("secret-"))),
		};
		await using ProxyEndpoint endpoint = await ProxyEndpoint.StartAsync(Token, options);
		string request = $"CONNECT {name}:5432 HTTP/1.1\r\nHost: {name}:5432\r\n";

		foreach (string offered in new[] { password, "wrong-" + password })
		{
			using RawClient client = await RawClient.DialAsync(endpoint.Binding.Port, Token);
			await client.SendAsync($"{request}Proxy-Authorization: {Basic(user, offered)}\r\n\r\n", Token);
			await client.ReadHeaderAsync(Token);
		}

		await recorded.UntilAsync("did not authenticate", Token);
		string all = recorded.ToString();
		Assert.Contains("ssh.forwarding.open", all, StringComparison.Ordinal);
		Assert.Contains("ssh.forwarding.attempts", all, StringComparison.Ordinal);
		Assert.DoesNotContain(name, all, StringComparison.Ordinal);
		Assert.DoesNotContain(user, all, StringComparison.Ordinal);
		Assert.DoesNotContain(password, all, StringComparison.Ordinal);
		Assert.DoesNotContain(Basic(user, password)["Basic ".Length..], all, StringComparison.Ordinal);
	}

	public void Dispose() => _timeout.Dispose();

	private static string Basic(string user, string password) => "Basic " + Convert.ToBase64String(Encoding.UTF8.GetBytes($"{user}:{password}"));

	private static string Authorized(string authorization) =>
		$"CONNECT {TARGET} HTTP/1.1\r\nHost: {TARGET}\r\nProxy-Authorization: {authorization}\r\n\r\n";

	private static SshHttpConnectForwardingOptions WithPassword(List<string> asked, TimeProvider time) => new()
	{
		TimeProvider = time,
		Authenticator = new SshHttpConnectBasicAuthenticator("goldbull", (user, password, _) =>
		{
			asked.Add(user);

			return ValueTask.FromResult(password.Span.SequenceEqual(PASSWORD));
		}),
	};

	private async Task<string> AssertRefusedAsync(string request, string status)
	{
		await using ProxyEndpoint endpoint = await ProxyEndpoint.StartAsync(Token);
		using RawClient client = await RawClient.DialAsync(endpoint.Binding.Port, Token);

		await client.SendAsync(request, Token);
		string answer = await client.ReadHeaderAsync(Token);

		Assert.StartsWith(status, answer, StringComparison.Ordinal);
		Assert.Contains("\r\nConnection: close\r\n", answer, StringComparison.Ordinal);
		await client.ReadToCloseAsync(Token);
		Assert.Empty(endpoint.Channels.Targets);

		return answer;
	}

	private sealed class Challenging(string challenge) : ISshHttpConnectAuthenticator
	{
		public string Challenge => challenge;

		public ValueTask<bool> AuthenticateAsync(string? authorization, CancellationToken cancellationToken = default) => ValueTask.FromResult(false);
	}
}
