// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Diagnostics.CodeAnalysis;
using System.Net;
using System.Text;

using GoldBull.Ssh.Server.Defence;
using GoldBull.Ssh.Server.Doubles;
using GoldBull.Ssh.Server.Features;

using Microsoft.Extensions.Options;

namespace GoldBull.Ssh.Server.Hosting;

/// <summary>What a peer that has not authenticated gets, and for how long.</summary>
/// <remarks>
/// <para>
/// Specification: RFC 4252 sections 4 and 6; RFC 4253 sections 4.2, 7 and 11.1.
/// </para>
/// </remarks>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class PreAuthenticationTests : IDisposable
{
	private readonly CancellationTokenSource _timeout = CancellationTokenSource.CreateLinkedTokenSource(TestContext.Current.CancellationToken);

	public PreAuthenticationTests() => _timeout.CancelAfter(TimeSpan.FromSeconds(20));

	private CancellationToken Token => _timeout.Token;

	public void Dispose() => _timeout.Dispose();

	[Fact]
	[Trait("Case", "TC-SERVER-005")]
	public async Task Accept_AboveTheUnauthenticatedLimits_RefusesTheExcessOnly()
	{
		await using ServerHost host = await StartAsync(static defence =>
		{
			defence.MaximumUnauthenticatedConnections = 2;
			defence.MaximumUnauthenticatedPerSource = 1;
		});
		await using InMemoryCarrier held = host.Listener.Connect(From("192.0.2.1"));

		await using InMemoryCarrier sameSource = host.Listener.Connect(From("192.0.2.1"));
		await AssertRefusedAsync(sameSource, SshDisconnectReason.TooManyConnections);

		await using ClientPeer admitted = await ClientPeer.LoginAsync(host.Listener.Connect(From("192.0.2.2")), Token);
		Assert.Equal("ok", await admitted.RunAsync("ok", Token));

		await using InMemoryCarrier secondHeld = host.Listener.Connect(From("192.0.2.3"));
		await using InMemoryCarrier overTotal = host.Listener.Connect(From("192.0.2.4"));
		await AssertRefusedAsync(overTotal, SshDisconnectReason.TooManyConnections);

		await using ClientPeer first = await ClientPeer.LoginAsync(held, Token);
		await using ClientPeer second = await ClientPeer.LoginAsync(secondHeld, Token);
		Assert.Equal("held", await first.RunAsync("held", Token));
		Assert.Equal("second", await second.RunAsync("second", Token));
	}

	[Fact]
	[Trait("Case", "TC-SERVER-005")]
	public async Task Accept_AboveTheRateOfNewConnections_RefusesUntilTheSecondHasPassed()
	{
		ManualTimeProvider time = new();
		await using ServerHost host = await StartAsync(static defence => defence.MaximumNewConnectionsPerSecond = 2, time);
		await using InMemoryCarrier first = host.Listener.Connect(From("192.0.2.1"));
		await using InMemoryCarrier second = host.Listener.Connect(From("192.0.2.2"));

		await using InMemoryCarrier third = host.Listener.Connect(From("192.0.2.3"));
		await AssertRefusedAsync(third, SshDisconnectReason.TooManyConnections);
		time.Advance(TimeSpan.FromMilliseconds(999));
		await using InMemoryCarrier early = host.Listener.Connect(From("192.0.2.4"));
		await AssertRefusedAsync(early, SshDisconnectReason.TooManyConnections);

		time.Advance(TimeSpan.FromMilliseconds(1));

		await using ClientPeer later = await ClientPeer.LoginAsync(host.Listener.Connect(From("192.0.2.5")), Token);
	}

	[Theory]
	[InlineData("192.0.2.7")]
	[InlineData("::ffff:192.0.2.7")]
	[InlineData("203.0.113.1")]
	[InlineData("2001:db8::7")]
	[InlineData("198.51.100.9")]
	[Trait("Case", "TC-SERVER-006")]
	public async Task Accept_AddressThatIsDeniedOrNotAllowed_IsRefusedBeforeKeyExchange(string address)
	{
		await using ServerHost host = await StartAsync(Lists);

		await using InMemoryCarrier refused = host.Listener.Connect(From(address));

		await AssertRefusedAsync(refused, SshDisconnectReason.HostNotAllowedToConnect);
	}

	[Theory]
	[InlineData("192.0.2.8")]
	[InlineData("::ffff:192.0.2.8")]
	[InlineData("198.51.100.8")]
	[InlineData("2001:db8:1::5")]
	[Trait("Case", "TC-SERVER-006")]
	public async Task Accept_AddressThatIsAllowed_IsServed(string address)
	{
		await using ServerHost host = await StartAsync(Lists);

		await using ClientPeer allowed = await ClientPeer.LoginAsync(host.Listener.Connect(From(address)), Token);

		Assert.Equal("ok", await allowed.RunAsync("ok", Token));
	}

	[Fact]
	[Trait("Case", "TC-SERVER-006")]
	public async Task Accept_CarrierWithoutAddress_IsServedOnlyWithoutAnyList()
	{
		await using ServerHost open = await StartAsync(static _ => { });
		await using ClientPeer served = await ClientPeer.LoginAsync(open.Listener.Connect(), Token);
		await using ServerHost denying = await StartAsync(static defence => defence.DeniedNetworks.Add("198.51.100.0/24"));
		await using InMemoryCarrier unknown = denying.Listener.Connect();
		await AssertRefusedAsync(unknown, SshDisconnectReason.HostNotAllowedToConnect);
		await using ServerHost allowing = await StartAsync(static defence => defence.AllowedNetworks.Add("0.0.0.0/0"));

		await using InMemoryCarrier refused = allowing.Listener.Connect();

		await AssertRefusedAsync(refused, SshDisconnectReason.HostNotAllowedToConnect);
	}

	[Theory]
	[InlineData("192.0.2.0/33")]
	[InlineData("192.0.2.1")]
	[InlineData("example.org/24")]
	[InlineData("")]
	[Trait("Case", "TC-SERVER-006")]
	public async Task Start_WithANetworkThatCannotBeRead_Fails(string network)
	{
		await using ServerHost host = new(builder => builder.UpdateDefenceOptions(ServerHost.OWNER, defence => defence.DeniedNetworks.Add(network)));

		OptionsValidationException error = await Assert.ThrowsAsync<OptionsValidationException>(() => host.StartServicesAsync(Token));

		Assert.Contains(error.Failures, text => text.Contains(nameof(SshServerDefenceOptions.DeniedNetworks), StringComparison.Ordinal)
			&& text.Contains($"'{network}'", StringComparison.Ordinal));
	}

	[Fact]
	[Trait("Case", "TC-SERVER-007")]
	public async Task ChannelOpen_BeforeAuthentication_Disconnects()
	{
		await using ServerHost host = await ServerHost.StartAsync(Token);
		await using ClientPeer client = await ClientPeer.HandshakeAsync(host.Listener.Connect(), Token);
		byte[] open = new PeerDataWriter().WriteString("session").WriteUInt32(0).WriteUInt32(65536).WriteUInt32(32768).ToArray();

		await client.Transport.SendAsync(new SshMessage(SshMessageNumbers.CHANNEL_OPEN, open), Token);

		await Assert.ThrowsAsync<SshDisconnectedException>(async () => await client.ReceiveAsync(Token));
		Assert.Empty(host.Commands.Started);
	}

	[Fact]
	[Trait("Case", "TC-SERVER-007")]
	public async Task GlobalRequest_BeforeAuthentication_Disconnects()
	{
		await using ServerHost host = await ServerHost.StartAsync(Token);
		await using ClientPeer client = await ClientPeer.HandshakeAsync(host.Listener.Connect(), Token);
		byte[] request = new PeerDataWriter().WriteString("tcpip-forward").WriteBoolean(true).WriteString("127.0.0.1").WriteUInt32(0).ToArray();

		await client.Transport.SendAsync(new SshMessage(SshMessageNumbers.GLOBAL_REQUEST, request), Token);

		SshDisconnectedException ended = await Assert.ThrowsAsync<SshDisconnectedException>(async () => await client.ReceiveAsync(Token));
		Assert.Equal(SshDisconnectReason.ProtocolError, ended.Disconnect?.Reason);
	}

	[Fact]
	[Trait("Case", "TC-SERVER-021")]
	public async Task Authentication_NeverDoneOrRepeatedlyFailed_IsCutOffAndTheSourceLockedOut()
	{
		ManualTimeProvider time = new();
		await using ServerHost host = await ServerHost.StartAsync(Token, timeProvider: time);

		await using ClientPeer idle = await ClientPeer.HandshakeAsync(host.Listener.Connect(From("192.0.2.20")), Token);
		Task<SshDisconnectedException> cutOff = Assert.ThrowsAsync<SshDisconnectedException>(async () => await idle.ReceiveAsync(Token));
		await Waiting.AdvanceUntilAsync(time, cutOff, TimeSpan.FromMinutes(1), Token);
		Assert.Equal(SshDisconnectReason.ByApplication, (await cutOff).Disconnect?.Reason);

		for (int i = 0; i < 10; i++)
		{
			await using ClientPeer guess = await ClientPeer.HandshakeAsync(host.Listener.Connect(From("192.0.2.21")), Token);
			Assert.False(await guess.TryPasswordAsync(ClientPeer.USER, "wrong", Token));
		}

		await using InMemoryCarrier locked = host.Listener.Connect(From("192.0.2.21"));
		await AssertRefusedAsync(locked, SshDisconnectReason.HostNotAllowedToConnect);
		await using ClientPeer other = await ClientPeer.LoginAsync(host.Listener.Connect(From("192.0.2.22")), Token);

		time.Advance(TimeSpan.FromMinutes(15) + TimeSpan.FromSeconds(1));

		await using ClientPeer again = await ClientPeer.LoginAsync(host.Listener.Connect(From("192.0.2.21")), Token);
		Assert.Equal("ok", await again.RunAsync("ok", Token));
	}

	[Theory]
	[InlineData("", false)]
	[InlineData("SSH-2.0-slow", false)]
	[InlineData("SSH-2.0-slow\r\n", true)]
	[Trait("Case", "TC-SERVER-021")]
	public async Task Handshake_ThatStalls_IsCutOffAndFreesItsPlace(string sent, bool identified)
	{
		ManualTimeProvider time = new();
		await using ServerHost host = await StartAsync(static defence => defence.MaximumUnauthenticatedPerSource = 1, time);
		await using InMemoryCarrier stalled = host.Listener.Connect(From("192.0.2.30"));
		await stalled.Stream.WriteAsync(Encoding.ASCII.GetBytes(sent), Token);

		Task<string> dropped = Waiting.UntilDroppedAsync(stalled, Token);
		await Waiting.AdvanceUntilAsync(time, dropped, TimeSpan.FromSeconds(10), Token);

		// Before the peer's identification there is no packet to say anything in.
		if (identified)
		{
			Assert.Equal(SshDisconnectReason.KeyExchangeFailed, Refusal.ReasonIn(await dropped));
		}

		await Waiting.UntilAsync(() => host.Connections.List().Count == 0, Token);
		await using ClientPeer next = await ClientPeer.LoginAsync(host.Listener.Connect(From("192.0.2.30")), Token);
	}

	// On the real clock, which also a network process has.
	[Fact]
	[Trait("Case", "TC-SERVER-021")]
	public async Task Handshake_ThatStallsOnARealClock_IsToldWhy()
	{
		await using ServerHost host = await ServerHost.StartAsync(Token, builder =>
			builder.ConfigureTransport(transport => transport.UpdateLimits(ServerHost.OWNER, limits => limits.HandshakeTimeout = TimeSpan.FromSeconds(3))));
		await using InMemoryCarrier stalled = host.Listener.Connect();
		await stalled.Stream.WriteAsync("SSH-2.0-slow\r\n"u8.ToArray(), Token);

		Assert.Equal(SshDisconnectReason.KeyExchangeFailed, Refusal.ReasonIn(await Waiting.UntilDroppedAsync(stalled, Token)));
	}

	private static IPEndPoint From(string address) => new(IPAddress.Parse(address), 50000);

	// IPv4 networks written in their IPv4-mapped form, to be read as the IPv4 networks they are.
	private static void Lists(SshServerDefenceOptions defence)
	{
		defence.AllowedNetworks.Add("192.0.2.0/24");
		defence.AllowedNetworks.Add("::ffff:198.51.100.0/120");
		defence.AllowedNetworks.Add("2001:db8:1::/48");
		defence.DeniedNetworks.Add("192.0.2.7/32");
		defence.DeniedNetworks.Add("::ffff:198.51.100.9/128");
	}

	private Task<ServerHost> StartAsync(Action<SshServerDefenceOptions> update, TimeProvider? time = null) =>
		ServerHost.StartAsync(Token, builder => builder.UpdateDefenceOptions(ServerHost.OWNER, update), time);

	private async Task AssertRefusedAsync(InMemoryCarrier carrier, SshDisconnectReason reason) =>
		Refusal.AssertRefused(await Waiting.UntilDroppedAsync(carrier, Token), reason);
}
