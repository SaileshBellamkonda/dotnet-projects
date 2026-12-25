// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Diagnostics.CodeAnalysis;
using System.Net;
using System.Net.Sockets;
using System.Net.WebSockets;
using System.Security.Authentication;
using System.Security.Cryptography.X509Certificates;

using GoldBull.Ssh.Carriers.WebSocket.Doubles;

using RawSocket = System.Net.WebSockets.WebSocket;

namespace GoldBull.Ssh.Carriers.WebSocket;

/// <content>What a client checks before it takes a socket, and what stays of the settings made on it.</content>
public sealed partial class WebSocketCarrierTests
{
	private const string HOST = "127.0.0.1";

	private static DnsEndPoint Server => new(PeerSshServer.HOST, 22);

	[Fact]
	[Trait("Case", "TC-CARRIER-007")]
	public async Task TrustedRoot_CarriesAFullSessionOverWss()
	{
		using X509Certificate2 authority = TestCertificates.Authority();
		using X509Certificate2 certificate = TestCertificates.Server(authority, HOST);
		using UpgradingServer endpoint = new() { Certificate = certificate };
		await using PeerSshServer server = new();
		server.ChannelHandlers.Add(new ForwardingChannelHandler());
		Task<ISshCarrier> connect = new SshWebSocketCarrierConnector(Trusting(endpoint.Address(), authority)).ConnectAsync(Server, Token).AsTask();
		RawSocket accepted = await endpoint.UpgradeAsync(Token);
		(InMemoryCarrier near, InMemoryCarrier far) = InMemoryCarrier.CreatePair();
		WebSocketRelay.Start(accepted, near, fragmented: false, Token);

		await AssertSessionAsync(server, await connect, far);

		Assert.Contains($"Sec-WebSocket-Protocol: {SshWebSocketCarrier.SUB_PROTOCOL}\r\n", endpoint.Request, StringComparison.Ordinal);
		Assert.DoesNotContain("Sec-WebSocket-Extensions", endpoint.Request, StringComparison.OrdinalIgnoreCase);
	}

	[Theory]
	[InlineData(HOST, -10, -5, false)]
	[InlineData("other.example", -1, 1, false)]
	[InlineData(HOST, -1, 1, true)]
	[Trait("Case", "TC-CARRIER-010")]
	public async Task CertificateThatDoesNotStand_IsRefusedBeforeTheRequest(string name, int firstDay, int lastDay, bool ofAStranger)
	{
		using X509Certificate2 authority = TestCertificates.Authority();
		using X509Certificate2 stranger = TestCertificates.Authority();
		using X509Certificate2 certificate = TestCertificates.Server(ofAStranger ? stranger : authority, name, firstDay, lastDay);

		await AssertCertificateRefusedAsync(certificate, address => Trusting(address, authority));
	}

	// With no root of its own named, a client trusts those of the system, which the test root is not one of.
	[Fact]
	[Trait("Case", "TC-CARRIER-010")]
	public async Task DefaultSettings_DoNotTrustAPrivateRoot()
	{
		using X509Certificate2 authority = TestCertificates.Authority();
		using X509Certificate2 certificate = TestCertificates.Server(authority, HOST);

		await AssertCertificateRefusedAsync(
			certificate,
			address => new SshWebSocketClientOptions { Address = address, RevocationMode = X509RevocationMode.NoCheck });
	}

