// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using GoldBull.Ssh.Server.Policy.Doubles;

using Microsoft.Extensions.Options;

namespace GoldBull.Ssh.Server.Policy;

/// <summary>The forwarding rules asked directly, and through a server for listen requests that name a host.</summary>
/// <remarks>Specification: none (GoldBull design); RFC 4254 section 7.1 for what the empty address and localhost stand for.</remarks>
public sealed partial class ForwardingPolicyTests
{
	private const SshForwardingOperation CONNECT = SshForwardingOperation.Connect;
	private const SshForwardingOperation LISTEN = SshForwardingOperation.Listen;
	private const SshAccessRuleEffect ALLOW = SshAccessRuleEffect.Allow;
	private const SshAccessRuleEffect DENY = SshAccessRuleEffect.Deny;

	// A name that did not resolve cannot be shown to be outside a denied network, nor inside an allowed one.
	[Fact]
	[Trait("Case", "TC-POLICY-010")]
	public async Task TargetWithoutAnAddress_IsNotProvenToBeAnywhere()
	{
		SshAccessPolicy denying = Forwardings(Rule(CONNECT, ALLOW), Rule(CONNECT, DENY, "10.0.0.0/8"));
		SshAccessPolicy allowing = Forwardings(Rule(CONNECT, ALLOW, "0.0.0.0/0"), Rule(CONNECT, ALLOW));

		Assert.Equal(SshForwardingDecision.Deny, await AskAsync(denying, CONNECT, "unknown.test", address: null));
		Assert.Equal(SshForwardingDecision.Abstain, await AskAsync(allowing, CONNECT, "unknown.test", address: null));
		Assert.Equal(SshForwardingDecision.Allow, await AskAsync(allowing, CONNECT, "known.test", "192.0.2.1"));
	}

	[Theory]
	[InlineData("10.0.0.0/8", "::ffff:10.0.0.1")]
	[InlineData("::ffff:10.0.0.0/104", "10.0.0.1")]
	[InlineData("::ffff:10.0.0.0/104", "::ffff:10.0.0.1")]
	[Trait("Case", "TC-POLICY-012")]
	public async Task MappedForm_OfAnAddressOrANetworkIsTheIPv4One(string network, string address)
	{
		SshAccessPolicy policy = Forwardings(Rule(CONNECT, ALLOW), Rule(CONNECT, DENY, network));

		Assert.Equal(SshForwardingDecision.Deny, await AskAsync(policy, CONNECT, address, address));
		Assert.Equal(SshForwardingDecision.Allow, await AskAsync(policy, CONNECT, "192.0.2.1", "192.0.2.1"));
	}

	[Theory]
	[InlineData("0.0.0.0")]
	[InlineData("::")]
	[InlineData("::ffff:0.0.0.0")]
	[Trait("Case", "TC-POLICY-010")]
	public async Task ConnectingToTheUnspecifiedAddress_IsDenied(string address) =>
		Assert.Equal(SshForwardingDecision.Deny, await AskAsync(Forwardings(Rule(CONNECT, ALLOW)), CONNECT, address, address));

	// A network that merely contains the wildcard is not one that allows listening on every address.
	[Theory]
	[InlineData("0.0.0.0/8", "0.0.0.0")]
	[InlineData("::/128", "::")]
	[InlineData("::/8", "::")]
	[Trait("Case", "TC-POLICY-013")]
	public async Task Wildcard_IsNotAllowedByANetworkThatOnlyHoldsItsAddress(string network, string wildcard) =>
		Assert.Equal(SshForwardingDecision.Abstain, await ListenAsync(Forwardings(Rule(LISTEN, ALLOW, network)), wildcard, wildcard));

