// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Diagnostics.CodeAnalysis;
using System.Net;
using System.Text;

using GoldBull.Ssh.Carriers.ProxyProtocol.Doubles;

using Microsoft.Extensions.Options;

namespace GoldBull.Ssh.Carriers.ProxyProtocol;

/// <summary>
/// Reading the PROXY protocol header of a relay.
/// </summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
[SuppressMessage("Reliability", "CA2000:Dispose objects before losing scope", Justification = "The layer takes the server's end over.")]
public sealed partial class ProxyProtocolTests : IDisposable
{
	private const string IDENTIFICATION = "SSH-2.0-relayed\r\n";

	private static readonly IPEndPoint Relay = new(IPAddress.Parse("10.0.0.1"), 40000);
	private static readonly IPEndPoint Listener = new(IPAddress.Parse("10.0.0.9"), 22);
	private static readonly IPEndPoint Client = new(IPAddress.Parse(ProxyHeader.SOURCE), ProxyHeader.SOURCE_PORT);

	private readonly CancellationTokenSource _timeout = CancellationTokenSource.CreateLinkedTokenSource(TestContext.Current.CancellationToken);
	private readonly ManualTimeProvider _time = new();

	public ProxyProtocolTests() => _timeout.CancelAfter(TimeSpan.FromSeconds(30));

	private CancellationToken Token => _timeout.Token;

	// The server records no audit events yet. The address it uses is checked against its other parts below.
	[Fact]
	[Trait("Category", "Pending")]
	[Trait("Case", "TC-PROXY-001")]
	public async Task HeaderSource_IsTheClientOfAuditAndLimits()
	{
		await using RelayedServer server = RelayedServer.Behind(
			Relay,
			static builder => builder.UpdateDefenceOptions(RelayedServer.OWNER, static defence => defence.MaximumUnauthenticatedPerSource = 1));
		await server.StartAsync(Token);

		await using InMemoryCarrier first = await DialAsync(server, ProxyHeader.Version1());
		Assert.StartsWith("SSH-2.0-", await ReadLineAsync(first), StringComparison.Ordinal);
		await using InMemoryCarrier second = await DialAsync(server, ProxyHeader.Version1());
		await DrainAsync(second);
		await using InMemoryCarrier other = await DialAsync(server, ProxyHeader.Version1($"PROXY TCP4 203.0.113.10 10.0.0.9 {ProxyHeader.SOURCE_PORT} 22"));

		Assert.StartsWith("SSH-2.0-", await ReadLineAsync(other), StringComparison.Ordinal);
		Assert.Equal(Client, (await server.Audit.WaitForAsync(Client, Token)).RemoteEndPoint);
	}

	[Theory]
	[InlineData(ProxyHeader.TCP4, ProxyHeader.SOURCE, "10.0.0.9")]
	[InlineData(ProxyHeader.TCP6, "2001:db8::9", "2001:db8::1")]
	[Trait("Case", "TC-PROXY-002")]
	public async Task Version2_GivesTheAddressesOfTheHeader(byte family, string source, string destination)
	{
		byte[] header = ProxyHeader.Version2(ProxyHeader.PROXY, family, ProxyHeader.Addresses(source, destination));

		await using ISshCarrier carrier = await AcceptAsync(header);

		Assert.Equal(new IPEndPoint(IPAddress.Parse(source), ProxyHeader.SOURCE_PORT), carrier.RemoteEndPoint);
		Assert.Equal(new IPEndPoint(IPAddress.Parse(destination), 22), carrier.LocalEndPoint);
	}

	[Fact]
	[Trait("Case", "TC-PROXY-003")]
	public async Task NothingIsWritten_BeforeTheHeader()
	{
		(InMemoryCarrier far, InMemoryCarrier near) = Pair(Relay);
		await using InMemoryCarrier owned = far;
		Task<ISshCarrier> accept = Layer().AcceptAsync(near, Token).AsTask();
		Task<int> read = far.Stream.ReadAsync(new byte[1], Token).AsTask();

		_time.Advance(TimeSpan.FromSeconds(1));

		Assert.NotSame(read, await Task.WhenAny(read, Task.Delay(TimeSpan.FromMilliseconds(200), Token)));
		Assert.False(accept.IsCompleted);
	}

