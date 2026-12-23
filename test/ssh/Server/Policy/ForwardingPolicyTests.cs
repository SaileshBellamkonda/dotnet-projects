// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Collections.Concurrent;
using System.Net.Sockets;

using GoldBull.Ssh.Server.Policy.Doubles;

namespace GoldBull.Ssh.Server.Policy;

/// <summary>Which targets and listeners are served.</summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed partial class ForwardingPolicyTests : IDisposable
{
	private readonly CancellationTokenSource _timeout = CancellationTokenSource.CreateLinkedTokenSource(TestContext.Current.CancellationToken);

	public ForwardingPolicyTests() => _timeout.CancelAfter(TimeSpan.FromSeconds(30));

	private CancellationToken Token => _timeout.Token;

	public void Dispose() => _timeout.Dispose();

	[Fact]
	[Trait("Case", "TC-POLICY-009")]
	public async Task ForwardingWithoutRules_IsDenied()
	{
		await using PolicyServer server = await PolicyServer.StartWithRulesAsync(Token, static rules => rules.Sessions());
		await using PolicyPeer peer = await PolicyPeer.LoginAsync(server.Listener.Connect(), Token);

		SshChannelOpenException refused = await Assert.ThrowsAsync<SshChannelOpenException>(async () => await peer.DirectAsync("192.0.2.80", 80, Token));
		Assert.Equal(SshChannelOpenFailureReason.AdministrativelyProhibited, refused.FailureReason);
		Assert.False(await peer.ListenAsync("127.0.0.1", Token));

		(ISshChannel session, bool accepted) = await peer.SessionAsync(SshSessionRequests.Shell(), Token);
		Assert.True(accepted);

		foreach (string name in new[] { "x11-req", "agent-req", "auth-agent-req@openssh.com" })
		{
			Assert.False(await session.SendRequestAsync(new SshRequest(name, X11(), WantReply: true), Token), name);
		}
	}

	[Theory]
	[InlineData("localhost")]
	[InlineData("2130706433")]
	[InlineData("127.0.0.1")]
	[InlineData("loopback.test")]
	[Trait("Case", "TC-POLICY-010")]
	public async Task DeniedNetwork_IsMatchedOnTheResolvedAddress(string host)
	{
		using TcpListener target = new(IPAddress.Loopback, 0);
		target.Start();
		int port = ((IPEndPoint)target.LocalEndpoint).Port;
		await using PolicyServer server = await PolicyServer.StartWithRulesAsync(Token, static rules => rules
			.Sessions()
			.Forward()
			.Forward("127.0.0.0/8", SshAccessRuleEffect.Deny)
			.Forward("::1/128", SshAccessRuleEffect.Deny),
			builder => builder.ConfigureForwarding(static forwarding => forwarding.UseForwardingNameResolver(PolicyServer.OWNER, new ScriptedResolver(IPAddress.Loopback))));
		await using PolicyPeer peer = await PolicyPeer.LoginAsync(server.Listener.Connect(), Token);

		SshChannelOpenException refused = await Assert.ThrowsAsync<SshChannelOpenException>(async () => await peer.DirectAsync(host, port, Token));

		Assert.Equal(SshChannelOpenFailureReason.AdministrativelyProhibited, refused.FailureReason);
		Assert.False(target.Pending());

		// The listener does report a connection that is made.
		using TcpClient control = new();
		await control.ConnectAsync(IPAddress.Loopback, port, Token);
		await Waiting.UntilAsync(target.Pending, Token);
	}

	// The resolver answers an allowed address first and a denied one from then on, as a rebinding name server does.
	[Fact]
	[Trait("Case", "TC-POLICY-011")]
	public async Task AllowedName_IsConnectedToByTheAddressThatWasChecked()
	{
		ScriptedResolver resolver = new(IPAddress.Parse("192.0.2.80"), IPAddress.Loopback);
		RecordingConnector connector = new();
		await using PolicyServer server = await PolicyServer.StartWithRulesAsync(
			Token,
			static rules => rules.Sessions().Forward().Forward("127.0.0.0/8", SshAccessRuleEffect.Deny),
			builder => builder.ConfigureForwarding(forwarding =>
			{
				forwarding.UseForwardingNameResolver(PolicyServer.OWNER, resolver);
				forwarding.RemoveForwardingConnector(PolicyServer.OWNER, SshTcpForwardingProtocol.PROTOCOL_NAME);
				forwarding.AddForwardingConnector(PolicyServer.OWNER, connector);
			}));
		await using PolicyPeer peer = await PolicyPeer.LoginAsync(server.Listener.Connect(), Token);

		SshChannelOpenException refused = await Assert.ThrowsAsync<SshChannelOpenException>(async () => await peer.DirectAsync("rebinding.test", 80, Token));

		Assert.Equal(SshChannelOpenFailureReason.ConnectFailed, refused.FailureReason);
		Assert.Equal("192.0.2.80", Assert.Single(connector.Targets).Address);
		Assert.Equal(["rebinding.test"], resolver.Names);
	}

	[Fact]
	[Trait("Case", "TC-POLICY-012")]
	public async Task MappedAddress_IsDeniedAsItsIPv4Address()
	{
		await using PolicyServer server = await PolicyServer.StartWithRulesAsync(Token, static rules => rules
			.Sessions()
			.Forward()
			.Forward("10.0.0.0/8", SshAccessRuleEffect.Deny));
		await using PolicyPeer peer = await PolicyPeer.LoginAsync(server.Listener.Connect(), Token);

		SshChannelOpenException refused = await Assert.ThrowsAsync<SshChannelOpenException>(async () => await peer.DirectAsync("::ffff:10.0.0.1", 80, Token));

		Assert.Equal(SshChannelOpenFailureReason.AdministrativelyProhibited, refused.FailureReason);
	}

	[Fact]
	[Trait("Case", "TC-POLICY-013")]
	public async Task LoopbackBindRule_RefusesOtherBindAddresses()
	{
		await using PolicyServer server = await PolicyServer.StartWithRulesAsync(Token, static rules => rules
			.Sessions()
			.Forward("127.0.0.0/8", operation: SshForwardingOperation.Listen));
		await using PolicyPeer peer = await PolicyPeer.LoginAsync(server.Listener.Connect(), Token);

		Assert.True(await peer.ListenAsync("127.0.0.1", Token));
		Assert.False(await peer.ListenAsync("0.0.0.0", Token));
		Assert.False(await peer.ListenAsync(string.Empty, Token));
	}

	// Without a network, port or user a rule is for all of them. Its operation is connecting, the default.
	[Fact]
	[Trait("Case", "TC-POLICY-009")]
	public async Task AllowRuleThatSetsOnlyItsEffect_ConnectsToAnyTargetAndListensNowhere()
	{
		using TcpListener target = new(IPAddress.Loopback, 0);
		target.Start();
		int port = ((IPEndPoint)target.LocalEndpoint).Port;
		await using PolicyServer server = await PolicyServer.StartWithRulesAsync(Token, static rules =>
		{
			rules.Sessions();
			rules.Forwarding.Add(new SshForwardingAccessRule { Effect = SshAccessRuleEffect.Allow });
		});
		await using PolicyPeer peer = await PolicyPeer.LoginAsync(server.Listener.Connect(), Token);

		await using ISshChannel forwarded = await peer.DirectAsync("127.0.0.1", port, Token);
		using TcpClient accepted = await target.AcceptTcpClientAsync(Token);

		Assert.False(await peer.ListenAsync("127.0.0.1", Token));
	}

	// The fields of an x11-req (RFC 4254 section 6.3.1); the other requests ignore them.
	private static byte[] X11() =>
		new PeerDataWriter().WriteBoolean(false).WriteString("MIT-MAGIC-COOKIE-1").WriteString("00").WriteUInt32(0).ToArray();

	/// <summary>Notes the targets it is asked for and connects to none.</summary>
	private sealed class RecordingConnector : ISshForwardingConnector
	{
		public ConcurrentQueue<SshForwardingEndpoint> Targets { get; } = new();

		public string ProtocolName => SshTcpForwardingProtocol.PROTOCOL_NAME;

		public ValueTask<ISshForwardedConnection> ConnectAsync(SshForwardingEndpoint target, CancellationToken cancellationToken = default)
		{
			Targets.Enqueue(target);

			throw new IOException("The double connects to nothing.");
		}
	}
}