	[Fact]
	[Trait("Case", "TC-POLICY-013")]
	public async Task EmptyAddress_IsEveryAddressOfBothFamilies()
	{
		Assert.Equal(SshForwardingDecision.Abstain, await ListenAsync(Forwardings(Rule(LISTEN, ALLOW, "0.0.0.0/8")), string.Empty, "0.0.0.0"));
		Assert.Equal(SshForwardingDecision.Abstain, await ListenAsync(Forwardings(Rule(LISTEN, ALLOW, "0.0.0.0/0")), string.Empty, "0.0.0.0"));
		Assert.Equal(SshForwardingDecision.Allow, await ListenAsync(Forwardings(Rule(LISTEN, ALLOW, "0.0.0.0/0"), Rule(LISTEN, ALLOW, "::/0")), string.Empty, "0.0.0.0"));
		Assert.Equal(SshForwardingDecision.Allow, await ListenAsync(Forwardings(Rule(LISTEN, ALLOW)), string.Empty, "0.0.0.0"));
		// It also listens on the addresses of the denied network.
		Assert.Equal(SshForwardingDecision.Deny, await ListenAsync(Forwardings(Rule(LISTEN, ALLOW), Rule(LISTEN, DENY, "10.0.0.0/8")), string.Empty, "0.0.0.0"));
		Assert.Equal(SshForwardingDecision.Deny, await ListenAsync(Forwardings(Rule(LISTEN, ALLOW), Rule(LISTEN, DENY, "10.0.0.0/8")), "::", "::"));
		Assert.Equal(SshForwardingDecision.Deny, await ListenAsync(Forwardings(Rule(LISTEN, ALLOW), Rule(LISTEN, DENY, "fd00::/8")), string.Empty, "0.0.0.0"));
		Assert.Equal(SshForwardingDecision.Abstain, await ListenAsync(Forwardings(Rule(LISTEN, ALLOW, "0.0.0.0/0")), "::", "::"));
	}

	[Fact]
	[Trait("Case", "TC-POLICY-013")]
	public async Task Localhost_IsTheLoopbackAddressesOfBothFamilies()
	{
		SshForwardingAccessRule four = Rule(LISTEN, ALLOW, "127.0.0.0/8");
		SshForwardingAccessRule six = Rule(LISTEN, ALLOW, "::1/128");

		Assert.Equal(SshForwardingDecision.Abstain, await ListenAsync(Forwardings(four), "localhost", "127.0.0.1"));
		Assert.Equal(SshForwardingDecision.Allow, await ListenAsync(Forwardings(four, six), "LocalHost", "127.0.0.1"));
		Assert.Equal(SshForwardingDecision.Deny, await ListenAsync(Forwardings(four, six, Rule(LISTEN, DENY, "::1/128")), "localhost", "127.0.0.1"));
		Assert.Equal(SshForwardingDecision.Abstain, await ListenAsync(Forwardings(four, six), "localhost", address: null));
		Assert.Equal(SshForwardingDecision.Allow, await ListenAsync(Forwardings(four), "127.0.0.1", "127.0.0.1"));
	}

	// Port 0 lets the system choose, so a port that is denied cannot be ruled out.
	[Fact]
	[Trait("Case", "TC-POLICY-013")]
	public async Task Ports_AreMatchedAsAskedAndAChosenOneCountsAsAnyForADenial()
	{
		SshForwardingAccessRule only = Rule(LISTEN, ALLOW, port: 8080);
		SshForwardingAccessRule[] notOne = [Rule(LISTEN, ALLOW), Rule(LISTEN, DENY, port: 40000)];

		Assert.Equal(SshForwardingDecision.Allow, await ListenAsync(Forwardings(only), "127.0.0.1", "127.0.0.1", 8080));
		Assert.Equal(SshForwardingDecision.Abstain, await ListenAsync(Forwardings(only), "127.0.0.1", "127.0.0.1", 0));
		Assert.Equal(SshForwardingDecision.Abstain, await ListenAsync(Forwardings(only), "127.0.0.1", "127.0.0.1", 8081));
		Assert.Equal(SshForwardingDecision.Deny, await ListenAsync(Forwardings(notOne), "127.0.0.1", "127.0.0.1", 0));
		Assert.Equal(SshForwardingDecision.Allow, await ListenAsync(Forwardings(notOne), "127.0.0.1", "127.0.0.1", 8080));
	}