	[Fact]
	[Trait("Case", "TC-PROXY-004")]
	public async Task HeaderOneOctetAtATime_IsAcceptedAfterTheLast()
	{
		(InMemoryCarrier far, InMemoryCarrier near) = Pair(Relay);
		await using InMemoryCarrier owned = far;
		Task<ISshCarrier> accept = Layer().AcceptAsync(near, Token).AsTask();
		byte[] header = ProxyHeader.Version1();

		for (int index = 0; index < header.Length - 1; index++)
		{
			await SendAsync(far, header.AsMemory(index, 1));
			await Task.Delay(TimeSpan.FromMilliseconds(1), Token);
		}

		Assert.False(accept.IsCompleted);
		await SendAsync(far, header.AsMemory(header.Length - 1));
		await using ISshCarrier carrier = await accept;

		Assert.Equal(Client, carrier.RemoteEndPoint);
	}

	// A server that was not told of a relay treats the line as what it is: not an SSH identification. Waits for audit
	// events, which the server does not record yet.
	[Fact]
	[Trait("Category", "Pending")]
	[Trait("Case", "TC-PROXY-005")]
	public async Task HeaderThatIsNotExpected_IsABadIdentification()
	{
		await using RelayedServer server = RelayedServer.Create();
		await server.StartAsync(Token);

		await using InMemoryCarrier relay = await DialAsync(server, ProxyHeader.Version1());
		await DrainAsync(relay);

		Assert.Equal(Relay, (await server.Audit.WaitForAsync(Relay, Token)).RemoteEndPoint);
		Assert.DoesNotContain(server.Audit.Events, audit => Client.Equals(audit.RemoteEndPoint));
	}

	[Fact]
	[Trait("Case", "TC-PROXY-006")]
	public Task IdentificationWithoutAHeader_IsRefused() => AssertRefusedAsync(SshProxyProtocolRefusal.NoHeader, Encoding.ASCII.GetBytes(IDENTIFICATION));

	[Fact]
	[Trait("Case", "TC-PROXY-007")]
	public async Task HeaderFromAnUntrustedSource_IsRefused()
	{
		SshProxyProtocolException refused = await AssertRefusedAsync(
			SshProxyProtocolRefusal.UntrustedSource,
			ProxyHeader.Version1(),
			peer: new IPEndPoint(IPAddress.Parse("10.0.0.2"), 40000));

		Assert.DoesNotContain(ProxyHeader.SOURCE, refused.ToString(), StringComparison.Ordinal);
	}

	[Fact]
	[Trait("Case", "TC-PROXY-008")]
	public async Task HeaderThatDoesNotArrive_IsGivenUpAfterFiveSeconds()
	{
		(InMemoryCarrier far, InMemoryCarrier near) = Pair(Relay);
		await using InMemoryCarrier owned = far;
		Task<ISshCarrier> accept = Layer().AcceptAsync(near, Token).AsTask();

		_time.Advance(TimeSpan.FromSeconds(4));
		Assert.NotSame(accept, await Task.WhenAny(accept, Task.Delay(TimeSpan.FromMilliseconds(200), Token)));
		_time.Advance(TimeSpan.FromSeconds(1));

		SshProxyProtocolException failed = await Assert.ThrowsAsync<SshProxyProtocolException>(() => accept);
		Assert.Equal(SshProxyProtocolCarrierLayer.LAYER_NAME, failed.Layer);
		Assert.Equal(SshProxyProtocolRefusal.TimedOut, failed.Reason);
	}

	[Fact]
	[Trait("Case", "TC-PROXY-009")]
	public async Task TimeLimitBelowThreeSeconds_DoesNotStartTheHost()
	{
		SshProxyProtocolOptions options = new() { HeaderTimeout = TimeSpan.FromSeconds(2) };
		options.TrustedRelays.Add(new IPNetwork(Relay.Address, 32));
		await using RelayedServer server = RelayedServer.Create(builder => builder.ConfigureTransport(
			transport => transport.AddCarrierLayer(RelayedServer.OWNER, SshProxyProtocolCarrierLayer.LAYER_NAME, _ => new SshProxyProtocolCarrierLayer(options))));

		await Assert.ThrowsAsync<OptionsValidationException>(() => server.StartAsync(Token));

		Assert.Throws<ArgumentException>(() => new SshProxyProtocolCarrierLayer(options));
	}

	[Fact]
	[Trait("Case", "TC-PROXY-010")]
	public Task Version1LineOf108OctetsWithoutAnEnd_IsRefused()
	{
		string start = "PROXY UNKNOWN ";

		return AssertRefusedAsync(SshProxyProtocolRefusal.TooLong, Encoding.ASCII.GetBytes(start + new string('a', 108 - start.Length)));
	}

