// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Collections.Concurrent;
using System.Diagnostics.CodeAnalysis;
using System.Net;
using System.Net.Sockets;
using System.Security.Cryptography;
using System.Text;

using GoldBull.Ssh.Tunnels.Tcp.Doubles;

namespace GoldBull.Ssh.Tunnels.Tcp;

/// <summary>
/// Local forwarding and <c>direct-tcpip</c>: what the client listens for, and what the server connects to for it.
/// </summary>
/// <remarks>Specification: RFC 4254 section 7.2; RFC 4819 section 4.1.</remarks>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class LocalForwardingTests : IDisposable
{
	private const string DIRECT = "direct-tcpip";

	private readonly CancellationTokenSource _timeout = CancellationTokenSource.CreateLinkedTokenSource(TestContext.Current.CancellationToken);

	public LocalForwardingTests() => _timeout.CancelAfter(TimeSpan.FromSeconds(30));

	private CancellationToken Token => _timeout.Token;

	[Fact]
	[Trait("Case", "TC-FWD-001")]
	public async Task ConnectionToTheListener_ReachesTheDestination()
	{
		await using TcpTarget target = new();
		await using ForwardingServer server = ForwardingServer.Create(ForwardingServer.AllowAll());
		await server.StartAsync(Token);
		await using ForwardingClient client = new(server.Connector);
		await using ISshConnection connection = await client.ConnectAsync(Token);
		await using SshTcpForwarding forwarding = await connection.ForwardLocalTcpAsync(target.Endpoint, cancellationToken: Token);

		using TcpClient local = await Sockets.ConnectAsync(IPAddress.Loopback, forwarding.Binding.Port, Token);

		await Sockets.AssertEchoAsync(local.GetStream(), Token);
		Assert.Equal(1, target.Accepted);
		Assert.Equal(target.Endpoint, forwarding.Target);
	}

	[Fact]
	[Trait("Case", "TC-FWD-002")]
	public async Task Open_HoldsTheDestinationAndTheOriginator()
	{
		ChannelRecorder opens = new(DIRECT);
		await using PeerHost peer = new();
		peer.ChannelHandlers.Add(opens);
		await using ForwardingClient client = new(peer.Connector);
		(ISshConnection connection, _) = await peer.ConnectAsync(client, Token);
		SshForwardingEndpoint destination = new("db.example.com", 5432);
		await using SshTcpForwarding forwarding = await connection.ForwardLocalTcpAsync(destination, cancellationToken: Token);

		using TcpClient local = await Sockets.ConnectAsync(IPAddress.Loopback, forwarding.Binding.Port, Token);
		SshForwardingOpen open = Wire.ReadOpen(await opens.NextAsync(Token));

		IPEndPoint from = (IPEndPoint)local.Client.LocalEndPoint!;
		Assert.Equal(destination, open.Target);
		Assert.Equal(new SshForwardingEndpoint(from.Address.ToString(), from.Port), open.Originator);
	}

	[Fact]
	[Trait("Case", "TC-FWD-019")]
	public async Task ForwardedChannel_OutlivesASessionChannel()
	{
		await using TcpTarget target = new();

		// A session is for the authorization policies; a forwarding is not asked of them.
		await using ForwardingServer server = ForwardingServer.Create(
			ForwardingServer.AllowAll(),
			configure: static builder => builder.AddAuthorizationPolicy(ForwardingClient.OWNER, "sessions", new SessionsOnly()));
		await server.StartAsync(Token);
		await using ForwardingClient client = new(server.Connector);
		await using ISshConnection connection = await client.ConnectAsync(Token);
		ISshChannel session = await connection.OpenChannelAsync("session", cancellationToken: Token);
		await using ISshForwardedConnection forwarded = await connection.OpenTcpConnectionAsync(target.Endpoint, new SshForwardingEndpoint("127.0.0.1", 50000), Token);
		await Sockets.AssertEchoAsync(forwarded.Stream, Token);

		await session.DisposeAsync();
		await session.Closed.WaitAsync(Token);

		await Sockets.AssertEchoAsync(forwarded.Stream, Token);
	}

	[Fact]
	[Trait("Case", "TC-FWD-020")]
	public async Task DefaultListener_IsNotReachableFromAnotherHost()
	{
		await using PeerHost peer = new();
		await using ForwardingClient client = new(peer.Connector);
		(ISshConnection connection, _) = await peer.ConnectAsync(client, Token);

		await using SshTcpForwarding forwarding = await connection.ForwardLocalTcpAsync(new SshForwardingEndpoint("db.example.com", 5432), cancellationToken: Token);

		Assert.Equal("localhost", forwarding.Binding.Address);
		IPAddress? external = Sockets.ExternalAddress();
		Assert.SkipWhen(external is null, "The machine has no address beyond loopback.");
		Assert.False(await Sockets.CanConnectAsync(external!, forwarding.Binding.Port, Token));
	}

	[Fact]
	[Trait("Case", "TC-FWD-021")]
	public async Task WildcardListener_AcceptsAnotherHost()
	{
		await using TcpTarget target = new();
		await using ForwardingServer server = ForwardingServer.Create(ForwardingServer.AllowAll());
		await server.StartAsync(Token);
		await using ForwardingClient client = new(server.Connector);
		await using ISshConnection connection = await client.ConnectAsync(Token);

		await using SshTcpForwarding forwarding = await connection.ForwardLocalTcpAsync(target.Endpoint, new SshForwardingEndpoint("0.0.0.0", 0), Token);

		IPAddress? external = Sockets.ExternalAddress();
		Assert.SkipWhen(external is null, "The machine has no address beyond loopback.");
		using TcpClient remote = await Sockets.ConnectAsync(external!, forwarding.Binding.Port, Token);
		await Sockets.AssertEchoAsync(remote.GetStream(), Token);
	}

	[Fact]
	[Trait("Case", "TC-FWD-022")]
	public async Task ServerWithoutAPolicy_RefusesEveryDestination()
	{
		RecordingConnector connector = new();
		await using ForwardingServer server = ForwardingServer.Create(ForwardingServer.With(connector, allow: false));
		await server.StartAsync(Token);
		await using ForwardingClient client = new(server.Connector);
		await using ISshConnection connection = await client.ConnectAsync(Token);

		SshChannelOpenException refused = await Assert.ThrowsAsync<SshChannelOpenException>(
			() => connection.OpenChannelAsync(DIRECT, Wire.Open("db.example.com", 5432), Token).AsTask());

		Assert.Equal(SshChannelOpenFailureReason.AdministrativelyProhibited, refused.FailureReason);
		Assert.Empty(connector.Targets);
	}

	// The policy names localhost, so a second open by the address that name stands for shows that the name is judged as
	// it was asked for.
	[Fact]
	[Trait("Case", "TC-FWD-024")]
	public async Task Policy_JudgesTheNameThatWasAskedFor()
	{
		SshForwardingEndpoint allowed = new("localhost", 5432);
		RecordingConnector connector = new();
		await using ForwardingServer server = ForwardingServer.Create(scope =>
		{
			ForwardingServer.With(connector, allow: false)(scope);
			ForwardingServer.Allow(context => context.Endpoint == allowed)(scope);
		});
		await server.StartAsync(Token);
		await using ForwardingClient client = new(server.Connector);
		await using ISshConnection connection = await client.ConnectAsync(Token);

		foreach ((string host, int port) in new[] { ("localhost", 5433), ("127.0.0.1", 5432) })
		{
			SshChannelOpenException refused = await Assert.ThrowsAsync<SshChannelOpenException>(
				() => connection.OpenChannelAsync(DIRECT, Wire.Open(host, port), Token).AsTask());
			Assert.Equal(SshChannelOpenFailureReason.AdministrativelyProhibited, refused.FailureReason);
		}

		await using ISshChannel channel = await connection.OpenChannelAsync(DIRECT, Wire.Open(allowed.Address, allowed.Port), Token);
		Assert.Single(connector.Targets);
	}

	[Fact]
	[Trait("Case", "TC-FWD-025")]
	public async Task UnreachableDestination_IsRefusedWithoutInternalDetail()
	{
		int closed = Sockets.FreePort();
		await using ForwardingServer server = ForwardingServer.Create(ForwardingServer.AllowAll());
		await server.StartAsync(Token);
		await using ForwardingClient client = new(server.Connector);
		await using ISshConnection connection = await client.ConnectAsync(Token);

		SshChannelOpenException refused = await Assert.ThrowsAsync<SshChannelOpenException>(
			() => connection.OpenChannelAsync(DIRECT, Wire.Open("127.0.0.1", closed), Token).AsTask());

		Assert.Equal(SshChannelOpenFailureReason.ConnectFailed, refused.FailureReason);
		Assert.DoesNotContain("Socket", refused.Description, StringComparison.OrdinalIgnoreCase);
		Assert.DoesNotContain("Exception", refused.Description, StringComparison.OrdinalIgnoreCase);
		Assert.DoesNotContain("127.0.0.1", refused.Description, StringComparison.Ordinal);
	}

	[Fact]
	[Trait("Case", "TC-FWD-026")]
	public async Task DestinationThatNeverAnswers_IsGivenUpAfterThirtySeconds()
	{
		ManualTimeProvider time = new();
		TaskCompletionSource started = new(TaskCreationOptions.RunContinuationsAsynchronously);
		TaskCompletionSource cancelled = new(TaskCreationOptions.RunContinuationsAsynchronously);
		RecordingConnector connector = new(async (_, cancellationToken) =>
		{
			started.SetResult();

			// A registration of its own can be disposed by the wait that ends first, and then never runs.
			try
			{
				await Task.Delay(Timeout.Infinite, cancellationToken);
			}
			catch (OperationCanceledException)
			{
				cancelled.SetResult();
				throw;
			}

			throw new InvalidOperationException("The wait ends by cancellation only.");
		});
		await using ForwardingServer server = ForwardingServer.Create(ForwardingServer.With(connector), timeProvider: time);
		await server.StartAsync(Token);
		await using ForwardingClient client = new(server.Connector);
		await using ISshConnection connection = await client.ConnectAsync(Token);
		Task<ISshChannel> open = connection.OpenChannelAsync(DIRECT, Wire.Open("slow.example.com", 80), Token).AsTask();
		await started.Task.WaitAsync(Token);

		time.Advance(TimeSpan.FromSeconds(29));
		Assert.False(cancelled.Task.IsCompleted);
		time.Advance(TimeSpan.FromSeconds(1));

		SshChannelOpenException refused = await Assert.ThrowsAsync<SshChannelOpenException>(() => open);
		Assert.Equal(SshChannelOpenFailureReason.ConnectFailed, refused.FailureReason);
		await cancelled.Task.WaitAsync(Token);
	}

	[Fact]
	[Trait("Case", "TC-FWD-034")]
	public async Task DestinationCloses_AfterAllItsDataArrived()
	{
		byte[] sent = new byte[256 * 1024];
		Array.Fill(sent, (byte)0x5a);
		await using TcpTarget target = new(async (stream, cancellationToken) => await stream.WriteAsync(sent, cancellationToken));
		await using ForwardingServer server = ForwardingServer.Create(ForwardingServer.AllowAll());
		await server.StartAsync(Token);
		await using ForwardingClient client = new(server.Connector);
		await using ISshConnection connection = await client.ConnectAsync(Token);
		await using ISshChannel channel = await connection.OpenChannelAsync(DIRECT, Wire.Open(target.Endpoint.Address, target.Endpoint.Port), Token);
		using MemoryStream received = new();

		await channel.Stream.CopyToAsync(received, Token);

		Assert.Equal(sent, received.ToArray());
		await channel.Closed.WaitAsync(Token);
	}

	[Fact]
	[Trait("Case", "TC-FWD-035")]
	public async Task DestinationThatDoesNotRead_StopsTheWriter()
	{
		const int LIMIT = 16 * 1024 * 1024;

		RecordingConnector connector = new(static (_, _) => ValueTask.FromResult<ISshForwardedConnection>(new StalledConnection()));
		await using ForwardingServer server = ForwardingServer.Create(ForwardingServer.With(connector));
		await server.StartAsync(Token);
		await using ForwardingClient client = new(server.Connector);
		await using ISshConnection connection = await client.ConnectAsync(Token);
		await using ISshChannel channel = await connection.OpenChannelAsync(DIRECT, Wire.Open("slow.example.com", 80), Token);
		byte[] chunk = new byte[64 * 1024];
		long written = 0;

		while (written <= LIMIT)
		{
			Task write = channel.Stream.WriteAsync(chunk, Token).AsTask();

			// A write that is still waiting after a second has no window left to use.
			if (await Task.WhenAny(write, Task.Delay(TimeSpan.FromSeconds(1), Token)) != write)
			{
				break;
			}

			await write;
			written += chunk.Length;
		}

		Assert.InRange(written, 0, LIMIT);
	}

	[Fact]
	[Trait("Case", "TC-FWD-034")]
	public async Task HalfClose_ReachesTheOtherEndAndLeavesTheWayBack()
	{
		await using TcpTarget target = new(static async (stream, cancellationToken) =>
		{
			using MemoryStream request = new();
			await stream.CopyToAsync(request, cancellationToken);
			await stream.WriteAsync(Encoding.ASCII.GetBytes($"got {request.Length}"), cancellationToken);
		});
		await using ForwardingServer server = ForwardingServer.Create(ForwardingServer.AllowAll());
		await server.StartAsync(Token);
		await using ForwardingClient client = new(server.Connector);
		await using ISshConnection connection = await client.ConnectAsync(Token);
		await using SshTcpForwarding forwarding = await connection.ForwardLocalTcpAsync(target.Endpoint, cancellationToken: Token);
		using TcpClient local = await Sockets.ConnectAsync(IPAddress.Loopback, forwarding.Binding.Port, Token);

		// The stream is taken first: a socket that stopped sending no longer counts as connected.
		NetworkStream stream = local.GetStream();
		await stream.WriteAsync("request"u8.ToArray(), Token);
		local.Client.Shutdown(SocketShutdown.Send);
		using StreamReader reader = new(stream, Encoding.ASCII);

		Assert.Equal("got 7", await reader.ReadToEndAsync(Token));
	}

	// Disposing a forwarding stops it listening; what it carries goes on.
	[Fact]
	[Trait("Case", "TC-FWD-001")]
	public async Task DisposedForwarding_ClosesItsListenerAndKeepsOpenConnections()
	{
		await using TcpTarget target = new();
		await using ForwardingServer server = ForwardingServer.Create(ForwardingServer.AllowAll());
		await server.StartAsync(Token);
		await using ForwardingClient client = new(server.Connector);
		await using ISshConnection connection = await client.ConnectAsync(Token);
		SshTcpForwarding forwarding = await connection.ForwardLocalTcpAsync(target.Endpoint, cancellationToken: Token);
		using TcpClient local = await Sockets.ConnectAsync(IPAddress.Loopback, forwarding.Binding.Port, Token);
		await Sockets.AssertEchoAsync(local.GetStream(), Token);

		await forwarding.DisposeAsync();

		await Sockets.AssertEchoAsync(local.GetStream(), Token);
		Sockets.AssertCanListen(forwarding.Binding.Port);
		Assert.True(forwarding.Closed.IsCompletedSuccessfully);
	}

	[Theory]
	[InlineData("0.0.0.0")]
	[InlineData("::")]
	[InlineData("::ffff:0.0.0.0")]
	[Trait("Case", "TC-FWD-022")]
	public async Task UnspecifiedAddress_IsNoDestination(string host)
	{
		RecordingConnector connector = new();
		await using ForwardingServer server = ForwardingServer.Create(ForwardingServer.With(connector));
		await server.StartAsync(Token);
		await using ForwardingClient client = new(server.Connector);
		await using ISshConnection connection = await client.ConnectAsync(Token);

		SshChannelOpenException refused = await Assert.ThrowsAsync<SshChannelOpenException>(
			() => connection.OpenChannelAsync(DIRECT, Wire.Open(host, 80), Token).AsTask());

		Assert.Equal(SshChannelOpenFailureReason.AdministrativelyProhibited, refused.FailureReason);
		Assert.Empty(connector.Targets);
	}

	[Theory]
	[InlineData("", false)]
	[InlineData("other.example.com", false)]
	[InlineData("other.example.com,127.0.0.1", true)]
	[Trait("Case", "TC-PKSUB-017")]
	public async Task KeyWithPortForward_ReachesOnlyTheHostsItLists(string hosts, bool reached)
	{
		using ECDsa algorithm = ECDsa.Create(ECCurve.NamedCurves.nistP256);
		using SshEcdsaPrivateKey key = new(algorithm);
		RecordingConnector connector = new();
		ConcurrentQueue<SshForwardingContext> judged = new();
		await using ForwardingServer server = ForwardingServer.Create(
			scope =>
			{
				ForwardingServer.With(connector, allow: false)(scope);
				ForwardingServer.Allow(context =>
				{
					judged.Enqueue(context);

					return true;
				})(scope);
			},
			configure: builder => builder.UsePublicKeyVerifier(ForwardingClient.OWNER, new OneRestriction(new("port-forward", hosts, IsCritical: true))));
		await server.StartAsync(Token);
		await using ForwardingClient client = new(server.Connector);
		SshConnectionIdentity identity = ForwardingClient.Identity() with
		{
			Credentials = new SshCredentialSet { Methods = [new SshPublicKeyAuthenticationMethod(key)] },
		};
		await using ISshConnection connection = await client.Client.ConnectAsync(identity, Token);

		if (reached)
		{
			await using ISshChannel channel = await connection.OpenChannelAsync(DIRECT, Wire.Open("127.0.0.1", 80), Token);
		}
		else
		{
			SshChannelOpenException refused = await Assert.ThrowsAsync<SshChannelOpenException>(
				() => connection.OpenChannelAsync(DIRECT, Wire.Open("127.0.0.1", 80), Token).AsTask());
			Assert.Equal(SshChannelOpenFailureReason.AdministrativelyProhibited, refused.FailureReason);
		}

		// The attribute comes before the policies: what it refuses is never put to them.
		Assert.Equal(reached ? 1 : 0, judged.Count);
		Assert.Equal(reached ? 1 : 0, connector.Targets.Count);
	}

	[Fact]
	[Trait("Case", "TC-FWD-022")]
	public async Task PolicyThatFails_Refuses()
	{
		RecordingConnector connector = new();
		await using ForwardingServer server = ForwardingServer.Create(scope =>
		{
			ForwardingServer.With(connector)(scope);
			scope.AddForwardingPolicy(ForwardingClient.OWNER, "broken", new RulePolicy(static _ => throw new InvalidOperationException("Broken.")));
		});
		await server.StartAsync(Token);
		await using ForwardingClient client = new(server.Connector);
		await using ISshConnection connection = await client.ConnectAsync(Token);

		SshChannelOpenException refused = await Assert.ThrowsAsync<SshChannelOpenException>(
			() => connection.OpenChannelAsync(DIRECT, Wire.Open("127.0.0.1", 80), Token).AsTask());

		Assert.Equal(SshChannelOpenFailureReason.AdministrativelyProhibited, refused.FailureReason);
		Assert.Empty(connector.Targets);
	}

	[Fact]
	[Trait("Case", "TC-FWD-001")]
	public async Task Forwarding_IsTracedAndMeasuredWithoutNamingAnyone()
	{
		using ForwardingTelemetry telemetry = new();
		await using TcpTarget target = new();
		await using ForwardingServer server = ForwardingServer.Create(ForwardingServer.AllowAll());
		await server.StartAsync(Token);
		await using ForwardingClient client = new(server.Connector);
		await using ISshConnection connection = await client.ConnectAsync(Token);
		await using SshTcpForwarding forwarding = await connection.ForwardLocalTcpAsync(target.Endpoint, cancellationToken: Token);
		using TcpClient local = await Sockets.ConnectAsync(IPAddress.Loopback, forwarding.Binding.Port, Token);

		await Sockets.AssertEchoAsync(local.GetStream(), Token);

		Assert.Contains("ssh.forwarding.connect", telemetry.Spans);
		Assert.Contains("ssh.forwarding.connections", telemetry.Instruments);
		Assert.Contains("ssh.forwarding.attempts", telemetry.Instruments);
		Assert.All(telemetry.Values, static value => Assert.True(value is "tcp" or "target" or "listener" || value.StartsWith("System.", StringComparison.Ordinal), value));
	}

	public void Dispose() => _timeout.Dispose();

	private sealed class SessionsOnly : ISshAuthorizationPolicy
	{
		public ValueTask<SshAuthorizationDecision> AuthorizeAsync(SshAuthorizationRequest request, CancellationToken cancellationToken = default) =>
			ValueTask.FromResult(request is { Kind: SshAuthorizationKind.ChannelOpen, ChannelType: "session" }
				? SshAuthorizationDecision.Allow
				: SshAuthorizationDecision.Abstain);
	}

	// Takes any key, with one attribute on it.
	private sealed class OneRestriction(SshAuthorizedKeyOption option) : ISshPublicKeyVerifier
	{
		public ValueTask<SshPublicKeyVerification> VerifyAsync(SshPublicKeyAttempt attempt, CancellationToken cancellationToken = default) =>
			ValueTask.FromResult(new SshPublicKeyVerification { Accepted = true, Options = [option] });
	}
}
