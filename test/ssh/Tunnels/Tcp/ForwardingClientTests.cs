// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

// Specification: RFC 4254 sections 7.1 and 7.2.

using System.Diagnostics.CodeAnalysis;

using GoldBull.Ssh.Tunnels.Tcp.Doubles;

namespace GoldBull.Ssh.Tunnels.Tcp;

/// <summary>What a client sees of forwarding: a refusal, and pooled connections through jump hosts.</summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class ForwardingClientTests : IDisposable
{
	private const string TARGET = "target.example";

	private readonly CancellationTokenSource _timeout = CancellationTokenSource.CreateLinkedTokenSource(TestContext.Current.CancellationToken);

	public ForwardingClientTests() => _timeout.CancelAfter(TimeSpan.FromSeconds(30));

	private CancellationToken Token => _timeout.Token;

	public void Dispose() => _timeout.Dispose();

	[Fact]
	[Trait("Case", "TC-FWDCLIENT-001")]
	public async Task RefusedForwarding_FailsAndLeavesTheConnectionUsable()
	{
		await using TcpTarget target = new();
		await using ForwardingServer server = ForwardingServer.Create(
			ForwardingServer.Allow(static context => context.Operation == SshForwardingOperation.Connect));
		await server.StartAsync(Token);
		await using ForwardingClient client = new(server.Connector);
		await using ISshConnection connection = await client.ConnectAsync(Token);

		SshException refused = await Assert.ThrowsAsync<SshException>(() => connection
			.ForwardRemoteTcpAsync(new SshForwardingEndpoint("127.0.0.1", Sockets.FreePort()), target.Endpoint, Token)
			.AsTask());

		Assert.Contains("refused", refused.Message, StringComparison.Ordinal);
		await using ISshForwardedConnection carried = await connection.OpenTcpConnectionAsync(
			target.Endpoint, new SshForwardingEndpoint("127.0.0.1", 0), Token);
		await Sockets.AssertEchoAsync(carried.Stream, Token);
	}

	// Two networks can each have a server of one name. A connection to the one must not be handed out for the other.
	[Fact]
	[Trait("Case", "TC-CLIENT-034")]
	public async Task PooledConnections_ThroughDifferentJumpHosts_AreNotShared()
	{
		await using PeerHost behindOne = new(TARGET);
		await using PeerHost behindTwo = new(TARGET);
		await using PeerHost one = new("jump1.example");
		await using PeerHost two = new("jump2.example");
		one.ChannelHandlers.Add(new RelayHandler(_ => behindOne.Connector));
		two.ChannelHandlers.Add(new RelayHandler(_ => behindTwo.Connector));
		await using ForwardingClient client = new(new HostConnector(one, two));
		_ = one.AcceptAsync(Token);
		_ = two.AcceptAsync(Token);
		_ = behindOne.AcceptAsync(Token);
		_ = behindTwo.AcceptAsync(Token);
		await using ISshConnection throughOne = await client.Client.ConnectAsync(ForwardingClient.Identity(one.HostName), Token);
		await using ISshConnection throughTwo = await client.Client.ConnectAsync(ForwardingClient.Identity(two.HostName), Token);
		SshConnectionIdentity target = ForwardingClient.Identity(TARGET);
		SshConnectionIdentity viaOne = target with { CarrierConnector = new ThroughConnector(throughOne) };
		SshConnectionIdentity viaTwo = target with { CarrierConnector = new ThroughConnector(throughTwo) };

		ISshConnection first;

		await using (ISshConnectionLease lease = await client.Pool.RentAsync(viaOne, Token))
		{
			first = lease.Connection;
		}

		await using ISshConnectionLease other = await client.Pool.RentAsync(viaTwo, Token);
		await using ISshConnectionLease again = await client.Pool.RentAsync(viaOne, Token);

		Assert.NotSame(first, other.Connection);
		Assert.Same(first, again.Connection);
		Assert.Single(behindOne.Passwords);
		Assert.Single(behindTwo.Passwords);
	}
}