	[Theory]
	[InlineData("PROXY  TCP4 203.0.113.9 10.0.0.9 51000 22\r\n")]
	[InlineData("PROXY TCP4 203.0.113.9 10.0.0.9 05100 22\r\n")]
	[InlineData("PROXY TCP4 203.0.113.9 10.0.0.9 51000 22\n")]
	[InlineData("PROXY TCP4 203.0.113.9 10.0.0.9 51000 22\r \r\n")]
	[InlineData("PROXY TCP4 203.0.113.09 10.0.0.9 51000 22\r\n")]
	[InlineData("PROXY TCP4 203.0.113 10.0.0.9 51000 22\r\n")]
	[InlineData("PROXY TCP4 2001:db8::9 2001:db8::1 51000 22\r\n")]
	[InlineData("PROXY TCP6 203.0.113.9 10.0.0.9 51000 22\r\n")]
	[InlineData("PROXY TCP6 2001:db8::9%1 2001:db8::1 51000 22\r\n")]
	[InlineData("PROXY TCP6 00001:db8::9 2001:db8::1 51000 22\r\n")]
	[InlineData("PROXY TCP4 203.0.113.9 10.0.0.9 65536 22\r\n")]
	[InlineData("PROXY TCP4 203.0.113.9 10.0.0.9 51000 22 \r\n")]
	[InlineData("PROXY TCP5 203.0.113.9 10.0.0.9 51000 22\r\n")]
	[InlineData("PROXY UNKNOWNX\r\n")]
	[Trait("Case", "TC-PROXY-011")]
	public Task Version1WithBadSyntax_IsRefused(string header) =>
		AssertRefusedAsync(SshProxyProtocolRefusal.Malformed, Encoding.ASCII.GetBytes(header + IDENTIFICATION), complete: true);

	[Fact]
	[Trait("Case", "TC-PROXY-012")]
	public Task Version1Unknown_KeepsTheAddressOfTheConnection() => AssertRealPeerAsync(ProxyHeader.Version1("PROXY UNKNOWN ffff::1 something else"));

	[Fact]
	[Trait("Case", "TC-PROXY-013")]
	public Task LocalCommand_KeepsTheAddressOfTheConnection() =>
		AssertRealPeerAsync(ProxyHeader.Version2(ProxyHeader.LOCAL, ProxyHeader.TCP4, ProxyHeader.Addresses()));

	[Fact]
	[Trait("Case", "TC-PROXY-014")]
	public Task UnknownCommand_IsRefused() =>
		AssertRefusedAsync(SshProxyProtocolRefusal.UnknownCommand, ProxyHeader.Version2(0x22, ProxyHeader.TCP4, ProxyHeader.Addresses()));

	[Theory]
	[InlineData(0x41)]
	[InlineData(0x13)]
	[Trait("Case", "TC-PROXY-015")]
	public Task UnassignedFamilyOrProtocol_IsRefused(byte family) =>
		AssertRefusedAsync(SshProxyProtocolRefusal.UnknownFamilyOrProtocol, ProxyHeader.Version2(ProxyHeader.PROXY, family, ProxyHeader.Addresses()));

	[Theory]
	[InlineData(6)]
	[InlineData(22)]
	[Trait("Case", "TC-PROXY-016")]
	public Task HeaderThatEndsEarly_IsRefused(int length) =>
		AssertRefusedAsync(SshProxyProtocolRefusal.Incomplete, ProxyHeader.Version2(ProxyHeader.PROXY, ProxyHeader.TCP4, ProxyHeader.Addresses())[..length], complete: true);

	[Fact]
	[Trait("Case", "TC-PROXY-017")]
	public async Task UnknownTlvs_AreSkippedByTheStatedLength()
	{
		byte[] body = [.. ProxyHeader.Addresses(), .. ProxyHeader.Tlv(ProxyHeader.APPLICATION_TYPE, 1, 2, 3), .. ProxyHeader.Tlv(ProxyHeader.NOOP_TYPE, 0, 0)];

		await using ISshCarrier carrier = await AcceptAsync(ProxyHeader.Version2(ProxyHeader.PROXY, ProxyHeader.TCP4, body));

		Assert.Equal(Client, carrier.RemoteEndPoint);
	}

