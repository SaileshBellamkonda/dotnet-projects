// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Diagnostics.CodeAnalysis;
using System.Net;
using System.Text;

using GoldBull.Ssh.Carriers.CallHome.Doubles;

namespace GoldBull.Ssh.Carriers.CallHome;

/// <summary>
/// The listening side of call home: who is accepted, what a caller is given and how callers are limited. The calling
/// side is in the other part of the class.
/// </summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
[SuppressMessage("Reliability", "CA2000:Dispose objects before losing scope", Justification = "The listener, the servers and the test's end close what is made.")]
[Trait("Category", "Pending")]
public sealed partial class CallHomeTests : IDisposable
{
	private static readonly IPAddress Home = IPAddress.Parse("192.0.2.10");
	private static readonly IPAddress Elsewhere = IPAddress.Parse("192.0.2.20");

	private readonly CancellationTokenSource _timeout = CancellationTokenSource.CreateLinkedTokenSource(TestContext.Current.CancellationToken);
	private readonly ManualTimeProvider _time = new();

	public CallHomeTests() => _timeout.CancelAfter(TimeSpan.FromSeconds(30));

	private CancellationToken Token => _timeout.Token;

	[Fact]
	[Trait("Case", "TC-CALLHOME-001")]
	public async Task CallingServer_GetsTheClientRoleAndASession()
	{
		await using PeerSshServer server = new();
		server.ChannelHandlers.Add(new SessionHandler());
		InMemoryCarrierConnector network = new();
		await using CallHomeHost host = await StartHostAsync(Registration.Of(server, "device-1"));
		await using SshCallHomeCaller caller = new(CallerOptions(), async (carrier, token) => await server.AcceptAsync(carrier, token), network);
		await caller.StartAsync(Token);
		host.Source.Feed(await network.AcceptAsync(Token));

		SshCallHomeConnection accepted = await host.Listener.AcceptAsync(Token);

		await using ISshChannel session = await accepted.Connection.OpenChannelAsync("session", cancellationToken: Token);
		Assert.Equal("session", session.ChannelType);
	}

	[Fact]
	[Trait("Case", "TC-CALLHOME-002")]
	public async Task RolesOfTheProtocol_DoNotChange()
	{
		await using PeerSshServer server = new();
		PinnedKey verifier = new(server.HostKey, "device-1");
		await using CallHomeHost host = await StartHostAsync(Registration.Of("device-1", server.AcceptedPassword, verifier));
		Task<SshConnection> serving = server.AcceptAsync(host.Source.Dial(Home), Token);

		SshCallHomeConnection accepted = await host.Listener.AcceptAsync(Token);

		Assert.False(accepted.Connection.IsServer);
		Assert.True((await serving).IsServer);
		Assert.Contains(verifier.Asked, context => context.HostKey.Blob.Span.SequenceEqual(server.HostKey.Blob.Span));
	}

	[Fact]
	[Trait("Case", "TC-CALLHOME-003")]
	public async Task PinnedKey_IsAccepted()
	{
		await using PeerSshServer server = new();
		SshConnectionIdentity registered = Registration.Of(server, "device-1");
		await using CallHomeHost host = await StartHostAsync(registered);

		SshCallHomeConnection accepted = await CallAsync(host, server, Home);

		Assert.Same(registered, accepted.Server);
		Assert.Single(server.Passwords);
	}

	// The check of a chain is the verifier's; the listener has to ask it with the registered name.
	[Fact]
	[Trait("Case", "TC-CALLHOME-004")]
	public async Task VerifierOfAnIssuer_IsAskedWithTheRegisteredName()
	{
		await using PeerSshServer server = new();
		PinnedKey issuer = new(server.HostKey, "device-7.example");
		await using CallHomeHost host = await StartHostAsync(Registration.Of("device-7.example", server.AcceptedPassword, issuer));

		SshCallHomeConnection accepted = await CallAsync(host, server, Home);

		Assert.Equal("device-7.example", accepted.Server.HostName);
		Assert.All(issuer.Asked, context => Assert.Equal("device-7.example", context.HostName));
	}

	[Fact]
	[Trait("Case", "TC-CALLHOME-005")]
	public async Task UnknownCaller_IsClosedBeforeAuthentication()
	{
		await using PeerSshServer known = new();
		await using PeerSshServer stranger = new();
		await using CallHomeHost host = await StartHostAsync(Registration.Of(known, "device-1"));
		Task<SshConnection> serving = stranger.AcceptAsync(host.Source.Dial(Home), Token);

		await Assert.ThrowsAnyAsync<SshHostKeyException>(() => host.Listener.AcceptAsync(Token).AsTask());

		await Assert.ThrowsAnyAsync<Exception>(() => serving);
		Assert.Empty(stranger.Passwords);
	}

