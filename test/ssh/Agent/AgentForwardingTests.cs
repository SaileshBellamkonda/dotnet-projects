// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Diagnostics.CodeAnalysis;

using GoldBull.Ssh.Agent.Doubles;

using Microsoft.Extensions.DependencyInjection;

namespace GoldBull.Ssh.Agent;

/// <summary>Agent forwarding as the client does it (RFC 9987 section 7).</summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed partial class AgentForwardingTests : IDisposable
{
	private readonly CancellationTokenSource _timeout = CancellationTokenSource.CreateLinkedTokenSource(TestContext.Current.CancellationToken);

	public AgentForwardingTests() => _timeout.CancelAfter(TimeSpan.FromSeconds(20));

	private CancellationToken Token => _timeout.Token;

	public void Dispose() => _timeout.Dispose();

	[Fact]
	[Trait("Case", "TC-AGENT-057")]
	public Task ServerThatAnnouncesTheStandardNames_GetsThem() =>
		AssertNamesAsync(advertises: true, AgentPeerHost.STANDARD_REQUEST, AgentPeerHost.STANDARD_CHANNEL);

	[Fact]
	[Trait("Case", "TC-AGENT-058")]
	public Task ServerThatAnnouncesNothing_GetsTheVendorNames() =>
		AssertNamesAsync(advertises: false, AgentPeerHost.VENDOR_REQUEST, AgentPeerHost.VENDOR_CHANNEL);

	[Fact]
	[Trait("Case", "TC-AGENT-060")]
	public async Task Request_GoesBeforeTheCommand()
	{
		await using AgentHarness local = new();
		await using AgentPeerHost host = new();
		await using AgentSshClient client = new(host.Connector);
		(ISshConnection connection, _) = await host.ConnectAsync(client, Token);
		await using ISshChannel session = await OpenSessionAsync(connection);

		Assert.True(await session.RequestAgentForwardingAsync(local, Token));
		await using ISshRemoteProgram program = await client.Sessions.StartCommandAsync(session, "deploy", cancellationToken: Token);

		Assert.Equal([AgentPeerHost.VENDOR_REQUEST, "exec"], host.Requests);
	}

	[Fact]
	[Trait("Case", "TC-AGENT-061")]
	public async Task Forwarding_IsNotAskedFor_ByAClientThatOnlyAuthenticatesWithTheAgent()
	{
		WireKey key = WireKey.Ecdsa();
		await using AgentHarness local = new();
		await AddAsync(local, key);
		await using SshAgentClient keys = new(local);
		await using AgentPeerHost host = new();
		host.AcceptedKeys.Add(key.Blob);
		await using AgentSshClient client = new(host.Connector);
		(ISshConnection connection, _) = await host.ConnectAsync(client, Token, new SshPublicKeyAuthenticationMethod(await keys.GetIdentitiesAsync(Token)));
		await using ISshChannel session = await OpenSessionAsync(connection);

		await using ISshRemoteProgram program = await client.Sessions.StartCommandAsync(session, "deploy", cancellationToken: Token);

		Assert.Equal(["exec"], host.Requests);
	}

	[Fact]
	[Trait("Case", "TC-AGENT-062")]
	public async Task AgentChannel_ThatWasNotAskedFor_IsRefused()
	{
		await using AgentHarness local = new();
		await using AgentPeerHost host = new(advertises: true);
		await using AgentSshClient client = new(host.Connector);
		(_, ISshConnection server) = await host.ConnectAsync(client, Token);

		SshChannelOpenException refused = await Assert.ThrowsAsync<SshChannelOpenException>(
			() => AgentPeerHost.OpenAsync(server, AgentPeerHost.STANDARD_CHANNEL, Token));

		Assert.Equal(SshChannelOpenFailureReason.AdministrativelyProhibited, refused.FailureReason);
		Assert.Equal(0, local.Connections);
	}

	[Fact]
	[Trait("Case", "TC-AGENT-063")]
	public async Task AgentChannel_AfterTheSessionThatAskedHasClosed_IsRefused()
	{
		await using AgentHarness local = new();
		await using AgentPeerHost host = new();
		await using AgentSshClient client = new(host.Connector);
		(ISshConnection connection, ISshConnection server) = await host.ConnectAsync(client, Token);
		ISshChannel session = await OpenSessionAsync(connection);
		Assert.True(await session.RequestAgentForwardingAsync(local, Token));

		await session.DisposeAsync();
		await session.Closed.WaitAsync(Token);

		SshChannelOpenException refused = await Assert.ThrowsAsync<SshChannelOpenException>(
			() => AgentPeerHost.OpenAsync(server, AgentPeerHost.VENDOR_CHANNEL, Token));
		Assert.Equal(SshChannelOpenFailureReason.AdministrativelyProhibited, refused.FailureReason);
	}

	[Fact]
	[Trait("Case", "TC-AGENT-064")]
	public async Task SeveralAgentChannels_AreServedAtOnce()
	{
		await using AgentHarness local = new();
		await AddAsync(local, WireKey.Ecdsa());
		await using Forwarded forwarded = await ForwardAsync(local);
		await using AgentWire first = await forwarded.OpenAsync(Token);
		await using AgentWire second = await forwarded.OpenAsync(Token);
		await using AgentWire third = await forwarded.OpenAsync(Token);
		AgentWire[] wires = [first, second, third];

		AgentMessage[] replies = await Task.WhenAll(wires.Select(wire => wire.RequestAsync(AgentNumbers.REQUEST_IDENTITIES, Token)));

		Assert.All(replies, static reply => Assert.Equal(AgentNumbers.IDENTITIES_ANSWER, reply.Type));
	}

	[Fact]
	[Trait("Case", "TC-AGENT-068")]
	public async Task Forwarded_AddsAndLocking_AreRefused()
	{
		await using AgentHarness local = new();
		await AddAsync(local, WireKey.Ecdsa());
		await using Forwarded forwarded = await ForwardAsync(local);
		await using AgentWire remote = await forwarded.OpenAsync(Token);
		PeerDataWriter passphrase = new PeerDataWriter().WriteString("remote");

		AgentMessage[] replies =
		[
			await remote.RequestAsync(AgentNumbers.ADD_IDENTITY, Token, WireKey.Ecdsa().Add("forged")),
			await remote.RequestAsync(AgentNumbers.ADD_SMARTCARD_KEY, Token, new PeerDataWriter().WriteString("/tmp/module.so").WriteString("1234")),
			await remote.RequestAsync(AgentNumbers.LOCK, Token, passphrase),
			await remote.RequestAsync(AgentNumbers.UNLOCK, Token, passphrase),
		];

		Assert.All(replies, static reply => Assert.Equal(AgentNumbers.FAILURE, reply.Type));
		Assert.Equal(1U, await CountAsync(local));
	}

	[Fact]
	[Trait("Case", "TC-AGENT-069")]
	public async Task Forwarded_ListingSigningQueryAndRemoval_ReachTheAgent()
	{
		WireKey first = WireKey.Ecdsa();
		WireKey second = WireKey.Ecdsa();
		byte[] data = [1, 2, 3];
		await using AgentHarness local = new();
		await AddAsync(local, first);
		await AddAsync(local, second);
		await using Forwarded forwarded = await ForwardAsync(local);
		await using AgentWire remote = await forwarded.OpenAsync(Token);

		AgentMessage list = await remote.RequestAsync(AgentNumbers.REQUEST_IDENTITIES, Token);
		first.Verify(await remote.RequestAsync(AgentNumbers.SIGN_REQUEST, Token, first.Sign(data)), data);
		AgentMessage query = await remote.RequestAsync(AgentNumbers.EXTENSION, Token, new PeerDataWriter().WriteString("query"));
		AgentMessage removed = await remote.RequestAsync(AgentNumbers.REMOVE_IDENTITY, Token, new PeerDataWriter().WriteString(second.Blob));

		Assert.Equal(2U, new PeerDataReader(list.Contents).ReadUInt32());
		Assert.Equal(AgentNumbers.EXTENSION_RESPONSE, query.Type);
		Assert.Equal(AgentNumbers.SUCCESS, removed.Type);
		Assert.Equal(1U, await CountAsync(local));
	}

	[Fact]
	[Trait("Case", "TC-AGENT-070")]
	public async Task Forwarded_EveryRequest_ReachesTheAgentWhenTheSettingSaysSo()
	{
		await using AgentHarness local = new();
		await using Forwarded forwarded = await ForwardAsync(local, static options => options.PassAllRequests = true);
		await using AgentWire remote = await forwarded.OpenAsync(Token);

		AgentMessage reply = await remote.RequestAsync(AgentNumbers.ADD_IDENTITY, Token, WireKey.Ecdsa().Add("from afar"));

		Assert.Equal(AgentNumbers.SUCCESS, reply.Type);
		Assert.Equal(1U, await CountAsync(local));
	}

	[Fact]
	[Trait("Case", "TC-AGENT-071")]
	public async Task Forwarded_Signature_WithAKeyToConfirm_AsksTheUser()
	{
		WireKey key = WireKey.Ecdsa();
		ConfirmationDouble user = new(answer: false);
		await using AgentHarness local = new(options => options.Confirmation = user);
		await using AgentWire direct = local.OpenWire();
		AgentMessage added = await direct.RequestAsync(AgentNumbers.ADD_ID_CONSTRAINED, Token, key.Add("careful").WriteByte(2));
		Assert.Equal(AgentNumbers.SUCCESS, added.Type);
		await using Forwarded forwarded = await ForwardAsync(local);
		await using AgentWire remote = await forwarded.OpenAsync(Token);

		AgentMessage reply = await remote.RequestAsync(AgentNumbers.SIGN_REQUEST, Token, key.Sign([1]));

		Assert.Equal(AgentNumbers.FAILURE, reply.Type);
		Assert.Single(user.Asked);
	}

	[Fact]
	[Trait("Case", "TC-AGENT-072")]
	public async Task Forwarded_OversizedMessage_ClosesItsChannelOnly()
	{
		await using AgentHarness local = new();
		await using Forwarded forwarded = await ForwardAsync(local);
		await using AgentWire faulty = await forwarded.OpenAsync(Token);
		await using AgentWire other = await forwarded.OpenAsync(Token);

		await faulty.SendBytesAsync(new PeerDataWriter().WriteUInt32((256 * 1024) + 1).ToArray(), Token);

		await faulty.ClosedByPeerAsync(Token);
		Assert.Equal(AgentNumbers.IDENTITIES_ANSWER, (await other.RequestAsync(AgentNumbers.REQUEST_IDENTITIES, Token)).Type);
		Assert.False(forwarded.Connection.Closed.IsCompleted);
	}

	private async Task AssertNamesAsync(bool advertises, string request, string channel)
	{
		await using AgentHarness local = new();
		await AddAsync(local, WireKey.Ecdsa());
		await using AgentPeerHost host = new(advertises);
		await using AgentSshClient client = new(host.Connector);
		(ISshConnection connection, ISshConnection server) = await host.ConnectAsync(client, Token);
		await using ISshChannel session = await OpenSessionAsync(connection);

		Assert.True(await session.RequestAgentForwardingAsync(local, Token));
		await using AgentWire remote = new(await AgentPeerHost.OpenAsync(server, channel, Token));
		AgentMessage reply = await remote.RequestAsync(AgentNumbers.REQUEST_IDENTITIES, Token);

		Assert.Equal([request], host.Requests);
		Assert.Equal(1U, new PeerDataReader(reply.Contents).ReadUInt32());
	}

	private Task<ISshChannel> OpenSessionAsync(ISshConnection connection) =>
		connection.OpenChannelAsync("session", cancellationToken: Token).AsTask();

	/// <summary>Adds a key on the agent's own endpoint.</summary>
	private async Task AddAsync(AgentHarness agent, WireKey key)
	{
		await using AgentWire direct = agent.OpenWire();
		Assert.Equal(AgentNumbers.SUCCESS, (await direct.RequestAsync(AgentNumbers.ADD_IDENTITY, Token, key.Add("local"))).Type);
	}

	/// <summary>Returns how many keys the agent lists on its own endpoint; a locked agent lists none.</summary>
	private async Task<uint> CountAsync(AgentHarness agent)
	{
		await using AgentWire direct = agent.OpenWire();

		return new PeerDataReader((await direct.RequestAsync(AgentNumbers.REQUEST_IDENTITIES, Token)).Contents).ReadUInt32();
	}

	/// <summary>Connects a client, opens a session and forwards <paramref name="local"/> to it.</summary>
	[SuppressMessage("Reliability", "CA2000:Dispose objects before losing scope", Justification = "The returned object disposes the host and the client.")]
	private async Task<Forwarded> ForwardAsync(
		AgentHarness local,
		Action<SshAgentForwardingOptions>? options = null,
		Action<IServiceCollection>? before = null,
		Action<ISshClientBuilder>? configure = null)
	{
		AgentPeerHost host = new();
		AgentSshClient client = new(host.Connector, options: options, configure: configure, before: before);
		(ISshConnection connection, ISshConnection server) = await host.ConnectAsync(client, Token);
		ISshChannel session = await OpenSessionAsync(connection);
		Assert.True(await session.RequestAgentForwardingAsync(local, Token));

		return new Forwarded(host, client, connection, server);
	}

	private sealed class Forwarded(AgentPeerHost host, AgentSshClient client, ISshConnection connection, ISshConnection server) : IAsyncDisposable
	{
		public ISshConnection Connection => connection;

		/// <summary>Opens one forwarded agent channel from the server's side.</summary>
		public async Task<AgentWire> OpenAsync(CancellationToken cancellationToken) =>
			new(await AgentPeerHost.OpenAsync(server, AgentPeerHost.VENDOR_CHANNEL, cancellationToken));

		public async ValueTask DisposeAsync()
		{
			await client.DisposeAsync();
			await host.DisposeAsync();
		}
	}
}