	// Agent forwarding and the like have no address. Only a rule that names the protocol grants them.
	[Fact]
	[Trait("Case", "TC-POLICY-009")]
	public async Task ForwardingWithoutANetworkAddress_NeedsARuleThatNamesItsProtocol()
	{
		SshForwardingAccessRule every = Rule(LISTEN, ALLOW);
		SshForwardingAccessRule agent = new() { Operation = LISTEN, Effect = ALLOW, ProtocolName = "agent" };

		Assert.Equal(SshForwardingDecision.Abstain, await AskAsync(Forwardings(every), LISTEN, string.Empty, address: null, port: 0, protocol: "agent"));
		Assert.Equal(SshForwardingDecision.Allow, await AskAsync(Forwardings(agent), LISTEN, string.Empty, address: null, port: 0, protocol: "agent"));
		Assert.Equal(SshForwardingDecision.Abstain, await ListenAsync(Forwardings(agent), "127.0.0.1", "127.0.0.1"));
	}

	[Fact]
	[Trait("Case", "TC-POLICY-002")]
	public async Task Users_OfARuleAreMatchedLooselyOnlyToRefuse()
	{
		SshForwardingAccessRule[] rules =
		[
			new() { Effect = ALLOW, UserName = "alice" },
			new() { Effect = ALLOW, Port = 22 },
			new() { Effect = DENY, Port = 22, UserName = "alice" },
		];

		Assert.Equal(SshForwardingDecision.Allow, await AskAsync(Forwardings(rules), CONNECT, "192.0.2.1", "192.0.2.1"));
		Assert.Equal(SshForwardingDecision.Abstain, await AskAsync(Forwardings(rules), CONNECT, "192.0.2.1", "192.0.2.1", user: "ALICE"));
		Assert.Equal(SshForwardingDecision.Deny, await AskAsync(Forwardings(rules), CONNECT, "192.0.2.1", "192.0.2.1", port: 22, user: "ALICE"));
		Assert.Equal(SshForwardingDecision.Deny, await AskAsync(Forwardings(rules), CONNECT, "192.0.2.1", "192.0.2.1", user: null));
	}

	[Theory]
	[InlineData("10.0.0.1/8", null, null)]
	[InlineData("10.0.0.0", null, null)]
	[InlineData("::1/64", null, null)]
	[InlineData("localhost/8", null, null)]
	[InlineData("", null, null)]
	[InlineData(null, -1, null)]
	[InlineData(null, 65536, null)]
	[InlineData(null, null, " ")]
	[Trait("Case", "TC-POLICY-009")]
	public void RuleThatCannotBeRead_IsRefused(string? network, int? port, string? protocol) =>
		Assert.Throws<ArgumentException>(() => Forwardings(new SshForwardingAccessRule { Network = network, Port = port, ProtocolName = protocol }));

	[Fact]
	[Trait("Case", "TC-POLICY-009")]
	public async Task ServerWithANetworkThatCannotBeRead_DoesNotStart() =>
		await Assert.ThrowsAsync<OptionsValidationException>(async () =>
		{
			await using PolicyServer server = await PolicyServer.StartWithRulesAsync(Token, static rules => rules.Forward("10.0.0.1/8", SshAccessRuleEffect.Deny));
		});

	[Theory]
	[InlineData("localhost", false)]
	[InlineData("wildcard.test", false)]
	[InlineData("LOCALHOST.", true)]
	[InlineData("loopback.test", true)]
	[Trait("Case", "TC-POLICY-013")]
	public async Task ListeningOnAName_IsJudgedByWhatItWouldListenOn(string host, bool served)
	{
		ScriptedResolver resolver = new(host == "wildcard.test" ? IPAddress.Any : IPAddress.Loopback);
		await using PolicyServer server = await PolicyServer.StartWithRulesAsync(
			Token,
			static rules => rules.Sessions().Forward("127.0.0.0/8", operation: SshForwardingOperation.Listen),
			builder => builder.ConfigureForwarding(forwarding => forwarding.UseForwardingNameResolver(PolicyServer.OWNER, resolver)));
		await using PolicyPeer peer = await PolicyPeer.LoginAsync(server.Listener.Connect(), Token);

		Assert.Equal(served, await peer.ListenAsync(host, Token));
	}