	[Fact]
	[Trait("Case", "TC-CALLHOME-006")]
	public async Task OtherKeyOfARegisteredServer_FailsAsAChangedKey()
	{
		await using PeerSshServer registered = new();
		await using PeerSshServer caller = new();
		PinnedKey record = new(registered.HostKey, "device-1", SshHostKeyDecision.Changed);
		await using CallHomeHost host = await StartHostAsync(Registration.Of("device-1", PeerSshServer.PASSWORD, record));
		Task<SshConnection> serving = caller.AcceptAsync(host.Source.Dial(Home), Token);

		await Assert.ThrowsAsync<SshHostKeyChangedException>(() => host.Listener.AcceptAsync(Token).AsTask());

		await Assert.ThrowsAnyAsync<Exception>(() => serving);
		Assert.Empty(caller.Passwords);
	}

	[Fact]
	[Trait("Case", "TC-CALLHOME-007")]
	public async Task KnownAddressWithAnUnknownKey_IsAnUnknownCaller()
	{
		await using PeerSshServer known = new();
		await using PeerSshServer stranger = new();
		await using CallHomeHost host = await StartHostAsync(Registration.Of(known, "device-1"));
		await CallAsync(host, known, Home);
		Task<SshConnection> serving = stranger.AcceptAsync(host.Source.Dial(Home), Token);

		await Assert.ThrowsAnyAsync<SshHostKeyException>(() => host.Listener.AcceptAsync(Token).AsTask());

		Assert.Empty(stranger.Passwords);
	}

	[Fact]
	[Trait("Case", "TC-CALLHOME-008")]
	public async Task SameKeyFromANewAddress_IsTheSameServer()
	{
		await using PeerSshServer server = new();
		await using CallHomeHost host = await StartHostAsync(Registration.Of(server, "device-1"));

		SshCallHomeConnection first = await CallAsync(host, server, Home);
		SshCallHomeConnection second = await CallAsync(host, server, Elsewhere);

		Assert.Same(first.Server, second.Server);
		Assert.Equal(Elsewhere, Assert.IsType<IPEndPoint>(second.RemoteEndPoint).Address);
	}

	[Fact]
	[Trait("Case", "TC-CALLHOME-009")]
	public async Task EachServer_GetsOnlyItsOwnCredential()
	{
		await using PeerSshServer first = new() { AcceptedPassword = "alpha" };
		await using PeerSshServer second = new() { AcceptedPassword = "bravo" };
		await using CallHomeHost host = await StartHostAsync(Registration.Of(first, "device-1"), Registration.Of(second, "device-2"));

		await CallAsync(host, second, Elsewhere);
		await CallAsync(host, first, Home);

		Assert.Equal(["alpha"], first.Passwords);
		Assert.Equal(["bravo"], second.Passwords);
	}

	[Fact]
	[Trait("Case", "TC-CALLHOME-011")]
	public async Task RefusedCredential_FailsWithoutTryingAnother()
	{
		await using PeerSshServer first = new() { AcceptedPassword = "changed" };
		await using PeerSshServer second = new() { AcceptedPassword = "bravo" };
		await using CallHomeHost host = await StartHostAsync(
			Registration.Of("device-1", "alpha", new PinnedKey(first.HostKey, "device-1")),
			Registration.Of(second, "device-2"));
		Task<SshConnection> serving = first.AcceptAsync(host.Source.Dial(Home), Token);

		await Assert.ThrowsAnyAsync<SshException>(() => host.Listener.AcceptAsync(Token).AsTask());

		await Assert.ThrowsAnyAsync<Exception>(() => serving);
		Assert.NotEmpty(first.Passwords);
		Assert.All(first.Passwords, password => Assert.Equal("alpha", password));
	}

	// Every caller has its own address, so that only the limit on all pending callers applies.
	[Fact]
	[Trait("Case", "TC-CALLHOME-012")]
	public async Task CallerBeyondOneHundredPending_IsClosed()
	{
		await using CallHomeHost host = await StartHostAsync();
		Task<byte[]>[] callers = [.. Enumerable.Range(1, 101).Select(index => ReadToCloseAsync(host.Source.Dial(new IPAddress([10, 0, 0, (byte)index]))))];

		await callers[100];

		Assert.All(callers[..100], caller => Assert.False(caller.IsCompleted));
	}