	[Fact]
	[Trait("Case", "TC-PROXY-018")]
	public Task WrongChecksum_IsRefused() => AssertRefusedAsync(SshProxyProtocolRefusal.ChecksumMismatch, ProxyHeader.WithWrongChecksum());

	// Only the fixed part is sent and the stream stays open, so the refusal cannot wait for the rest.
	[Fact]
	[Trait("Case", "TC-PROXY-019")]
	public Task StatedLengthAboveTheLimit_IsRefusedAtOnce() => AssertRefusedAsync(SshProxyProtocolRefusal.TooLong, ProxyHeader.Fixed(ProxyHeader.PROXY, ProxyHeader.TCP4, 4097));

	[Fact]
	[Trait("Case", "TC-PROXY-020")]
	public Task WrongSignature_IsRefused()
	{
		byte[] header = ProxyHeader.Version2(ProxyHeader.PROXY, ProxyHeader.TCP4, ProxyHeader.Addresses());
		header[4] = 1;

		return AssertRefusedAsync(SshProxyProtocolRefusal.NoHeader, header, complete: true);
	}

	[Fact]
	[Trait("Case", "TC-PROXY-001")]
	public async Task Version1Tcp6_GivesTheAddressesOfTheLine()
	{
		await using ISshCarrier carrier = await AcceptAsync(ProxyHeader.Version1($"PROXY TCP6 2001:DB8::9 2001:db8:0:0:0:0:0:1 {ProxyHeader.SOURCE_PORT} 22"));

		Assert.Equal(new IPEndPoint(IPAddress.Parse("2001:db8::9"), ProxyHeader.SOURCE_PORT), carrier.RemoteEndPoint);
		Assert.Equal(new IPEndPoint(IPAddress.Parse("2001:db8::1"), 22), carrier.LocalEndPoint);
	}

	// A socket that takes both families gives an IPv4 relay as an IPv6 address.
	[Fact]
	[Trait("Case", "TC-PROXY-002")]
	public async Task RelayInItsIPv6Form_IsTheSameRelay()
	{
		(InMemoryCarrier far, InMemoryCarrier near) = Pair(new IPEndPoint(Relay.Address.MapToIPv6(), Relay.Port));
		await using InMemoryCarrier owned = far;
		Task<ISshCarrier> accept = Layer().AcceptAsync(near, Token).AsTask();
		await SendAsync(far, ProxyHeader.Version1());
		await using ISshCarrier carrier = await accept;

		Assert.Equal(Client, carrier.RemoteEndPoint);
	}

	[Fact]
	[Trait("Case", "TC-PROXY-007")]
	public void NoTrustedRelay_IsRefusedAsALayer() =>
		Assert.Throws<ArgumentException>(() => new SshProxyProtocolCarrierLayer(new SshProxyProtocolOptions()));

	[Theory]
	[InlineData("0.0.0.0/0")]
	[InlineData("::/0")]
	[Trait("Case", "TC-PROXY-007")]
	public void RelayNetworkOfEveryAddress_IsRefusedAsALayer(string network)
	{
		SshProxyProtocolOptions options = new();
		options.TrustedRelays.Add(IPNetwork.Parse(network));

		Assert.Throws<ArgumentException>(() => new SshProxyProtocolCarrierLayer(options));
	}

	[Theory]
	[InlineData(0x00, 0)]
	[InlineData(0x31, 216)]
	[InlineData(0x12, 12)]
	[Trait("Case", "TC-PROXY-015")]
	public Task FamilyThatIsNotRead_KeepsTheAddressOfTheConnection(byte family, int length) =>
		AssertRealPeerAsync(ProxyHeader.Version2(ProxyHeader.PROXY, family, new byte[length]));

	[Theory]
	[InlineData(new byte[] { 0xe0, 0x00, 0x09, 0x01 })]
	[InlineData(new byte[] { 0x04, 0x00 })]
	[Trait("Case", "TC-PROXY-017")]
	public Task TlvThatOverrunsTheHeader_IsRefused(byte[] rest) =>
		AssertRefusedAsync(SshProxyProtocolRefusal.Malformed, ProxyHeader.Version2(ProxyHeader.PROXY, ProxyHeader.TCP4, [.. ProxyHeader.Addresses(), .. rest]));

	[Fact]
	[Trait("Case", "TC-PROXY-016")]
	public Task StatedLengthTooShortForTheAddresses_IsRefused() =>
		AssertRefusedAsync(SshProxyProtocolRefusal.Malformed, ProxyHeader.Version2(ProxyHeader.PROXY, ProxyHeader.TCP4, new byte[8]));

