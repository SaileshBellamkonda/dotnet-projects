// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using GoldBull.Ssh.Server.Policy.Doubles;

namespace GoldBull.Ssh.Server.Policy;

/// <summary>What repeated failures lock out, and for how long.</summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class LockoutTests : IDisposable
{
	private const string ATTACKER = "198.51.100.5";

	private readonly CancellationTokenSource _timeout = CancellationTokenSource.CreateLinkedTokenSource(TestContext.Current.CancellationToken);
	private readonly ManualTimeProvider _time = new();

	public LockoutTests() => _timeout.CancelAfter(TimeSpan.FromSeconds(30));

	private CancellationToken Token => _timeout.Token;

	public void Dispose() => _timeout.Dispose();

	[Fact]
	[Trait("Case", "TC-DEFENCE-001")]
	public async Task AttemptAndTimeLimits_CutTheClientOff()
	{
		// The lockout is raised so that it is the attempt limit that ends the connection.
		await using PolicyServer server = await StartAsync(static options => options.LockoutFailures = 1000);
		await using PolicyPeer idle = await PolicyPeer.HandshakeAsync(server.Listener.Connect("192.0.2.20"), Token);
		Task<SshDisconnectedException> timedOut = Assert.ThrowsAsync<SshDisconnectedException>(async () => await idle.Transport.ReceiveAsync(Token));

		await using PolicyPeer guesser = await PolicyPeer.HandshakeAsync(server.Listener.Connect(ATTACKER), Token);

		for (int i = 0; i < 20; i++)
		{
			Assert.Equal(SshMessageNumbers.USERAUTH_FAILURE, await guesser.PasswordAsync(PolicyServer.USER, "wrong", Token));
		}

		SshDisconnectedException cutOff = await Assert.ThrowsAsync<SshDisconnectedException>(async () => await guesser.Transport.ReceiveAsync(Token));
		Assert.Equal(SshDisconnectReason.NoMoreAuthMethodsAvailable, cutOff.Disconnect?.Reason);
		await Waiting.AdvanceUntilAsync(_time, timedOut, TimeSpan.FromMinutes(1), Token);
		Assert.Equal(SshDisconnectReason.ByApplication, (await timedOut).Disconnect?.Reason);
	}

	[Fact]
	[Trait("Case", "TC-DEFENCE-013")]
	public async Task TenFailures_LockTheSourceForFifteenMinutes()
	{
		await using PolicyServer server = await StartAsync();
		await FailAsync(server, ATTACKER, 10);

		await AssertLockedAsync(server, ATTACKER);
		_time.Advance(TimeSpan.FromMinutes(15) + TimeSpan.FromSeconds(1));

		await using PolicyPeer again = await PolicyPeer.LoginAsync(server.Listener.Connect(ATTACKER), Token);
	}

	[Fact]
	[Trait("Case", "TC-DEFENCE-014")]
	public async Task FailuresSpreadOverTwoWindows_DoNotLock()
	{
		await using PolicyServer server = await StartAsync();
		await FailAsync(server, ATTACKER, 9);
		_time.Advance(TimeSpan.FromMinutes(11));
		await FailAsync(server, ATTACKER, 9);

		await using PolicyPeer peer = await PolicyPeer.LoginAsync(server.Listener.Connect(ATTACKER), Token);
	}

	[Fact]
	[Trait("Case", "TC-DEFENCE-015")]
	public async Task LockedAttacker_DoesNotLockTheAccount()
	{
		await using PolicyServer server = await StartAsync();
		await FailAsync(server, ATTACKER, 10);
		await AssertLockedAsync(server, ATTACKER);

		await using PolicyPeer owner = await PolicyPeer.LoginAsync(server.Listener.Connect("192.0.2.7"), Token);
	}

	[Fact]
	[Trait("Case", "TC-DEFENCE-016")]
	public async Task GuessingFromManyAddresses_DelaysTheAccountAndRaisesAnEvent()
	{
		await using PolicyServer server = await StartAsync(static options => options.MaximumNewConnectionsPerSecond = 1000);

		for (int i = 0; i < 101; i++)
		{
			await FailAsync(server, $"198.51.{(i / 200) + 100}.{(i % 200) + 1}", 1);
		}

		await using PolicyPeer peer = await PolicyPeer.HandshakeAsync(server.Listener.Connect("203.0.113.1"), Token);
		Task<byte> answer = peer.PasswordAsync(PolicyServer.USER, PolicyServer.PASSWORD, Token);
		await Task.Delay(200, Token);
		Assert.False(answer.IsCompleted);
		_time.Advance(TimeSpan.FromSeconds(1));
		Assert.False(answer.IsCompleted);
		await Waiting.AdvanceUntilAsync(_time, answer, TimeSpan.FromSeconds(1), Token);

		Assert.Equal(SshMessageNumbers.USERAUTH_SUCCESS, await answer);
		Assert.Contains(server.Audit.Events, static record => record.Type == SshAuditEventTypes.LOCKOUT && record.UserName == PolicyServer.USER);
	}

	[Fact]
	[Trait("Case", "TC-DEFENCE-017")]
	public async Task ManySourcesAndNames_StayWithinTheBoundAndKeepTheLock()
	{
		// The guard is asked directly: 100000 handshakes would take too long.
		SshAttemptGuard guard = new(new SshServerDefenceOptions { MaximumTrackedEntries = 10_000 }, _time);
		SshAuthenticationAttempt locked = new() { RemoteEndPoint = new IPEndPoint(IPAddress.Parse(ATTACKER), 50000) };

		for (int i = 0; i < 10; i++)
		{
			await guard.RecordAsync(
				new SshAuthenticationAttempt { RemoteEndPoint = locked.RemoteEndPoint, UserName = PolicyServer.USER, Method = "password" },
				SshServerAuthenticationDecision.Rejected,
				Token);
		}

		Assert.False((await guard.CheckAsync(locked, Token)).Allowed);

		for (int i = 0; i < 100_000; i++)
		{
			IPEndPoint source = new(new IPAddress([10, (byte)(i >> 16), (byte)(i >> 8), (byte)i]), 50000);
			await guard.RecordAsync(
				new SshAuthenticationAttempt { RemoteEndPoint = source, UserName = $"user-{i}", Method = "password" },
				SshServerAuthenticationDecision.Rejected,
				Token);
		}

		Assert.InRange(guard.TrackedEntries, 1, 10_000);
		Assert.False((await guard.CheckAsync(locked, Token)).Allowed);
	}

	// The bound of the settings reaches the guard the server makes itself: one other source is enough to push the failure
	// of the first out of a table of one. Without that other source the second failure locks, so the test can fail.
	[Theory]
	[InlineData(true)]
	[InlineData(false)]
	[Trait("Case", "TC-DEFENCE-017")]
	public async Task BuiltInGuard_KeepsNoMoreEntriesThanTheSettingsSay(bool another)
	{
		await using PolicyServer server = await StartAsync(static options =>
		{
			options.LockoutFailures = 2;
			options.MaximumTrackedEntries = 1;
		});
		await FailAsync(server, ATTACKER, 1);

		if (another)
		{
			await FailAsync(server, "203.0.113.20", 1);
		}

		await FailAsync(server, ATTACKER, 1);

		if (another)
		{
			await using PolicyPeer peer = await PolicyPeer.LoginAsync(server.Listener.Connect(ATTACKER), Token);
		}
		else
		{
			await AssertLockedAsync(server, ATTACKER);
		}
	}

	[Fact]
	[Trait("Case", "TC-DEFENCE-018")]
	public async Task UnknownUser_CountsAsAKnownOne()
	{
		await using PolicyServer server = await StartAsync();
		await FailAsync(server, ATTACKER, 10, user: "no-such-user");

		await AssertLockedAsync(server, ATTACKER);
	}

	[Fact]
	[Trait("Case", "TC-DEFENCE-019")]
	public async Task LockedSource_IsCutOffOnItsOpenConnectionsToo()
	{
		await using PolicyServer server = await StartAsync();
		await using PolicyPeer first = await PolicyPeer.HandshakeAsync(server.Listener.Connect(ATTACKER), Token);
		await using PolicyPeer second = await PolicyPeer.HandshakeAsync(server.Listener.Connect(ATTACKER), Token);

		for (int i = 0; i < 10; i++)
		{
			Assert.Equal(SshMessageNumbers.USERAUTH_FAILURE, await first.PasswordAsync(PolicyServer.USER, "wrong", Token));
		}

		SshDisconnectedException refused = await Assert.ThrowsAsync<SshDisconnectedException>(() => second.PasswordAsync(PolicyServer.USER, PolicyServer.PASSWORD, Token));

		Assert.Equal(SshDisconnectReason.HostNotAllowedToConnect, refused.Disconnect?.Reason);
	}

	[Fact]
	[Trait("Case", "TC-DEFENCE-020")]
	public async Task AnsweredKeyQueries_CountNoFailure()
	{
		using UserKey key = new();
		await using PolicyServer server = await PolicyServer.StartWithRulesAsync(
			Token,
			static rules => rules.Sessions(),
			builder => builder.UsePublicKeyVerifier(PolicyServer.OWNER, new AcceptsAnyKey()),
			_time);
		await using PolicyPeer peer = await PolicyPeer.HandshakeAsync(server.Listener.Connect(ATTACKER), Token);

		for (int i = 0; i < 15; i++)
		{
			Assert.Equal(SshMessageNumbers.AUTHENTICATION_METHOD_FIRST, await peer.QueryAsync(PolicyServer.USER, key, Token));
		}

		await using PolicyPeer again = await PolicyPeer.LoginAsync(server.Listener.Connect(ATTACKER), Token);
	}

	[Fact]
	[Trait("Case", "TC-DEFENCE-021")]
	public async Task Success_DoesNotClearTheFailuresOfTheSource()
	{
		await using PolicyServer server = await StartAsync();
		await FailAsync(server, ATTACKER, 9, user: "root");
		await using (PolicyPeer good = await PolicyPeer.LoginAsync(server.Listener.Connect(ATTACKER), Token, user: "tester"))
		{
		}

		await FailAsync(server, ATTACKER, 1, user: "root");

		await AssertLockedAsync(server, ATTACKER);
	}

	private Task<PolicyServer> StartAsync(Action<SshServerDefenceOptions>? update = null) =>
		PolicyServer.StartWithRulesAsync(
			Token,
			static rules => rules.Sessions(),
			builder =>
			{
				if (update is not null)
				{
					builder.UpdateDefenceOptions(PolicyServer.OWNER, update);
				}
			},
			_time);

	// Each connection makes a few attempts, so that the failures are spread over several connections.
	private async Task FailAsync(PolicyServer server, string source, int count, string user = PolicyServer.USER)
	{
		for (int done = 0; done < count;)
		{
			await using PolicyPeer peer = await PolicyPeer.HandshakeAsync(server.Listener.Connect(source), Token);

			for (int i = 0; i < 4 && done < count; i++, done++)
			{
				Assert.Equal(SshMessageNumbers.USERAUTH_FAILURE, await peer.PasswordAsync(user, "wrong", Token));
			}
		}
	}

	private async Task AssertLockedAsync(PolicyServer server, string source)
	{
		await using InMemoryCarrier carrier = server.Listener.Connect(source);
		Assert.Equal(SshDisconnectReason.HostNotAllowedToConnect, await Waiting.RefusalAsync(carrier, Token));
	}

	private sealed class AcceptsAnyKey : ISshPublicKeyVerifier
	{
		public ValueTask<SshPublicKeyVerification> VerifyAsync(SshPublicKeyAttempt attempt, CancellationToken cancellationToken = default) =>
			ValueTask.FromResult(new SshPublicKeyVerification { Accepted = true });
	}
}
