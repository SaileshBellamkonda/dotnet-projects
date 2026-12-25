// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using GoldBull.Ssh.Server.Policy.Doubles;

namespace GoldBull.Ssh.Server.Policy;

/// <summary>Limits before and during authentication.</summary>
public sealed partial class TransportLimitTests
{
	[Theory]
	[InlineData(15, true)]
	[InlineData(16, true)]
	[InlineData(17, false)]
	[Trait("Case", "TC-LIMITS-007")]
	public async Task IgnoreAndDebugBeforeAuthentication_AreCounted(int count, bool accepted)
	{
		await using PolicyServer server = await StartOpenAsync();
		await using PolicyPeer peer = await PolicyPeer.HandshakeAsync(server.Listener.Connect(), Token);
		byte[] debug = new PeerDataWriter().WriteBoolean(false).WriteString("debug").WriteString(string.Empty).ToArray();

		for (int index = 0; index < count; index++)
		{
			SshMessage message = index % 2 == 0
				? new SshMessage(SshMessageNumbers.IGNORE, new PeerDataWriter().WriteString("x").ToArray())
				: new SshMessage(SshMessageNumbers.DEBUG, debug);
			await peer.Transport.SendAsync(message, Token);
		}

		if (accepted)
		{
			Assert.Equal(SshMessageNumbers.USERAUTH_SUCCESS, await peer.PasswordAsync(PolicyServer.USER, PolicyServer.PASSWORD, Token));
		}
		else
		{
			await AssertEndsAsync(peer, SshDisconnectReason.ProtocolError);
		}
	}

	[Fact]
	[Trait("Case", "TC-LIMITS-008")]
	public async Task IgnorePackets_CountTowardTheRekeyByteLimit()
	{
		// The audit trail records the first exchange only, so the method counts the further ones.
		ChattyKeyExchange method = new(messages: 1, size: 16);
		await using PolicyServer server = await StartOpenAsync(builder =>
		{
			Limits(builder, static limits => limits.ReExchangeDataLimit = 1024 * KIB);
			builder.ConfigureAlgorithms(method.Only);
		});
		await using PolicyPeer peer = await PolicyPeer.AuthenticatedAsync(
			server.Listener.Connect(), Token, builder => builder.ConfigureAlgorithms(method.Only));
		peer.StartConnection();
		Assert.Equal(1, method.ServerRuns);

		for (int index = 0; index < 40; index++)
		{
			await SendIgnoreAsync(peer, 32 * KIB);
		}

		await Waiting.UntilAsync(() => method.ServerRuns == 2, Token);
	}

	[Theory]
	[InlineData(2)]
	[InlineData(3)]
	[InlineData(4)]
	[Trait("Case", "TC-LIMITS-009")]
	public async Task UnauthenticatedConnections_AreCappedAndSlotsAreFreed(int count)
	{
		await using PolicyServer server = await StartOpenAsync(
			static builder => builder.UpdateDefenceOptions(PolicyServer.OWNER, static options => options.MaximumUnauthenticatedConnections = 3));
		List<PolicyPeer> held = [];

		for (int index = 0; index < Math.Min(count, 3); index++)
		{
			held.Add(await PolicyPeer.HandshakeAsync(server.Listener.Connect(), Token));
		}

		if (count == 4)
		{
			await using InMemoryCarrier refused = server.Listener.Connect();
			Assert.Equal(SshDisconnectReason.TooManyConnections, await Waiting.RefusalAsync(refused, Token));

			// Authenticating frees one slot and ending frees another.
			Assert.Equal(SshMessageNumbers.USERAUTH_SUCCESS, await held[0].PasswordAsync(PolicyServer.USER, PolicyServer.PASSWORD, Token));
			held.Add(await PolicyPeer.HandshakeAsync(server.Listener.Connect(), Token));
			await held[1].DisposeAsync();
			held.RemoveAt(1);
			await UntilServedAsync(server);
		}

		foreach (PolicyPeer peer in held)
		{
			await peer.DisposeAsync();
		}
	}

