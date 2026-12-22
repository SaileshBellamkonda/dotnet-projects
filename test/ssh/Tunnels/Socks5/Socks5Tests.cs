// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Diagnostics.CodeAnalysis;
using System.Net;
using System.Net.Sockets;
using System.Text;

using GoldBull.Ssh.Tunnels.Socks5.Doubles;

namespace GoldBull.Ssh.Tunnels.Socks5;

/// <summary>
/// The local SOCKS5 endpoint of dynamic forwarding. The client side of SOCKS5 is tested with the proxy carrier.
/// </summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
[Trait("Category", "Pending")]
public sealed class Socks5Tests : IDisposable
{
	private const byte NO_METHOD = 0xff;
	private const byte PASSWORD_METHOD = 2;

	private static readonly IPAddress Destination = IPAddress.Parse("192.0.2.10");

	private readonly CancellationTokenSource _timeout = CancellationTokenSource.CreateLinkedTokenSource(TestContext.Current.CancellationToken);

	public Socks5Tests() => _timeout.CancelAfter(TimeSpan.FromSeconds(30));

	private CancellationToken Token => _timeout.Token;

	[Fact]
	[Trait("Case", "TC-SOCKS-001")]
	public async Task ConnectByIpv4_CarriesData()
	{
		await using SocksEndpoint endpoint = await SocksEndpoint.StartAsync(Token);

		await AssertServedAsync(endpoint, SocksDialogue.ConnectTo(Destination));

		Assert.Equal(new SshForwardingEndpoint("192.0.2.10", 80), Assert.Single(endpoint.Channels.Targets));
	}

	[Fact]
	[Trait("Case", "TC-SOCKS-002")]
	public async Task ConnectByName_PassesTheNameUnresolved()
	{
		await using SocksEndpoint endpoint = await SocksEndpoint.StartAsync(Token);

		await AssertServedAsync(endpoint, SocksDialogue.ConnectToName("db.example.com"));

		Assert.Equal(new SshForwardingEndpoint("db.example.com", 80), Assert.Single(endpoint.Channels.Targets));
	}

	[Fact]
	[Trait("Case", "TC-SOCKS-003")]
	public async Task ConnectByIpv6_PassesTheAddress()
	{
		await using SocksEndpoint endpoint = await SocksEndpoint.StartAsync(Token);

		await AssertServedAsync(endpoint, SocksDialogue.ConnectTo(IPAddress.Parse("2001:db8::1")));

		Assert.Equal(new SshForwardingEndpoint("2001:db8::1", 80), Assert.Single(endpoint.Channels.Targets));
	}

	[Fact]
	[Trait("Case", "TC-SOCKS-004")]
	public async Task NameOf255Octets_IsPassedOnWhole()
	{
		string name = new('a', 255);
		await using SocksEndpoint endpoint = await SocksEndpoint.StartAsync(Token);

		await AssertServedAsync(endpoint, SocksDialogue.ConnectToName(name));

		Assert.Equal(name, Assert.Single(endpoint.Channels.Targets).Address);
	}

	[Fact]
	[Trait("Case", "TC-SOCKS-005")]
	public Task Bind_GetsReply7() => AssertRefusedAsync(SocksDialogue.Request(2, SocksDialogue.IPV4, Destination.GetAddressBytes()), 7);

	[Fact]
	[Trait("Case", "TC-SOCKS-006")]
	public Task UdpAssociate_GetsReply7() => AssertRefusedAsync(SocksDialogue.Request(3, SocksDialogue.IPV4, Destination.GetAddressBytes()), 7);

	[Fact]
	[Trait("Case", "TC-SOCKS-007")]
	public Task UnknownCommand_GetsReply7() => AssertRefusedAsync(SocksDialogue.Request(9, SocksDialogue.IPV4, Destination.GetAddressBytes()), 7);

	[Fact]
	[Trait("Case", "TC-SOCKS-008")]
	public Task UnknownAddressType_GetsReply8() => AssertRefusedAsync(SocksDialogue.Request(SocksDialogue.CONNECT, 2, Destination.GetAddressBytes()), 8);

	[Fact]
	[Trait("Case", "TC-SOCKS-009")]
	public Task WrongVersion_ClosesWithoutAnswer() => AssertClosedSilentlyAsync([4, 1, 0]);

	[Fact]
	[Trait("Case", "TC-SOCKS-010")]
	public Task NoMethods_ClosesWithoutAnswer() => AssertClosedSilentlyAsync([5, 0]);