	[Fact]
	[Trait("Case", "TC-PROXY-018")]
	public async Task CorrectChecksum_IsAccepted()
	{
		await using ISshCarrier carrier = await AcceptAsync(ProxyHeader.WithChecksum());

		Assert.Equal(Client, carrier.RemoteEndPoint);
	}

	[Fact]
	[Trait("Case", "TC-PROXY-020")]
	public Task OtherVersionUnderTheSignature_IsRefused() =>
		AssertRefusedAsync(SshProxyProtocolRefusal.Malformed, ProxyHeader.Version2(0x11, ProxyHeader.TCP4, ProxyHeader.Addresses()));

	public void Dispose() => _timeout.Dispose();

	private static (InMemoryCarrier Far, InMemoryCarrier Near) Pair(IPEndPoint peer) =>
		InMemoryCarrier.CreatePair(clientEndPoint: peer, serverEndPoint: Listener);

	private SshProxyProtocolCarrierLayer Layer()
	{
		SshProxyProtocolOptions options = new() { TimeProvider = _time };
		options.TrustedRelays.Add(new IPNetwork(Relay.Address, 32));

		return new SshProxyProtocolCarrierLayer(options);
	}

	private async Task SendAsync(InMemoryCarrier carrier, ReadOnlyMemory<byte> data)
	{
		await carrier.Stream.WriteAsync(data, Token);
		await carrier.Stream.FlushAsync(Token);
	}

	private async Task<InMemoryCarrier> DialAsync(RelayedServer server, byte[] header)
	{
		InMemoryCarrier relay = server.Connect(Relay);
		await SendAsync(relay, (byte[])[.. header, .. Encoding.ASCII.GetBytes(IDENTIFICATION)]);

		return relay;
	}

	private async Task<string> ReadLineAsync(InMemoryCarrier carrier)
	{
		StringBuilder line = new();
		byte[] octet = new byte[1];

		while (!line.ToString().EndsWith('\n') && await carrier.Stream.ReadAsync(octet, Token) > 0)
		{
			line.Append((char)octet[0]);
		}

		return line.ToString();
	}

	/// <summary>Reads until the server closes.</summary>
	private async Task DrainAsync(InMemoryCarrier carrier)
	{
		try
		{
			await carrier.Stream.CopyToAsync(Stream.Null, Token);
		}
		catch (IOException)
		{
			// A carrier the server broke is closed too.
		}
	}

	private async Task<ISshCarrier> AcceptAsync(byte[] header)
	{
		(InMemoryCarrier far, InMemoryCarrier near) = Pair(Relay);
		Task<ISshCarrier> accept = Layer().AcceptAsync(near, Token).AsTask();
		await SendAsync(far, (byte[])[.. header, .. Encoding.ASCII.GetBytes(IDENTIFICATION)]);
		ISshCarrier carrier = await accept;
		byte[] identification = new byte[IDENTIFICATION.Length];
		await carrier.Stream.ReadExactlyAsync(identification, Token);

		Assert.Equal(IDENTIFICATION, Encoding.ASCII.GetString(identification));

		return carrier;
	}

	private async Task AssertRealPeerAsync(byte[] header)
	{
		await using ISshCarrier carrier = await AcceptAsync(header);

		Assert.Equal(Relay, carrier.RemoteEndPoint);
	}

	// The clock stands still, so a refusal comes from what was sent and not from the time limit.
	private async Task<SshProxyProtocolException> AssertRefusedAsync(
		SshProxyProtocolRefusal reason,
		byte[] sent,
		bool complete = false,
		IPEndPoint? peer = null)
	{
		(InMemoryCarrier far, InMemoryCarrier near) = Pair(peer ?? Relay);
		await using InMemoryCarrier owned = far;

		// Sent first: a peer that is no relay is closed before anything of it is read.
		await SendAsync(far, sent);

		if (complete)
		{
			await far.CompleteWritesAsync(Token);
		}

		Task<ISshCarrier> accept = Layer().AcceptAsync(near, Token).AsTask();

		SshProxyProtocolException refused = await Assert.ThrowsAsync<SshProxyProtocolException>(() => accept);

		Assert.Equal(SshProxyProtocolCarrierLayer.LAYER_NAME, refused.Layer);
		Assert.Equal(reason, refused.Reason);
		Assert.Equal(0, await far.Stream.ReadAsync(new byte[1], Token));

		return refused;
	}
}