	[Fact]
	[Trait("Case", "TC-LIMITS-010")]
	public async Task Authentication_MustEndWithinTwoMinutes()
	{
		ManualTimeProvider time = new();
		await using PolicyServer server = await StartOpenAsync(timeProvider: time);
		await using PolicyPeer intime = await PolicyPeer.HandshakeAsync(server.Listener.Connect(), Token);
		await using PolicyPeer late = await PolicyPeer.HandshakeAsync(server.Listener.Connect(), Token);

		time.Advance(TimeSpan.FromMinutes(2) - TimeSpan.FromSeconds(1));
		Assert.Equal(SshMessageNumbers.USERAUTH_SUCCESS, await intime.PasswordAsync(PolicyServer.USER, PolicyServer.PASSWORD, Token));
		Task ended = AssertEndsAsync(late, SshDisconnectReason.ByApplication);
		Assert.False(ended.IsCompleted);
		time.Advance(TimeSpan.FromSeconds(1));

		await ended;
		intime.StartConnection();
		Assert.False(await intime.GlobalAsync("made-up@tests.invalid", default, Token));
	}

	[Fact]
	[Trait("Case", "TC-LIMITS-011")]
	public async Task TwentiethFailedAttempt_EndsTheConnection()
	{
		// The lockout is raised so that it is the attempt limit that ends the connection.
		await using PolicyServer server = await StartOpenAsync(static builder => RaiseLockout(builder));
		await using PolicyPeer peer = await PolicyPeer.HandshakeAsync(server.Listener.Connect(), Token);

		for (int index = 0; index < 20; index++)
		{
			Assert.Equal(SshMessageNumbers.USERAUTH_FAILURE, await peer.PasswordAsync(PolicyServer.USER, "wrong", Token));
		}

		await AssertEndsAsync(peer, SshDisconnectReason.NoMoreAuthMethodsAvailable);
		await Assert.ThrowsAsync<SshDisconnectedException>(() => peer.PasswordAsync(PolicyServer.USER, PolicyServer.PASSWORD, Token));
		Assert.Equal(20, server.Passwords.Lookups.Count);
	}

	[Theory]
	[InlineData(true, 20)]
	[InlineData(false, 30)]
	[Trait("Case", "TC-LIMITS-012")]
	public async Task TwentiethKeyQuery_EndsTheConnection(bool authorized, int queryLimit)
	{
		using UserKey key = new();
		KeyStore store = authorized ? new KeyStore(new SshAuthorizedKey { Key = key.PublicKey }) : new KeyStore();
		await using PolicyServer server = await StartOpenAsync(builder =>
		{
			RaiseLockout(builder);
			Limits(builder, limits => limits.MaximumPublicKeyQueries = queryLimit);
			builder.ConfigureAuthentication(authentication => authentication.UseAuthorizedKeyStore(PolicyServer.OWNER, store));
		});
		await using PolicyPeer peer = await PolicyPeer.HandshakeAsync(server.Listener.Connect(), Token);
		byte expected = authorized ? SshMessageNumbers.AUTHENTICATION_METHOD_FIRST : SshMessageNumbers.USERAUTH_FAILURE;

		for (int index = 0; index < 20; index++)
		{
			Assert.Equal(expected, await peer.QueryAsync(PolicyServer.USER, key, Token));
		}

		await AssertEndsAsync(peer, SshDisconnectReason.NoMoreAuthMethodsAvailable);
		await Assert.ThrowsAsync<SshDisconnectedException>(() => peer.QueryAsync(PolicyServer.USER, key, Token));
	}

	private static void RaiseLockout(ISshServerBuilder builder) =>
		builder.UpdateDefenceOptions(PolicyServer.OWNER, static options => options.LockoutFailures = 1000);

	private async Task AssertEndsAsync(PolicyPeer peer, SshDisconnectReason reason)
	{
		SshDisconnectedException ended = await Assert.ThrowsAsync<SshDisconnectedException>(async () => await peer.Transport.ReceiveAsync(Token));
		Assert.Equal(reason, ended.Disconnect?.Reason);
	}

	// The server notices an ended connection in its own time, so a probe is repeated until it is served.
	private async Task UntilServedAsync(PolicyServer server)
	{
		while (true)
		{
			await using InMemoryCarrier probe = server.Listener.Connect();

			if (await Waiting.FirstMessageAsync(probe, Token) == SshMessageNumbers.KEXINIT)
			{
				return;
			}

			await Task.Delay(10, Token);
		}
	}
}
