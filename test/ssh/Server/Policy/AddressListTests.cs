// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Text;

using GoldBull.Ssh.Server.Policy.Doubles;

using Microsoft.Extensions.Options;

namespace GoldBull.Ssh.Server.Policy;

/// <summary>Which client addresses are served, directly or behind a relay.</summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class AddressListTests : IDisposable
{
	private const string RELAY = "192.0.2.1";

	private readonly CancellationTokenSource _timeout = CancellationTokenSource.CreateLinkedTokenSource(TestContext.Current.CancellationToken);

	public AddressListTests() => _timeout.CancelAfter(TimeSpan.FromSeconds(30));

	private CancellationToken Token => _timeout.Token;

	public void Dispose() => _timeout.Dispose();

	[Fact]
	[Trait("Case", "TC-DEFENCE-005")]
	public async Task MappedSource_IsDeniedAsItsIPv4Address()
	{
		await using PolicyServer server = await StartAsync(static options => options.DeniedNetworks.Add("192.0.2.1/32"));

		await AssertRefusedAsync(server, "::ffff:192.0.2.1");
		await AssertServedAsync(server, "::ffff:192.0.2.2");
	}

	[Fact]
	[Trait("Case", "TC-DEFENCE-006")]
	public async Task DeniedSource_GetsItsReasonAndNoKeyExchange()
	{
		await using PolicyServer server = await StartAsync(static options => options.DeniedNetworks.Add("198.51.100.0/24"));

		await AssertRefusedAsync(server, "198.51.100.7");
		await AssertServedAsync(server, "192.0.2.7");
	}

	[Fact]
	[Trait("Case", "TC-DEFENCE-007")]
	public async Task AllowList_RefusesEveryOtherSource()
	{
		await using PolicyServer server = await StartAsync(static options => options.AllowedNetworks.Add("192.0.2.0/24"));

		await AssertServedAsync(server, "192.0.2.7");
		await AssertRefusedAsync(server, "203.0.113.7");
	}

	// An empty allow list is for every source; a deny list beside it still refuses.
	[Fact]
	[Trait("Case", "TC-DEFENCE-007")]
	public async Task EmptyAllowList_ServesEverySourceThatIsNotDenied()
	{
		await using PolicyServer server = await StartAsync(static options => options.DeniedNetworks.Add("198.51.100.0/24"));

		await AssertServedAsync(server, "192.0.2.7");
		await AssertServedAsync(server, "203.0.113.7");
		await AssertServedAsync(server, "2001:db8::7");
		await AssertRefusedAsync(server, "198.51.100.7");
	}

	[Fact]
	[Trait("Case", "TC-DEFENCE-008")]
	public async Task DeniedAddressInAnAllowedNetwork_IsRefused()
	{
		await using PolicyServer server = await StartAsync(static options =>
		{
			options.AllowedNetworks.Add("192.0.2.0/24");
			options.DeniedNetworks.Add("192.0.2.7/32");
		});

		await AssertRefusedAsync(server, "192.0.2.7");
		await AssertServedAsync(server, "192.0.2.8");
	}

	[Fact]
	[Trait("Case", "TC-DEFENCE-009")]
	public async Task NetworkThatCannotBeRead_StopsTheStartAndIsNamed()
	{
		await using PolicyServer server = new(static builder =>
			builder.UpdateDefenceOptions(PolicyServer.OWNER, static options => options.DeniedNetworks.Add("192.0.2.0/33")));

		OptionsValidationException error = await Assert.ThrowsAsync<OptionsValidationException>(() => server.StartServicesAsync(Token));

		Assert.Contains(error.Failures, static text => text.Contains("192.0.2.0/33", StringComparison.Ordinal));
	}

	// Read as its whole network, "192.0.2.7/24" in an allow list would serve 255 addresses that nobody wrote.
	[Theory]
	[InlineData(true, "192.0.2.7/24")]
	[InlineData(false, "192.0.2.7/24")]
	[InlineData(true, "2001:db8::1/64")]
	[InlineData(true, "::ffff:192.0.2.7/120")]
	[Trait("Case", "TC-DEFENCE-009")]
	public async Task NetworkWithBitsBeyondItsPrefix_StopsTheStartAndIsNamed(bool allow, string network)
	{
		await using PolicyServer server = new(builder => builder.UpdateDefenceOptions(
			PolicyServer.OWNER,
			options => (allow ? options.AllowedNetworks : options.DeniedNetworks).Add(network)));

		OptionsValidationException error = await Assert.ThrowsAsync<OptionsValidationException>(() => server.StartServicesAsync(Token));

		Assert.Contains(error.Failures, text => text.Contains(network, StringComparison.Ordinal));
	}

	// Anyone can bring refusals about as fast as they can connect, so only so many of them are recorded one by one.
	[Fact]
	[Trait("Case", "TC-DEFENCE-006")]
	public async Task RefusalsAtTheAccept_AreRecordedAndBoundedInNumber()
	{
		ManualTimeProvider time = new();
		await using PolicyServer server = await PolicyServer.StartAsync(
			Token,
			static builder => builder.UpdateDefenceOptions(PolicyServer.OWNER, static options => options.DeniedNetworks.Add("198.51.100.0/24")),
			time);

		for (int index = 0; index < 30; index++)
		{
			await AssertRefusedAsync(server, "198.51.100.7");
		}

		time.Advance(TimeSpan.FromSeconds(1));
		await AssertRefusedAsync(server, "198.51.100.8");

		// Each record is written on a task of its own, so they arrive in no particular order.
		await Waiting.UntilAsync(() => Refusals(server).Length >= 11, Token);
		SshAuditEvent[] refusals = Refusals(server);
		Assert.Equal(11, refusals.Length);
		SshAuditEvent summary = Assert.Single(refusals, static record => record.Properties.ContainsKey("unrecorded"));
		Assert.Equal("20", summary.Properties["unrecorded"]);
		Assert.All(refusals, static record => Assert.Equal(SshDisconnectReason.HostNotAllowedToConnect, record.DisconnectReason));
		Assert.All(refusals.Where(record => record != summary), static record =>
			Assert.Equal(IPAddress.Parse("198.51.100.7"), Assert.IsType<IPEndPoint>(record.RemoteEndPoint).Address));
	}

	[Fact]
	[Trait("Case", "TC-DEFENCE-010")]
	public async Task RelayedDeniedSource_IsRefusedAndRecordedByItsOwnAddress()
	{
		await using PolicyServer server = await StartBehindRelayAsync(static options => options.DeniedNetworks.Add("203.0.113.9/32"));
		await using InMemoryCarrier relayed = server.Listener.Connect(RELAY);
		await relayed.Stream.WriteAsync(Header("203.0.113.9"), Token);

		Assert.Equal(SshDisconnectReason.HostNotAllowedToConnect, await Waiting.RefusalAsync(relayed, Token));
		IPAddress source = IPAddress.Parse("203.0.113.9");
		await Waiting.UntilAsync(() => server.Audit.Events.Any(record => record.RemoteEndPoint is IPEndPoint end && end.Address.Equals(source)), Token);
		Assert.DoesNotContain(server.Audit.Events, static record => record.RemoteEndPoint is IPEndPoint end && end.Address.Equals(IPAddress.Parse(RELAY)));
	}

	[Fact]
	[Trait("Case", "TC-DEFENCE-011")]
	public async Task HeaderFromAnUntrustedSource_ClosesTheConnection()
	{
		await using PolicyServer server = await StartBehindRelayAsync(static _ => { });
		await using InMemoryCarrier forged = server.Listener.Connect("198.51.100.66");

		// The server can close before it is written to, since the address alone already decides.
		try
		{
			await forged.Stream.WriteAsync(Header("192.0.2.200"), Token);
		}
		catch (IOException)
		{
		}

		string received = await Waiting.UntilDroppedAsync(forged, Token);

		Assert.DoesNotContain("-sha", received, StringComparison.Ordinal);
		Assert.DoesNotContain(server.Audit.Events, static record => record.RemoteEndPoint is IPEndPoint end && end.Address.Equals(IPAddress.Parse("192.0.2.200")));

		// The same header from the relay is believed, so the two checks above can fail.
		await using InMemoryCarrier relayed = server.Listener.Connect(RELAY);
		await relayed.Stream.WriteAsync(Header("192.0.2.200"), Token);
		await using PolicyPeer peer = await PolicyPeer.LoginAsync(relayed, Token);
		await Waiting.UntilAsync(
			() => server.Audit.Events.Any(static record => record.RemoteEndPoint is IPEndPoint end && end.Address.Equals(IPAddress.Parse("192.0.2.200"))),
			Token);
	}

	[Fact]
	[Trait("Case", "TC-DEFENCE-012")]
	[SuppressMessage("Reliability", "CA2000:Dispose objects before losing scope", Justification = "The carrier under the peer is disposed.")]
	public async Task MissingHeaderFromTheRelay_ClosesTheConnection()
	{
		await using PolicyServer server = await StartBehindRelayAsync(static _ => { });
		await using InMemoryCarrier relayed = server.Listener.Connect(RELAY);
		await relayed.Stream.WriteAsync(Encoding.ASCII.GetBytes(ScriptedPeer.IDENTIFICATION + "\r\n"), Token);

		string received = await Waiting.UntilDroppedAsync(relayed, Token);

		Assert.DoesNotContain("-sha", received, StringComparison.Ordinal);

		// A connection with the header gets the key exchange, whose names carry the text looked for above.
		await using InMemoryCarrier good = server.Listener.Connect(RELAY);
		await good.Stream.WriteAsync(Header("192.0.2.200"), Token);
		ScriptedPeer peer = new(good);
		await peer.SendLineAsync(ScriptedPeer.IDENTIFICATION, Token);
		await peer.ReadLineAsync(Token);
		Assert.Contains("-sha", Encoding.Latin1.GetString(await peer.ReadPacketAsync(Token)), StringComparison.Ordinal);
	}

	[Fact]
	[Trait("Case", "TC-DEFENCE-022")]
	public async Task DeniedConnections_CostNoKeyExchangeAndNoLookup()
	{
		CountingKeyExchange exchange = new();
		await using PolicyServer server = await PolicyServer.StartAsync(Token, builder =>
		{
			builder.UpdateDefenceOptions(PolicyServer.OWNER, static options =>
			{
				options.DeniedNetworks.Add("198.51.100.0/24");
				options.MaximumNewConnectionsPerSecond = 10000;
			});
			builder.ConfigureAlgorithms(exchange.Only);
		});

		for (int index = 0; index < 1000; index++)
		{
			await using InMemoryCarrier refused = server.Listener.Connect("198.51.100.7");
			Assert.Equal(SshDisconnectReason.HostNotAllowedToConnect, await Waiting.RefusalAsync(refused, Token));
		}

		Assert.Equal(0, exchange.Runs);
		Assert.Empty(server.Passwords.Lookups);

		// An allowed address does reach the method, so the count above can be other than zero.
		await Assert.ThrowsAsync<SshDisconnectedException>(async () =>
			await PolicyPeer.HandshakeAsync(server.Listener.Connect(), Token, builder => builder.ConfigureAlgorithms(exchange.Only)));
		Assert.True(exchange.Runs > 0);
	}

	private static SshAuditEvent[] Refusals(PolicyServer server) =>
	[
		.. server.Audit.Events.Where(static record => record.Type == SshAuditEventTypes.CONNECTION && record.Outcome == SshAuditOutcome.Denied),
	];

	private Task<PolicyServer> StartAsync(Action<SshServerDefenceOptions> update) =>
		PolicyServer.StartAsync(Token, builder => builder.UpdateDefenceOptions(PolicyServer.OWNER, update));

	private Task<PolicyServer> StartBehindRelayAsync(Action<SshServerDefenceOptions> update)
	{
		SshProxyProtocolOptions proxy = new();
		proxy.TrustedRelays.Add(IPNetwork.Parse(RELAY + "/32"));

		return PolicyServer.StartWithRulesAsync(
			Token,
			static rules => rules.Sessions(),
			builder =>
			{
				builder.UpdateDefenceOptions(PolicyServer.OWNER, update);
				builder.ConfigureTransport(transport => transport.AddCarrierLayer(PolicyServer.OWNER, "proxy", new SshProxyProtocolCarrierLayer(proxy)));
			});
	}

	private static byte[] Header(string source) => Encoding.ASCII.GetBytes($"PROXY TCP4 {source} 127.0.0.1 50000 22\r\n");

	private async Task AssertRefusedAsync(PolicyServer server, string source)
	{
		await using InMemoryCarrier carrier = server.Listener.Connect(source);
		Assert.Equal(SshDisconnectReason.HostNotAllowedToConnect, await Waiting.RefusalAsync(carrier, Token));
	}

	private async Task AssertServedAsync(PolicyServer server, string source)
	{
		await using PolicyPeer peer = await PolicyPeer.HandshakeAsync(server.Listener.Connect(source), Token);
	}

	/// <summary>A method that counts how often either side runs it and then fails the exchange.</summary>
	private sealed class CountingKeyExchange : ISshKeyExchangeAlgorithm
	{
		private const string NAME = "counting@tests.invalid";

		private int _runs;

		public int Runs => Volatile.Read(ref _runs);

		public string Name => NAME;

		public ISshHash Hash { get; } = new ChattyKeyExchange(0, 1).Hash;

		public SshSharedSecretEncoding SharedSecretEncoding => SshSharedSecretEncoding.ByteString;

		public SshServerProof ServerProof => SshServerProof.HostSignature;

		public SshHostKeyCapabilities RequiredHostKeyCapabilities => SshHostKeyCapabilities.Signature;

		public int SecurityStrength => 128;

		public IReadOnlyList<SshMessageDeclaration> Messages { get; } = [new(31, SentByServer: true, MaximumCount: 1)];

		public void Only(ISshAlgorithmsBuilder algorithms) => algorithms
			.AddKeyExchange(PolicyServer.OWNER, this)
			.UpdateAlgorithmOrder(PolicyServer.OWNER, SshAlgorithmCategory.KeyExchange, static _ => [NAME]);

		public async ValueTask<SshKeyExchangeResult> RunClientAsync(ISshClientKeyExchangeContext context, CancellationToken cancellationToken = default)
		{
			await context.ReceiveAsync(cancellationToken);

			throw new InvalidOperationException("The double exchanges nothing.");
		}

		public ValueTask<SshKeyExchangeResult> RunServerAsync(ISshServerKeyExchangeContext context, CancellationToken cancellationToken = default)
		{
			Interlocked.Increment(ref _runs);

			throw new SshException("The double exchanges nothing.") { DisconnectReason = SshDisconnectReason.KeyExchangeFailed };
		}
	}
}
