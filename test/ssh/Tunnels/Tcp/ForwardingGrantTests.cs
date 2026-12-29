// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

// Specification: RFC 4254 sections 7.1 and 7.2.

using System.Diagnostics.CodeAnalysis;
using System.Net;

using GoldBull.Ssh.Tunnels.Tcp.Doubles;

namespace GoldBull.Ssh.Tunnels.Tcp;

/// <summary>What a server does for a client while nothing could grant it a forwarding.</summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class ForwardingGrantTests : IDisposable
{
	private const string DIRECT = "direct-tcpip";

	private readonly CancellationTokenSource _timeout = CancellationTokenSource.CreateLinkedTokenSource(TestContext.Current.CancellationToken);

	public ForwardingGrantTests() => _timeout.CancelAfter(TimeSpan.FromSeconds(30));

	private CancellationToken Token => _timeout.Token;

	public void Dispose() => _timeout.Dispose();

	// TCP forwarding brings a policy of its own, for the privileged ports, which grants nothing. With no other, a user
	// must not be able to make the server look up names.
	[Fact]
	[Trait("Case", "TC-FWD-022")]
	public async Task ServerWithoutAPolicy_ResolvesNoName()
	{
		string name = $"{Guid.NewGuid():N}.invalid";
		using NameLookups lookups = new();
		RecordingConnector connector = new();
		await using ForwardingServer server = ForwardingServer.Create(ForwardingServer.With(connector, allow: false));
		await server.StartAsync(Token);
		await using ForwardingClient client = new(server.Connector);
		await using ISshConnection connection = await client.ConnectAsync(Token);

		await AssertProhibitedAsync(connection, name);

		Assert.False(lookups.Asked(name));
		Assert.Empty(connector.Targets);
	}

	// A policy judges the address that is connected to, so the name is looked up before it is asked. This also shows that
	// the lookups are seen at all.
	[Fact]
	[Trait("Case", "TC-FWD-022")]
	public async Task ServerWithAPolicyThatMayAllow_ResolvesTheNameForIt()
	{
		string name = $"{Guid.NewGuid():N}.invalid";
		using NameLookups lookups = new();
		RecordingConnector connector = new();
		await using ForwardingServer server = ForwardingServer.Create(scope =>
		{
			ForwardingServer.With(connector, allow: false)(scope);
			ForwardingServer.Allow(static _ => false)(scope);
		});
		await server.StartAsync(Token);
		await using ForwardingClient client = new(server.Connector);
		await using ISshConnection connection = await client.ConnectAsync(Token);

		await AssertProhibitedAsync(connection, name);

		Assert.True(lookups.Asked(name));
		Assert.Empty(connector.Targets);
	}

	[Fact]
	[Trait("Case", "TC-FWD-022")]
	[Trait("Case", "TC-FWD-023")]
	public async Task RestrictionThatAllows_GrantsNothing()
	{
		string name = $"{Guid.NewGuid():N}.invalid";
		using NameLookups lookups = new();
		RecordingConnector connector = new();
		await using ForwardingServer server = ForwardingServer.Create(scope =>
		{
			ForwardingServer.With(connector, allow: false)(scope);
			scope.AddForwardingPolicy(ForwardingClient.OWNER, "restriction", new AllowingRestriction());
		});
		await server.StartAsync(Token);
		await using ForwardingClient client = new(server.Connector);
		await using ISshConnection connection = await client.ConnectAsync(Token);
		int port = Sockets.FreePort();

		await AssertProhibitedAsync(connection, name);
		SshRequestReply reply = await connection.SendGlobalRequestAsync(Wire.Listen("127.0.0.1", port), Token);

		Assert.False(lookups.Asked(name));
		Assert.Empty(connector.Targets);
		Assert.False(reply.Succeeded);
		Assert.False(await Sockets.CanConnectAsync(IPAddress.Loopback, port, Token));
	}

	private async Task AssertProhibitedAsync(ISshConnection connection, string host)
	{
		SshChannelOpenException refused = await Assert.ThrowsAsync<SshChannelOpenException>(
			() => connection.OpenChannelAsync(DIRECT, Wire.Open(host, 80), Token).AsTask());

		Assert.Equal(SshChannelOpenFailureReason.AdministrativelyProhibited, refused.FailureReason);
	}

	private sealed class AllowingRestriction : ISshForwardingRestriction
	{
		public ValueTask<SshForwardingDecision> AuthorizeAsync(SshForwardingContext context, CancellationToken cancellationToken = default) =>
			ValueTask.FromResult(SshForwardingDecision.Allow);
	}
}