	[Fact]
	[Trait("Case", "TC-SOCKS-011")]
	public async Task ReservedOctetSet_ClosesWithoutReply()
	{
		await using SocksEndpoint endpoint = await SocksEndpoint.StartAsync(Token);
		using SocksDialogue client = await endpoint.DialAsync(Token);
		Assert.Equal(0, await client.OfferAsync([0], Token));

		await client.SendAsync([5, SocksDialogue.CONNECT, 1, SocksDialogue.IPV4, 192, 0, 2, 10, 0, 80], Token);

		await client.AssertClosedWithoutDataAsync(Token);
		Assert.Empty(endpoint.Channels.Targets);
	}

	[Theory]
	[InlineData("")]
	[InlineData("db\0.example.com")]
	[Trait("Case", "TC-SOCKS-012")]
	public async Task EmptyOrUnprintableName_GetsReply1(string name)
	{
		await using SocksEndpoint endpoint = await SocksEndpoint.StartAsync(Token);
		using SocksDialogue client = await endpoint.DialAsync(Token);
		Assert.Equal(0, await client.OfferAsync([0], Token));

		Assert.Equal(1, await client.RequestAsync(SocksDialogue.ConnectToName(name), Token));
		Assert.Empty(endpoint.Channels.Targets);
	}

	[Fact]
	[Trait("Case", "TC-SOCKS-013")]
	public Task PrivateMethodThatIsNotRegistered_IsNotAccepted() => AssertNoAcceptableMethodAsync([0x80]);

	[Fact]
	[Trait("Case", "TC-SOCKS-014")]
	public Task GssApi_IsNotOffered() => AssertNoAcceptableMethodAsync([1]);

	[Fact]
	[Trait("Case", "TC-SOCKS-015")]
	public async Task ProhibitedDestination_GetsReply2AndTheConnectionIsClosed()
	{
		await using SocksEndpoint endpoint = await SocksEndpoint.StartAsync(Token);
		endpoint.Channels.Refusal = SshChannelOpenFailureReason.AdministrativelyProhibited;
		using SocksDialogue client = await endpoint.DialAsync(Token);
		Assert.Equal(0, await client.OfferAsync([0], Token));

		Assert.Equal(2, await client.RequestAsync(SocksDialogue.ConnectTo(Destination), Token));

		using CancellationTokenSource limit = CancellationTokenSource.CreateLinkedTokenSource(Token);
		limit.CancelAfter(TimeSpan.FromSeconds(10));
		await client.AssertClosedWithoutDataAsync(limit.Token);
	}

	[Fact]
	[Trait("Case", "TC-SOCKS-016")]
	public async Task UnreachableDestination_GetsReply5()
	{
		await using SocksEndpoint endpoint = await SocksEndpoint.StartAsync(Token);
		endpoint.Channels.Refusal = SshChannelOpenFailureReason.ConnectFailed;
		using SocksDialogue client = await endpoint.DialAsync(Token);
		Assert.Equal(0, await client.OfferAsync([0], Token));

		Assert.Equal(5, await client.RequestAsync(SocksDialogue.ConnectTo(Destination), Token));
	}

	[Fact]
	[Trait("Case", "TC-SOCKS-017")]
	public async Task RightPassword_IsAcceptedAndTheRequestServed()
	{
		await using SocksEndpoint endpoint = await SocksEndpoint.StartAsync(Token, WithPassword());
		using SocksDialogue client = await endpoint.DialAsync(Token);

		Assert.Equal(PASSWORD_METHOD, await client.OfferAsync([PASSWORD_METHOD], Token));
		Assert.Equal(0, await client.PasswordAsync("alice", "s3cret", Token));
		Assert.Equal(0, await client.RequestAsync(SocksDialogue.ConnectTo(Destination), Token));
		await client.AssertEchoAsync(Token);
	}

	[Fact]
	[Trait("Case", "TC-SOCKS-018")]
	public async Task WrongPassword_IsRefusedAndTheConnectionClosed()
	{
		await using SocksEndpoint endpoint = await SocksEndpoint.StartAsync(Token, WithPassword());
		using SocksDialogue client = await endpoint.DialAsync(Token);
		Assert.Equal(PASSWORD_METHOD, await client.OfferAsync([PASSWORD_METHOD], Token));

		Assert.NotEqual(0, await client.PasswordAsync("alice", "guess", Token));
		await client.AssertClosedWithoutDataAsync(Token);
		Assert.Empty(endpoint.Channels.Targets);
	}