	[Fact]
	[Trait("Case", "TC-POLICY-009")]
	public async Task NameOfATarget_IsNotLookedUpWhereNoRuleGrantsAForwarding()
	{
		ScriptedResolver resolver = new(IPAddress.Loopback);
		await using PolicyServer server = await PolicyServer.StartWithRulesAsync(
			Token,
			static rules => rules.Sessions().Forward("10.0.0.0/8", SshAccessRuleEffect.Deny),
			builder => builder.ConfigureForwarding(forwarding => forwarding.UseForwardingNameResolver(PolicyServer.OWNER, resolver)));
		await using PolicyPeer peer = await PolicyPeer.LoginAsync(server.Listener.Connect(), Token);

		await Assert.ThrowsAsync<SshChannelOpenException>(async () => await peer.DirectAsync("secret.test", 80, Token));
		Assert.False(await peer.ListenAsync("secret.test", Token));
		Assert.Empty(resolver.Names);
	}

	// Whatever a resolver does wrong, nothing is connected to.
	[Theory]
	[InlineData(false)]
	[InlineData(true)]
	[Trait("Case", "TC-POLICY-010")]
	public async Task ResolverThatFailsOrAnswersNothing_ConnectsNowhere(bool fails)
	{
		RecordingConnector connector = new();
		await using PolicyServer server = await PolicyServer.StartWithRulesAsync(
			Token,
			static rules => rules.Sessions().Forward(),
			builder => builder.ConfigureForwarding(forwarding =>
			{
				forwarding.UseForwardingNameResolver(PolicyServer.OWNER, new BrokenResolver(fails));
				forwarding.RemoveForwardingConnector(PolicyServer.OWNER, SshTcpForwardingProtocol.PROTOCOL_NAME);
				forwarding.AddForwardingConnector(PolicyServer.OWNER, connector);
			}));
		await using PolicyPeer peer = await PolicyPeer.LoginAsync(server.Listener.Connect(), Token);

		SshChannelOpenException refused = await Assert.ThrowsAsync<SshChannelOpenException>(async () => await peer.DirectAsync("broken.test", 80, Token));

		Assert.Equal(SshChannelOpenFailureReason.AdministrativelyProhibited, refused.FailureReason);
		Assert.Empty(connector.Targets);
	}

	private static SshForwardingAccessRule Rule(SshForwardingOperation operation, SshAccessRuleEffect effect, string? network = null, int? port = null) =>
		new() { Operation = operation, Effect = effect, Network = network, Port = port };

	private static SshAccessPolicy Forwardings(params SshForwardingAccessRule[] rules)
	{
		SshAccessPolicyOptions options = new();

		foreach (SshForwardingAccessRule rule in rules)
		{
			options.Forwarding.Add(rule);
		}

		return new SshAccessPolicy(options);
	}

	private ValueTask<SshForwardingDecision> ListenAsync(SshAccessPolicy policy, string host, string? address, int port = 8080) =>
		AskAsync(policy, LISTEN, host, address, port);

	private ValueTask<SshForwardingDecision> AskAsync(
		SshAccessPolicy policy,
		SshForwardingOperation operation,
		string host,
		string? address,
		int port = 80,
		string? user = PolicyServer.USER,
		string protocol = SshTcpForwardingProtocol.PROTOCOL_NAME) =>
		policy.AuthorizeAsync(
			new SshForwardingContext
			{
				Connection = new NamedConnection(user),
				Operation = operation,
				ProtocolName = protocol,
				Endpoint = new SshForwardingEndpoint(host, port),
				ResolvedAddress = address is null ? null : IPAddress.Parse(address),
			},
			Token);

	private sealed class BrokenResolver(bool fails) : ISshNameResolver
	{
		public ValueTask<IReadOnlyList<IPAddress>> ResolveAsync(string name, CancellationToken cancellationToken = default) =>
			fails ? throw new InvalidOperationException("The double fails.") : ValueTask.FromResult<IReadOnlyList<IPAddress>>([]);
	}
}