	[Theory]
	[InlineData("authorization", false, 1)]
	[InlineData("cookie", false, 1)]
	[InlineData("credentials", false, 1)]
	[InlineData("query", false, 1)]
	[InlineData("nothing", false, 0)]
	[InlineData("authorization", true, 0)]
	[Trait("Case", "TC-CARRIER-012")]
	public async Task CredentialOverPlainWs_IsWarnedOfOnce(string carried, bool encrypted, int warnings)
	{
		using X509Certificate2 authority = TestCertificates.Authority();
		using X509Certificate2 certificate = TestCertificates.Server(authority, HOST);
		using UpgradingServer endpoint = new() { Certificate = encrypted ? certificate : null };
		RecordingLogger logger = new();
		Uri address = carried == "query" ? endpoint.Address() : new UriBuilder(endpoint.Address()) { Query = string.Empty }.Uri;
		SshWebSocketClientOptions options = Trusting(address, authority);
		options.Logger = logger;
		options.Configure = socket =>
		{
			if (carried == "authorization")
			{
				socket.SetRequestHeader("Authorization", "Bearer secret-token");
			}
			else if (carried == "cookie")
			{
				socket.Cookies = new CookieContainer();
				socket.Cookies.Add(address, new Cookie("session", "secret-token"));
			}
			else if (carried == "credentials")
			{
				socket.Credentials = new NetworkCredential("alice", "secret-token");
			}
		};
		SshWebSocketCarrierConnector connector = new(options);

		for (int connect = 0; connect < 2; connect++)
		{
			Task<ISshCarrier> connecting = connector.ConnectAsync(Server, Token).AsTask();
			await endpoint.UpgradeAsync(Token);
			await using ISshCarrier carrier = await connecting;
		}

		Assert.Equal(warnings, logger.Text.Split('\n').Count(static line => line.Contains("not encrypted", StringComparison.Ordinal)));
		Assert.DoesNotContain("secret-token", logger.Text, StringComparison.Ordinal);
	}

	[Fact]
	[Trait("Case", "TC-CARRIER-007")]
	public async Task SettingsMadeOnTheSocket_StillApply()
	{
		using X509Certificate2 authority = TestCertificates.Authority();
		using X509Certificate2 certificate = TestCertificates.Server(authority, HOST);
		using X509Certificate2 presented = TestCertificates.Client(authority);
		using UpgradingServer endpoint = new() { Certificate = certificate, RequireClientCertificate = true };
		SshWebSocketClientOptions options = Trusting(endpoint.Address(), authority);
		CookieContainer cookies = new();
		cookies.Add(endpoint.Address(), new Cookie("session", "abc"));
		options.Configure = socket =>
		{
			socket.SetRequestHeader("X-Token", "header-token");
			socket.ClientCertificates.Add(presented);
			socket.Cookies = cookies;
			socket.AddSubProtocol("chat");
		};

		Task<ISshCarrier> connect = new SshWebSocketCarrierConnector(options).ConnectAsync(Server, Token).AsTask();
		await endpoint.UpgradeAsync(Token);
		await using ISshCarrier carrier = await connect;

		Assert.Contains("X-Token: header-token\r\n", endpoint.Request, StringComparison.Ordinal);
		Assert.Contains("Cookie: session=abc\r\n", endpoint.Request, StringComparison.Ordinal);
	}

	// The platform checks the certificate against the Host header of the request when one is set.
	[Fact]
	[Trait("Case", "TC-CARRIER-009")]
	public async Task HostHeaderSetOnTheSocket_IsTheNameThatIsChecked()
	{
		using X509Certificate2 authority = TestCertificates.Authority();
		using X509Certificate2 certificate = TestCertificates.Server(authority, PeerSshServer.HOST);
		using UpgradingServer endpoint = new() { Certificate = certificate };
		SshWebSocketClientOptions options = Trusting(endpoint.Address(), authority);
		options.Configure = static socket => socket.SetRequestHeader("Host", PeerSshServer.HOST);

		Task<ISshCarrier> connect = new SshWebSocketCarrierConnector(options).ConnectAsync(Server, Token).AsTask();
		await endpoint.UpgradeAsync(Token);
		await using ISshCarrier carrier = await connect;

		Assert.Contains($"Host: {PeerSshServer.HOST}\r\n", endpoint.Request, StringComparison.Ordinal);
	}