	[Fact]
	[Trait("Case", "TC-SOCKS-019")]
	public async Task NoAuthenticationOffered_IsNotAcceptedWhereAPasswordIsRequired()
	{
		await using SocksEndpoint endpoint = await SocksEndpoint.StartAsync(Token, WithPassword());
		using SocksDialogue client = await endpoint.DialAsync(Token);

		Assert.Equal(NO_METHOD, await client.OfferAsync([0], Token));

		await client.SendAsync(SocksDialogue.ConnectTo(Destination), Token);
		await client.AssertClosedWithoutDataAsync(Token);
		Assert.Empty(endpoint.Channels.Targets);
	}

	[Fact]
	[Trait("Case", "TC-SOCKS-020")]
	public async Task WildcardBindingWithoutAuthentication_DoesNotStart()
	{
		int port = FreePort();
		await using SocksEndpoint endpoint = new();
		ISshConnection connection = await endpoint.ConnectAsync(Token);
		SshSocks5ForwardingOptions options = new() { Binding = new SshForwardingEndpoint("0.0.0.0", port) };

		await Assert.ThrowsAsync<ArgumentException>(() => connection.ForwardDynamicSocks5Async(options, Token).AsTask());

		using TcpClient client = new(AddressFamily.InterNetwork);
		await Assert.ThrowsAsync<SocketException>(() => client.ConnectAsync(IPAddress.Loopback, port, Token).AsTask());
	}

	// The second connection is answered after the first was accepted, so the clock moves only once both wait.
	[Fact]
	[Trait("Case", "TC-SOCKS-021")]
	public async Task HandshakeThatNeverFinishes_IsClosedAfterThirtySeconds()
	{
		ManualTimeProvider time = new();
		await using SocksEndpoint endpoint = await SocksEndpoint.StartAsync(Token, new SshSocks5ForwardingOptions { TimeProvider = time });
		using SocksDialogue slow = await endpoint.DialAsync(Token);
		await slow.SendAsync([5, 2, 0], Token);
		using SocksDialogue other = await endpoint.DialAsync(Token);
		Assert.Equal(0, await other.OfferAsync([0], Token));
		Task<int> closed = slow.ReadToCloseAsync(Token);

		time.Advance(TimeSpan.FromSeconds(29));
		Assert.NotSame(closed, await Task.WhenAny(closed, Task.Delay(TimeSpan.FromMilliseconds(200), Token)));
		time.Advance(TimeSpan.FromSeconds(1));

		Assert.Equal(0, await closed);
	}

	[Fact]
	[Trait("Case", "TC-SOCKS-022")]
	public async Task TruncatedMessages_ReleaseTheConnection()
	{
		await using SocksEndpoint open = await SocksEndpoint.StartAsync(Token);
		await using SocksEndpoint closed = await SocksEndpoint.StartAsync(Token, WithPassword());

		foreach (byte[] start in new byte[][] { [5], [5, 2, 0] })
		{
			using SocksDialogue client = await open.DialAsync(Token);
			await client.SendAsync(start, Token);
			client.EndWrites();
			await client.ReadToCloseAsync(Token);
		}

		using (SocksDialogue client = await open.DialAsync(Token))
		{
			Assert.Equal(0, await client.OfferAsync([0], Token));
			await client.SendAsync([5, SocksDialogue.CONNECT, 0, SocksDialogue.IPV4, 192, 0], Token);
			client.EndWrites();
			await client.ReadToCloseAsync(Token);
		}

		using (SocksDialogue client = await closed.DialAsync(Token))
		{
			Assert.Equal(PASSWORD_METHOD, await client.OfferAsync([PASSWORD_METHOD], Token));
			await client.SendAsync([1, 5, (byte)'a', (byte)'l'], Token);
			client.EndWrites();
			await client.ReadToCloseAsync(Token);
		}

		Assert.Empty(open.Channels.Targets);
		Assert.Empty(closed.Channels.Targets);
		await AssertServedAsync(open, SocksDialogue.ConnectTo(Destination));
	}

