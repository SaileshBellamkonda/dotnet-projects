// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

// Specification: RFC 1928 sections 3 to 6; RFC 1929 section 2.

using System.Diagnostics.CodeAnalysis;
using System.Net;
using System.Net.Sockets;

using GoldBull.Ssh.Tunnels.Socks5.Doubles;

namespace GoldBull.Ssh.Tunnels.Socks5;

/// <summary>What the endpoint does with a local client that is not to be trusted, and what it says about it.</summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class Socks5AbuseTests : IDisposable
{
	private const byte NO_METHOD = 0xff;
	private const byte PASSWORD_METHOD = 2;

	private static readonly IPAddress Destination = IPAddress.Parse("192.0.2.10");

	private readonly CancellationTokenSource _timeout = CancellationTokenSource.CreateLinkedTokenSource(TestContext.Current.CancellationToken);

	public Socks5AbuseTests() => _timeout.CancelAfter(TimeSpan.FromSeconds(30));

	private CancellationToken Token => _timeout.Token;

	[Fact]
	[Trait("Case", "TC-SOCKS-021")]
	public async Task ClientBeyondTheWaitingLimit_IsClosedAtOnce()
	{
		await using SocksEndpoint endpoint = await SocksEndpoint.StartAsync(Token, new SshSocks5ForwardingOptions { MaximumPendingClients = 1 });
		using SocksDialogue first = await endpoint.DialAsync(Token);
		Assert.Equal(0, await first.OfferAsync([0], Token));

		using (SocksDialogue second = await endpoint.DialAsync(Token))
		{
			await second.AssertClosedWithoutDataAsync(Token);
		}

		// The one that is served leaves the room to the next.
		Assert.Equal(0, await first.RequestAsync(SocksDialogue.ConnectTo(Destination), Token));
		using SocksDialogue third = await endpoint.DialAsync(Token);
		Assert.Equal(0, await third.OfferAsync([0], Token));
	}

	[Fact]
	[Trait("Case", "TC-SOCKS-013")]
	public async Task LargestGreetingWithNothingAcceptable_IsAnsweredAndClosed()
	{
		await using SocksEndpoint endpoint = await SocksEndpoint.StartAsync(Token);
		using SocksDialogue client = await endpoint.DialAsync(Token);
		byte[] methods = [.. Enumerable.Range(1, 255).Select(static number => (byte)number)];

		Assert.Equal(NO_METHOD, await client.OfferAsync(methods, Token));
		await client.ReadToCloseAsync(Token);

		Assert.Empty(endpoint.Channels.Targets);
	}

	// The request in the place of the password, and the method without authentication offered beside it.
	[Fact]
	[Trait("Case", "TC-SOCKS-019")]
	public async Task RequestInThePlaceOfThePassword_IsNotServed()
	{
		List<string> asked = [];
		await using SocksEndpoint endpoint = await SocksEndpoint.StartAsync(Token, WithPassword(asked));
		using SocksDialogue client = await endpoint.DialAsync(Token);
		Assert.Equal(PASSWORD_METHOD, await client.OfferAsync([0, PASSWORD_METHOD], Token));

		await client.SendAsync(SocksDialogue.ConnectTo(Destination), Token);

		await client.AssertClosedWithoutDataAsync(Token);
		Assert.Empty(endpoint.Channels.Targets);
		Assert.Empty(asked);
	}

	[Theory]
	[InlineData("", "s3cret")]
	[InlineData("alice", "")]
	[Trait("Case", "TC-SOCKS-018")]
	public async Task EmptyNameOrPassword_IsRefusedWithoutAskingTheCheck(string user, string password)
	{
		List<string> asked = [];
		await using SocksEndpoint endpoint = await SocksEndpoint.StartAsync(Token, WithPassword(asked));
		using SocksDialogue client = await endpoint.DialAsync(Token);
		Assert.Equal(PASSWORD_METHOD, await client.OfferAsync([PASSWORD_METHOD], Token));

		Assert.NotEqual(0, await client.PasswordAsync(user, password, Token));

		Assert.Empty(asked);
	}

	[Theory]
	[InlineData("")]
	[InlineData("::")]
	[InlineData("example.com")]
	[InlineData("192.0.2.1")]
	[Trait("Case", "TC-SOCKS-020")]
	public async Task BindingThatOtherHostsCanReach_NeedsAnAuthenticator(string address)
	{
		await using SocksEndpoint endpoint = new();
		ISshConnection connection = await endpoint.ConnectAsync(Token);
		SshSocks5ForwardingOptions options = new() { Binding = new SshForwardingEndpoint(address, 0) };

		await Assert.ThrowsAsync<ArgumentException>(() => connection.ForwardDynamicSocks5Async(options, Token).AsTask());
	}

	[Theory]
	[InlineData((byte)0)]
	[InlineData((byte)1)]
	[InlineData((byte)0x7f)]
	[InlineData(NO_METHOD)]
	[Trait("Case", "TC-SOCKS-028")]
	public async Task MethodNumberThatIsNotOfAConsumer_IsRefused(byte method)
	{
		await using SocksEndpoint endpoint = new();
		ISshConnection connection = await endpoint.ConnectAsync(Token);
		SshSocks5ForwardingOptions options = new();
		options.Authenticators.Add(new Numbered(method));

		await Assert.ThrowsAsync<ArgumentException>(() => connection.ForwardDynamicSocks5Async(options, Token).AsTask());
	}

	[Fact]
	[Trait("Case", "TC-SOCKS-012")]
	public async Task PortZero_GetsReply1()
	{
		await using SocksEndpoint endpoint = await SocksEndpoint.StartAsync(Token);
		using SocksDialogue client = await endpoint.DialAsync(Token);
		Assert.Equal(0, await client.OfferAsync([0], Token));

		Assert.Equal(1, await client.RequestAsync([5, SocksDialogue.CONNECT, 0, SocksDialogue.IPV4, 192, 0, 2, 10, 0, 0], Token));

		Assert.Empty(endpoint.Channels.Targets);
	}

	// The default leaves room for the application's own channels, whatever the clients of the endpoint hold open.
	[Fact]
	[Trait("Case", "TC-CONN-019")]
	public async Task RequestBeyondTheForwardingLimit_IsAnsweredWithAGeneralFailure()
	{
		await using SocksEndpoint endpoint = new();
		ISshConnection connection = await endpoint.ConnectAsync(Token);
		await using SshSocks5Forwarding forwarding = await connection.ForwardDynamicSocks5Async(cancellationToken: Token);
		List<SocksDialogue> open = [];

		try
		{
			for (int index = 0; index < 64; index++)
			{
				open.Add(await DialAsync(forwarding.Binding.Port));
				Assert.Equal(0, await open[^1].OfferAsync([0], Token));
				Assert.Equal(0, await open[^1].RequestAsync(SocksDialogue.ConnectTo(Destination), Token));
			}

			using SocksDialogue over = await DialAsync(forwarding.Binding.Port);
			Assert.Equal(0, await over.OfferAsync([0], Token));

			Assert.Equal(1, await over.RequestAsync(SocksDialogue.ConnectTo(Destination), Token));
		}
		finally
		{
			open.ForEach(static client => client.Dispose());
		}
	}

	[Fact]
	[Trait("Case", "TC-FWD-032")]
	public async Task DisposedEndpoint_ClosesWaitingClientsAndKeepsForwardedOnes()
	{
		await using SocksEndpoint endpoint = new();
		ISshConnection connection = await endpoint.ConnectAsync(Token);
		SshSocks5Forwarding forwarding = await connection.ForwardDynamicSocks5Async(cancellationToken: Token);
		using SocksDialogue forwarded = await DialAsync(forwarding.Binding.Port);
		Assert.Equal(0, await forwarded.OfferAsync([0], Token));
		Assert.Equal(0, await forwarded.RequestAsync(SocksDialogue.ConnectTo(Destination), Token));
		using SocksDialogue waiting = await DialAsync(forwarding.Binding.Port);
		Assert.Equal(0, await waiting.OfferAsync([0], Token));

		await forwarding.DisposeAsync();

		await waiting.AssertClosedWithoutDataAsync(Token);
		await forwarded.AssertEchoAsync(Token);
		await Assert.ThrowsAnyAsync<SocketException>(() => DialAsync(forwarding.Binding.Port));
	}

	[Fact]
	[Trait("Case", "TC-FWD-032")]
	public async Task EndOfTheConnection_EndsTheEndpointAndWhatItForwards()
	{
		await using SocksEndpoint endpoint = new();
		ISshConnection connection = await endpoint.ConnectAsync(Token);
		await using SshSocks5Forwarding forwarding = await connection.ForwardDynamicSocks5Async(cancellationToken: Token);
		using SocksDialogue forwarded = await DialAsync(forwarding.Binding.Port);
		Assert.Equal(0, await forwarded.OfferAsync([0], Token));
		Assert.Equal(0, await forwarded.RequestAsync(SocksDialogue.ConnectTo(Destination), Token));

		await connection.DisposeAsync();

		await forwarding.Closed.WaitAsync(Token);
		await forwarded.ReadToCloseAsync(Token);
		await Assert.ThrowsAnyAsync<SocketException>(() => DialAsync(forwarding.Binding.Port));
	}

	[Fact]
	[Trait("Case", "TC-SOCKS-017")]
	public async Task LogsSpansAndMetrics_HoldNoCredentialAndNoDestination()
	{
		string name = $"{Guid.NewGuid():N}.invalid";
		string user = $"user-{Guid.NewGuid():N}";
		string password = $"secret-{Guid.NewGuid():N}";
		using Recorded recorded = new();
		SshSocks5ForwardingOptions options = new() { Logger = recorded };
		options.Authenticators.Add(new SshSocks5PasswordAuthenticator(
			static (_, offered, _) => ValueTask.FromResult(offered.Span.StartsWith("secret-"))));
		await using SocksEndpoint endpoint = await SocksEndpoint.StartAsync(Token, options);

		foreach (string offered in new[] { password, "wrong-" + password })
		{
			using SocksDialogue client = await endpoint.DialAsync(Token);
			Assert.Equal(PASSWORD_METHOD, await client.OfferAsync([PASSWORD_METHOD], Token));

			if (await client.PasswordAsync(user, offered, Token) == 0)
			{
				Assert.Equal(0, await client.RequestAsync(SocksDialogue.ConnectToName(name), Token));
				await client.AssertEchoAsync(Token);
			}
		}

		await recorded.UntilAsync("did not authenticate", Token);
		string all = recorded.ToString();
		Assert.Contains("A SOCKS request is forwarded.", all, StringComparison.Ordinal);
		Assert.Contains("ssh.forwarding.open", all, StringComparison.Ordinal);
		Assert.Contains("ssh.forwarding.attempts", all, StringComparison.Ordinal);
		Assert.DoesNotContain(name, all, StringComparison.Ordinal);
		Assert.DoesNotContain(user, all, StringComparison.Ordinal);
		Assert.DoesNotContain(password, all, StringComparison.Ordinal);
		Assert.DoesNotContain("through the proxy", all, StringComparison.Ordinal);
	}

	// Each wrong guess costs a second, during which it keeps its place among the waiting clients. So no more guesses can
	// run at once than there are places.
	[Fact]
	[Trait("Case", "TC-SOCKS-018")]
	public async Task WrongPassword_IsAnsweredAfterOneSecondAndKeepsItsPlace()
	{
		WatchedTimeProvider time = new(TimeSpan.FromSeconds(1));
		SshSocks5ForwardingOptions options = Refusing(time);
		options.MaximumPendingClients = 1;
		await using SocksEndpoint endpoint = await SocksEndpoint.StartAsync(Token, options);
		using SocksDialogue client = await endpoint.DialAsync(Token);
		Assert.Equal(PASSWORD_METHOD, await client.OfferAsync([PASSWORD_METHOD], Token));

		Task<byte> answer = client.PasswordAsync("alice", "guess", Token);
		Assert.Same(time.Set, await Task.WhenAny(time.Set, answer));
		time.Advance(TimeSpan.FromMilliseconds(999));

		using (SocksDialogue other = await endpoint.DialAsync(Token))
		{
			await other.AssertClosedWithoutDataAsync(Token);
		}

		Assert.False(answer.IsCompleted);
		time.Advance(TimeSpan.FromMilliseconds(1));
		Assert.NotEqual(0, await answer);
	}

	[Fact]
	[Trait("Case", "TC-SOCKS-017")]
	public async Task RightPassword_IsAnsweredAtOnce()
	{
		WatchedTimeProvider time = new(TimeSpan.FromSeconds(1));
		SshSocks5ForwardingOptions options = WithPassword([]);
		options.TimeProvider = time;
		await using SocksEndpoint endpoint = await SocksEndpoint.StartAsync(Token, options);
		using SocksDialogue client = await endpoint.DialAsync(Token);
		Assert.Equal(PASSWORD_METHOD, await client.OfferAsync([PASSWORD_METHOD], Token));

		// The clock never moves here, so an answer that waited for it would not come.
		Assert.Equal(0, await client.PasswordAsync("alice", "s3cret", Token));

		Assert.False(time.Set.IsCompleted);
	}

	[Theory]
	[InlineData(true)]
	[InlineData(false)]
	[Trait("Case", "TC-SOCKS-021")]
	public async Task DelayedFailure_IsGivenUpWithTheHandshake(bool timedOut)
	{
		WatchedTimeProvider time = new(TimeSpan.FromSeconds(1));
		SshSocks5ForwardingOptions options = Refusing(time);
		options.HandshakeTimeout = TimeSpan.FromMilliseconds(500);
		await using SocksEndpoint endpoint = new();
		ISshConnection connection = await endpoint.ConnectAsync(Token);
		SshSocks5Forwarding forwarding = await connection.ForwardDynamicSocks5Async(options, Token);
		using SocksDialogue client = await DialAsync(forwarding.Binding.Port);
		Assert.Equal(PASSWORD_METHOD, await client.OfferAsync([PASSWORD_METHOD], Token));
		await client.SendAsync([1, 1, (byte)'a', 1, (byte)'b'], Token);
		await time.Set.WaitAsync(Token);

		if (timedOut)
		{
			time.Advance(TimeSpan.FromMilliseconds(500));
		}
		else
		{
			await forwarding.DisposeAsync();
		}

		await client.AssertClosedWithoutDataAsync(Token);
		await forwarding.DisposeAsync();
	}

	public void Dispose() => _timeout.Dispose();

	private static SshSocks5ForwardingOptions Refusing(TimeProvider time)
	{
		SshSocks5ForwardingOptions options = new() { TimeProvider = time };
		options.Authenticators.Add(new SshSocks5PasswordAuthenticator(static (_, _, _) => ValueTask.FromResult(false)));

		return options;
	}

	private static SshSocks5ForwardingOptions WithPassword(List<string> asked)
	{
		SshSocks5ForwardingOptions options = new();
		options.Authenticators.Add(new SshSocks5PasswordAuthenticator((user, _, _) =>
		{
			asked.Add(user);

			return ValueTask.FromResult(true);
		}));

		return options;
	}

	[SuppressMessage("Reliability", "CA2000:Dispose objects before losing scope", Justification = "The dialogue owns the client.")]
	private async Task<SocksDialogue> DialAsync(int port)
	{
		TcpClient client = new(AddressFamily.InterNetwork) { NoDelay = true };
		await client.ConnectAsync(IPAddress.Loopback, port, Token);

		return new SocksDialogue(client);
	}

	private sealed class Numbered(byte method) : ISshSocks5Authenticator
	{
		public byte Method => method;

		public ValueTask<bool> AuthenticateAsync(Stream stream, CancellationToken cancellationToken = default) => ValueTask.FromResult(false);
	}
}
