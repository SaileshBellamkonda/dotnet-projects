// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Diagnostics.CodeAnalysis;
using System.Net;
using System.Net.Sockets;
using System.Text;

using GoldBull.Ssh.Tunnels.HttpConnect.Doubles;

namespace GoldBull.Ssh.Tunnels.HttpConnect;

/// <summary>
/// The local HTTP CONNECT endpoint. The client side of HTTP CONNECT is tested with the proxy carrier.
/// </summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
[Trait("Category", "Pending")]
public sealed class HttpConnectTests : IDisposable
{
	private const string TARGET = "db.example.com:5432";
	private const string PASSWORD = "s3cret";

	private readonly CancellationTokenSource _timeout = CancellationTokenSource.CreateLinkedTokenSource(TestContext.Current.CancellationToken);

	public HttpConnectTests() => _timeout.CancelAfter(TimeSpan.FromSeconds(30));

	private CancellationToken Token => _timeout.Token;

	[Fact]
	[Trait("Case", "TC-HTTPC-026")]
	public async Task TargetOutsideTheAllowedList_GetsStatus403()
	{
		SshHttpConnectForwardingOptions options = new();
		options.AllowedTargets.Add(new SshForwardingEndpoint("db.example.com", 5432));
		await using ProxyEndpoint endpoint = await ProxyEndpoint.StartAsync(Token, options);

		using ProxyAnswer refused = await endpoint.ConnectToAsync("other.example.com:80", Token);

		Assert.Equal(403, refused.Status);
		Assert.Empty(endpoint.Channels.Targets);
		using ProxyAnswer allowed = await endpoint.ConnectToAsync(TARGET, Token);
		Assert.Equal(200, allowed.Status);
	}

	[Theory]
	[InlineData("db.example.com:")]
	[InlineData("db.example.com:70000")]
	[Trait("Case", "TC-HTTPC-027")]
	public async Task EmptyOrInvalidPort_GetsStatus400(string target)
	{
		await using ProxyEndpoint endpoint = await ProxyEndpoint.StartAsync(Token);

		using ProxyAnswer answer = await endpoint.ConnectToAsync(target, Token);

		Assert.Equal(400, answer.Status);
		Assert.Empty(endpoint.Channels.Targets);
	}

	[Fact]
	[Trait("Case", "TC-HTTPC-028")]
	public async Task WildcardBindingWithoutAuthentication_DoesNotStart()
	{
		int port = FreePort();
		await using ProxyEndpoint endpoint = new();
		ISshConnection connection = await endpoint.ConnectAsync(Token);
		SshHttpConnectForwardingOptions options = new() { Binding = new SshForwardingEndpoint("0.0.0.0", port) };

		await Assert.ThrowsAsync<ArgumentException>(() => connection.ForwardHttpConnectAsync(options, Token).AsTask());

		using TcpClient client = new(AddressFamily.InterNetwork);
		await Assert.ThrowsAsync<SocketException>(() => client.ConnectAsync(IPAddress.Loopback, port, Token).AsTask());
	}

	[Fact]
	[Trait("Case", "TC-HTTPC-029")]
	public async Task RequestWithoutCredentials_GetsABasicChallenge()
	{
		await using ProxyEndpoint endpoint = await ProxyEndpoint.StartAsync(Token, BeyondLoopback());

		using ProxyAnswer answer = await endpoint.ConnectToAsync(TARGET, Token);

		Assert.Equal(407, answer.Status);
		Assert.Contains("\r\nProxy-Authenticate: Basic", answer.Header, StringComparison.OrdinalIgnoreCase);
		Assert.Empty(endpoint.Channels.Targets);
	}

	[Fact]
	[Trait("Case", "TC-HTTPC-030")]
	public async Task WrongPassword_GetsAChallengeAndIsNotLogged()
	{
		RecordingLogger logger = new();
		SshHttpConnectForwardingOptions options = BeyondLoopback();
		options.Logger = logger;
		await using ProxyEndpoint endpoint = await ProxyEndpoint.StartAsync(Token, options);
		string credentials = Basic("alice", "wrong-guess");

		using ProxyAnswer answer = await endpoint.ConnectToAsync(TARGET, Token, credentials);

		Assert.Equal(407, answer.Status);
		Assert.Contains("\r\nProxy-Authenticate: Basic", answer.Header, StringComparison.OrdinalIgnoreCase);
		Assert.Empty(endpoint.Channels.Targets);
		Assert.DoesNotContain("wrong-guess", logger.Text, StringComparison.Ordinal);
		Assert.DoesNotContain(credentials["Basic ".Length..], logger.Text, StringComparison.Ordinal);
	}

	[Fact]
	[Trait("Case", "TC-HTTPC-031")]
	public async Task RightPassword_OpensTheTunnel()
	{
		await using ProxyEndpoint endpoint = await ProxyEndpoint.StartAsync(Token, BeyondLoopback());

		using ProxyAnswer answer = await endpoint.ConnectToAsync(TARGET, Token, Basic("alice", PASSWORD));

		Assert.Equal(200, answer.Status);
		await answer.AssertEchoAsync(Token);
		Assert.Equal(new SshForwardingEndpoint("db.example.com", 5432), Assert.Single(endpoint.Channels.Targets));
	}

	[Fact]
	[Trait("Case", "TC-HTTPC-032")]
	public async Task ConsumerAuthenticator_DecidesAndNamesItsChallenge()
	{
		RefusingAuthenticator authenticator = new();
		SshHttpConnectForwardingOptions options = new() { Binding = new SshForwardingEndpoint("0.0.0.0", 0), Authenticator = authenticator };
		await using ProxyEndpoint endpoint = await ProxyEndpoint.StartAsync(Token, options);

		using ProxyAnswer answer = await endpoint.ConnectToAsync(TARGET, Token, "Token abc123");

		Assert.Equal(407, answer.Status);
		Assert.Contains($"\r\nProxy-Authenticate: {authenticator.Challenge}\r\n", answer.Header, StringComparison.OrdinalIgnoreCase);
		Assert.Equal("Token abc123", authenticator.Seen);
		Assert.Empty(endpoint.Channels.Targets);
	}

	public void Dispose() => _timeout.Dispose();

	private static string Basic(string user, string password) => "Basic " + Convert.ToBase64String(Encoding.UTF8.GetBytes($"{user}:{password}"));

	private static SshHttpConnectForwardingOptions BeyondLoopback() => new()
	{
		Binding = new SshForwardingEndpoint("0.0.0.0", 0),
		Authenticator = new SshHttpConnectBasicAuthenticator(
			"goldbull",
			static (user, password, _) => ValueTask.FromResult(user == "alice" && password.Span.SequenceEqual(PASSWORD))),
	};

	private static int FreePort()
	{
		using TcpListener listener = new(IPAddress.Loopback, 0);
		listener.Start();

		return ((IPEndPoint)listener.LocalEndpoint).Port;
	}

	/// <summary>A scheme of a consumer's own that refuses every request.</summary>
	private sealed class RefusingAuthenticator : ISshHttpConnectAuthenticator
	{
		public string Challenge => "Token realm=\"goldbull\"";

		public string? Seen { get; private set; }

		public ValueTask<bool> AuthenticateAsync(string? authorization, CancellationToken cancellationToken = default)
		{
			Seen = authorization;

			return ValueTask.FromResult(false);
		}
	}
}