	[Fact]
	[Trait("Case", "TC-SOCKS-023")]
	public async Task OneOctetAtATime_GivesTheSameResult()
	{
		await using SocksEndpoint endpoint = await SocksEndpoint.StartAsync(Token, WithPassword());
		using SocksDialogue client = await endpoint.DialAsync(Token);
		client.Fragmented = true;

		Assert.Equal(PASSWORD_METHOD, await client.OfferAsync([PASSWORD_METHOD], Token));
		Assert.Equal(0, await client.PasswordAsync("alice", "s3cret", Token));
		Assert.Equal(0, await client.RequestAsync(SocksDialogue.ConnectToName("db.example.com"), Token));
		await client.AssertEchoAsync(Token);
		Assert.Equal("db.example.com", Assert.Single(endpoint.Channels.Targets).Address);
	}

	[Fact]
	[Trait("Case", "TC-SOCKS-028")]
	public async Task ConsumerMethod_RunsBeforeTheRequestIsServed()
	{
		TokenAuthenticator authenticator = new();
		SshSocks5ForwardingOptions options = new();
		options.Authenticators.Add(authenticator);
		await using SocksEndpoint endpoint = await SocksEndpoint.StartAsync(Token, options);
		using SocksDialogue client = await endpoint.DialAsync(Token);

		Assert.Equal(authenticator.Method, await client.OfferAsync([authenticator.Method], Token));
		await client.SendAsync(Encoding.ASCII.GetBytes("open"), Token);
		Assert.Equal([0], await client.ReadAsync(1, Token));
		Assert.Equal(0, await client.RequestAsync(SocksDialogue.ConnectTo(Destination), Token));
		await client.AssertEchoAsync(Token);
		Assert.Equal(1, authenticator.Runs);
	}

	public void Dispose() => _timeout.Dispose();

	private static SshSocks5ForwardingOptions WithPassword()
	{
		SshSocks5ForwardingOptions options = new();
		options.Authenticators.Add(new SshSocks5PasswordAuthenticator(
			static (user, password, _) => ValueTask.FromResult(user == "alice" && password.Span.SequenceEqual("s3cret"))));

		return options;
	}

	private static int FreePort()
	{
		using TcpListener listener = new(IPAddress.Loopback, 0);
		listener.Start();

		return ((IPEndPoint)listener.LocalEndpoint).Port;
	}

	private async Task AssertServedAsync(SocksEndpoint endpoint, byte[] request)
	{
		using SocksDialogue client = await endpoint.DialAsync(Token);

		Assert.Equal(0, await client.OfferAsync([0], Token));
		Assert.Equal(0, await client.RequestAsync(request, Token));
		await client.AssertEchoAsync(Token);
	}

	private async Task AssertRefusedAsync(byte[] request, byte reply)
	{
		await using SocksEndpoint endpoint = await SocksEndpoint.StartAsync(Token);
		using SocksDialogue client = await endpoint.DialAsync(Token);
		Assert.Equal(0, await client.OfferAsync([0], Token));

		Assert.Equal(reply, await client.RequestAsync(request, Token));
		await client.ReadToCloseAsync(Token);
		Assert.Empty(endpoint.Channels.Targets);
	}

	private async Task AssertClosedSilentlyAsync(byte[] greeting)
	{
		await using SocksEndpoint endpoint = await SocksEndpoint.StartAsync(Token);
		using SocksDialogue client = await endpoint.DialAsync(Token);

		await client.SendAsync(greeting, Token);

		await client.AssertClosedWithoutDataAsync(Token);
	}

	private async Task AssertNoAcceptableMethodAsync(byte[] methods)
	{
		await using SocksEndpoint endpoint = await SocksEndpoint.StartAsync(Token);
		using SocksDialogue client = await endpoint.DialAsync(Token);

		Assert.Equal(NO_METHOD, await client.OfferAsync(methods, Token));
	}

	/// <summary>A method of a consumer's own: the client sends a word and gets one status octet.</summary>
	private sealed class TokenAuthenticator : ISshSocks5Authenticator
	{
		private int _runs;

		public byte Method => 0x80;

		public int Runs => Volatile.Read(ref _runs);

		public async ValueTask<bool> AuthenticateAsync(Stream stream, CancellationToken cancellationToken = default)
		{
			byte[] word = new byte[4];
			await stream.ReadExactlyAsync(word, cancellationToken);
			bool accepted = word.AsSpan().SequenceEqual("open"u8);
			await stream.WriteAsync(new byte[] { accepted ? (byte)0 : (byte)1 }, cancellationToken);
			Interlocked.Increment(ref _runs);

			return accepted;
		}
	}
}