	[Fact]
	[Trait("Case", "TC-CARRIER-012")]
	public async Task ProxySetOnTheSocket_IsUsed()
	{
		using UpgradingServer proxy = new();
		SshWebSocketCarrierConnector connector = new(new SshWebSocketClientOptions
		{
			Address = new Uri("ws://server.invalid/ssh"),
			Configure = socket => socket.Proxy = new WebProxy(new Uri($"http://{HOST}:{proxy.Port}")),
		});
		Task<ISshCarrier> connect = connector.ConnectAsync(Server, Token).AsTask();

		Stream stream = await proxy.ReadRequestAsync(Token);
		await UpgradingServer.AnswerAsync(stream, "HTTP/1.1 403 Forbidden\r\nContent-Length: 0\r\nConnection: close\r\n\r\n", Token);

		Assert.Contains("server.invalid", proxy.Request, StringComparison.Ordinal);
		await Assert.ThrowsAsync<SshCarrierException>(() => connect);
	}

	[Theory]
	[InlineData(null)]
	[InlineData("chat")]
	[Trait("Case", "TC-CARRIER-006")]
	public async Task ServerThatChoosesAnotherSubProtocol_IsRefused(string? chosen)
	{
		using UpgradingServer endpoint = new();
		SshWebSocketCarrierConnector connector = new(new SshWebSocketClientOptions
		{
			Address = endpoint.Address(),
			Configure = static socket => socket.AddSubProtocol("chat"),
		});
		Task<ISshCarrier> connect = connector.ConnectAsync(Server, Token).AsTask();

		await endpoint.UpgradeAsync(Token, chosen);

		await AssertWebSocketFailureAsync(connect);
	}

	// A redirect could take the request, with its token, to another host or out of TLS.
	[Fact]
	[Trait("Case", "TC-CARRIER-006")]
	public async Task Redirect_IsNotFollowed()
	{
		using UpgradingServer endpoint = new();
		using Socket other = new(AddressFamily.InterNetwork, SocketType.Stream, ProtocolType.Tcp);
		other.Bind(new IPEndPoint(IPAddress.Loopback, 0));
		other.Listen();
		Task<ISshCarrier> connect = new SshWebSocketCarrierConnector(new SshWebSocketClientOptions { Address = endpoint.Address() })
			.ConnectAsync(Server, Token)
			.AsTask();

		Stream stream = await endpoint.ReadRequestAsync(Token);
		string location = $"ws://{HOST}:{((IPEndPoint)other.LocalEndPoint!).Port}/";
		await UpgradingServer.AnswerAsync(stream, $"HTTP/1.1 302 Found\r\nLocation: {location}\r\nContent-Length: 0\r\n\r\n", Token);

		await AssertWebSocketFailureAsync(connect);
		Assert.False(other.Poll(TimeSpan.Zero, SelectMode.SelectRead));
	}

	[Fact]
	[Trait("Case", "TC-CARRIER-006")]
	public async Task ServerThatDoesNotAnswer_EndsAtItsTime()
	{
		using UpgradingServer endpoint = new();
		ManualTimeProvider time = new();
		SshWebSocketCarrierConnector connector = new(new SshWebSocketClientOptions { Address = endpoint.Address(), TimeProvider = time });
		Task<ISshCarrier> connect = connector.ConnectAsync(Server, Token).AsTask();
		await endpoint.ReadRequestAsync(Token);

		time.Advance(TimeSpan.FromSeconds(30));

		await AssertWebSocketFailureAsync(connect);
	}

	[Fact]
	[Trait("Case", "TC-CARRIER-006")]
	public async Task CancelledConnect_StaysACancellation()
	{
		using UpgradingServer endpoint = new();
		using CancellationTokenSource cancel = CancellationTokenSource.CreateLinkedTokenSource(Token);
		Task<ISshCarrier> connect = new SshWebSocketCarrierConnector(new SshWebSocketClientOptions { Address = endpoint.Address() })
			.ConnectAsync(Server, cancel.Token)
			.AsTask();
		await endpoint.ReadRequestAsync(Token);

		await cancel.CancelAsync();

		await Assert.ThrowsAnyAsync<OperationCanceledException>(() => connect);
	}