	[Fact]
	[Trait("Case", "TC-CALLHOME-013")]
	public async Task CallerThatSendsNothing_IsClosedAfterThirtySeconds()
	{
		await using CallHomeHost host = await StartHostAsync();
		InMemoryCarrier caller = host.Source.Dial(Home);
		await ReadLineAsync(caller);
		Task<byte[]> closed = ReadToCloseAsync(caller);

		_time.Advance(TimeSpan.FromSeconds(29));
		Assert.NotSame(closed, await Task.WhenAny(closed, Task.Delay(TimeSpan.FromMilliseconds(200), Token)));
		_time.Advance(TimeSpan.FromSeconds(1));

		await closed;
	}

	[Fact]
	[Trait("Case", "TC-CALLHOME-014")]
	public async Task GarbageCaller_IsClosedAndTheNextServed()
	{
		await using PeerSshServer server = new();
		await using CallHomeHost host = await StartHostAsync(Registration.Of(server, "device-1"));
		InMemoryCarrier garbage = host.Source.Dial(Elsewhere);
		byte[] noise = [.. Enumerable.Range(0, 512).Select(static index => (byte)((index * 37) + 11))];
		await garbage.Stream.WriteAsync(noise, Token);
		await garbage.CompleteWritesAsync(Token);

		SshCallHomeConnection accepted = await CallAsync(host, server, Home);

		Assert.Equal("device-1", accepted.Server.HostName);
		await ReadToCloseAsync(garbage);
	}

	// The clock stands still, so all connections arrive within one second.
	[Fact]
	[Trait("Case", "TC-CALLHOME-015")]
	public async Task FloodFromOneAddress_IsClosedBeforeTheKeyExchange()
	{
		await using CallHomeHost host = await StartHostAsync();

		Task<byte[]>[] callers = Flood(host, Elsewhere);
		byte[][] closed = await Task.WhenAll(callers[10..]);

		Assert.All(closed, static received => Assert.True(
			received.Length == 0 || received.AsSpan().IndexOf("\r\n"u8) == received.Length - 2,
			"Something was sent beyond the identification."));
		Assert.All(callers[..10], caller => Assert.False(caller.IsCompleted));
	}

	[Fact]
	[Trait("Case", "TC-CALLHOME-023")]
	public async Task RegisteredServer_IsServedDuringAFlood()
	{
		await using PeerSshServer server = new();
		await using CallHomeHost host = await StartHostAsync(Registration.Of(server, "device-1"));
		Flood(host, Elsewhere);

		SshCallHomeConnection accepted = await CallAsync(host, server, Home);

		Assert.Equal("device-1", accepted.Server.HostName);
	}

	public void Dispose() => _timeout.Dispose();

	private async Task<CallHomeHost> StartHostAsync(params SshConnectionIdentity[] servers)
	{
		SshCallHomeListenerOptions options = new() { TimeProvider = _time };

		foreach (SshConnectionIdentity server in servers)
		{
			options.Servers.Add(server);
		}

		CallHomeHost host = new(options);
		await host.Listener.StartAsync(Token);

		return host;
	}

	private async Task<SshCallHomeConnection> CallAsync(CallHomeHost host, PeerSshServer server, IPAddress from)
	{
		Task<SshConnection> serving = server.AcceptAsync(host.Source.Dial(from), Token);
		SshCallHomeConnection accepted = await host.Listener.AcceptAsync(Token);
		await serving;

		return accepted;
	}

	private Task<byte[]>[] Flood(CallHomeHost host, IPAddress from) =>
		[.. Enumerable.Range(0, 1000).Select(_ => ReadToCloseAsync(host.Source.Dial(from)))];

	private async Task<byte[]> ReadToCloseAsync(InMemoryCarrier carrier)
	{
		using MemoryStream received = new();

		try
		{
			await carrier.Stream.CopyToAsync(received, Token);
		}
		catch (IOException)
		{
			// A carrier the listener broke is closed too.
		}

		return received.ToArray();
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

	private sealed class SessionHandler : ISshChannelHandler
	{
		public string ChannelType => "session";

		public async ValueTask HandleAsync(ISshChannelOpenRequest request, CancellationToken cancellationToken = default) =>
			await request.AcceptAsync(cancellationToken: cancellationToken);
	}
}