	[Fact]
	[Trait("Case", "TC-CARRIER-006")]
	public async Task FailedConnect_IsLoggedWithoutTheUrl()
	{
		using Socket taken = new(AddressFamily.InterNetwork, SocketType.Stream, ProtocolType.Tcp);
		taken.Bind(new IPEndPoint(IPAddress.Loopback, 0));
		RecordingLogger logger = new();
		SshWebSocketCarrierConnector connector = new(new SshWebSocketClientOptions
		{
			Address = new Uri($"ws://{HOST}:{((IPEndPoint)taken.LocalEndPoint!).Port}/ssh?token=secret-token"),
			Logger = logger,
		});

		await AssertWebSocketFailureAsync(connector.ConnectAsync(Server, Token).AsTask());

		Assert.Contains("WebSocketException", logger.Text, StringComparison.Ordinal);
		Assert.DoesNotContain("secret-token", logger.Text, StringComparison.Ordinal);
		Assert.DoesNotContain(HOST, logger.Text, StringComparison.Ordinal);
	}

	[Theory]
	[InlineData("http://server.example/ssh")]
	[InlineData("https://server.example/ssh")]
	[InlineData("/ssh")]
	[Trait("Case", "TC-CARRIER-012")]
	[SuppressMessage("Design", "CA1054:URI-like parameters should not be strings", Justification = "A test case cannot hold a Uri.")]
	public void UrlThatIsNotOfAWebSocket_IsRefused(string url) =>
		Assert.Throws<ArgumentException>(
			() => new SshWebSocketCarrierConnector(new SshWebSocketClientOptions { Address = new Uri(url, UriKind.RelativeOrAbsolute) }));

	[Fact]
	[Trait("Case", "TC-CARRIER-012")]
	public async Task SettingsThatCannotBeUsed_AreRefused()
	{
		Uri address = new("ws://server.example/ssh");

		Assert.Throws<ArgumentException>(() => new SshWebSocketCarrierConnector(null!));
		Assert.Throws<ArgumentException>(
			() => new SshWebSocketCarrierConnector(new SshWebSocketClientOptions { Address = address, HandshakeTimeout = TimeSpan.Zero }));
		Assert.ThrowsAny<ArgumentException>(
			() => new SshWebSocketCarrierConnector(new SshWebSocketClientOptions { Address = address, TimeProvider = null! }));
		SshWebSocketCarrierConnector connector = new(new SshWebSocketClientOptions { Address = address });
		await Assert.ThrowsAsync<ArgumentNullException>(() => connector.ConnectAsync(null!, Token).AsTask());
	}

	private static SshWebSocketClientOptions Trusting(Uri address, X509Certificate2 authority)
	{
		// The test root publishes no revocation list.
		SshWebSocketClientOptions options = new() { Address = address, RevocationMode = X509RevocationMode.NoCheck };
		options.TrustedRoots.Add(authority);

		return options;
	}

	private static async Task<SshCarrierException> AssertWebSocketFailureAsync(Task<ISshCarrier> connect)
	{
		SshCarrierException failed = await Assert.ThrowsAsync<SshCarrierException>(() => connect);

		Assert.Equal(SshWebSocketCarrierConnector.LAYER_NAME, failed.Layer);

		return failed;
	}

	[SuppressMessage("Design", "CA1031:Do not catch general exception types", Justification = "The server end fails in more than one way when the client turns it down.")]
	private async Task AssertCertificateRefusedAsync(X509Certificate2 certificate, Func<Uri, SshWebSocketClientOptions> options)
	{
		using UpgradingServer endpoint = new() { Certificate = certificate };
		Task<ISshCarrier> connect = new SshWebSocketCarrierConnector(options(endpoint.Address())).ConnectAsync(Server, Token).AsTask();

		// The server can finish its side of the handshake before the client has judged the certificate.
		try
		{
			await endpoint.ReadRequestAsync(Token);
		}
		catch (Exception) when (!Token.IsCancellationRequested)
		{
		}

		Exception? cause = await AssertWebSocketFailureAsync(connect);

		while (cause is not null and not AuthenticationException)
		{
			cause = cause.InnerException;
		}

		Assert.NotNull(cause);
		Assert.Empty(endpoint.Request);
	}
}
