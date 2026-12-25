// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Collections.Concurrent;
using System.Diagnostics.CodeAnalysis;
using System.Net;

using GoldBull.Ssh.Client.Doubles;

using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;
using Microsoft.Extensions.Primitives;

namespace GoldBull.Ssh.Client.Pooling;

/// <summary>What a pool never shares, what it gives up to stay within its bounds, and what happens to those waiting.</summary>
public sealed partial class PoolTests
{
	// The record's own equality would ask the connectors, and these say they are equal.
	[Fact]
	[Trait("Case", "TC-CLIENT-034")]
	public async Task ConnectorsThatCallThemselvesEqual_DoNotShare()
	{
		await using ServingServer server = new();
		await using TestClient client = PoolClient.Create(server);
		SshConnectionIdentity identity = PoolClient.Identity();

		ISshConnection first = await RentAndReturnAsync(client, identity with { CarrierConnector = new AlikeConnector(server.Connector) });
		ISshConnection second = await RentAndReturnAsync(client, identity with { CarrierConnector = new AlikeConnector(server.Connector) });

		Assert.NotSame(first, second);
	}

	[Theory]
	[InlineData("authentication")]
	[InlineData("limits")]
	[Trait("Case", "TC-CLIENT-011")]
	public async Task ChangedSettings_GetAConnectionOfTheirOwn(string changed)
	{
		Reload<SshClientAuthenticationOptions> authentication = new();
		Reload<SshLimits> limits = new();
		await using ServingServer server = new();
		await using TestClient client = new(
			server.Connector,
			static builder => builder.UseUnknownHostKeyPolicy(TestClient.OWNER, new AcceptingUnknownKeys()),
			services => services
				.AddSingleton<IOptionsChangeTokenSource<SshClientAuthenticationOptions>>(authentication)
				.AddSingleton<IOptionsChangeTokenSource<SshLimits>>(limits));
		SshConnectionIdentity identity = PoolClient.Identity();
		ISshConnection before = await RentAndReturnAsync(client, identity);

		if (changed == "limits")
		{
			limits.Fire();
		}
		else
		{
			authentication.Fire();
		}

		ISshConnection after = await RentAndReturnAsync(client, identity);

		Assert.NotSame(before, after);
		Assert.Same(after, await RentAndReturnAsync(client, identity));
	}

	[Fact]
	[Trait("Case", "TC-CLIENT-013")]
	public async Task FullPool_GivesUpTheIdleConnectionOfAnotherIdentity()
	{
		await using ServingServer server = new();
		await using TestClient client = PoolClient.Create(server, TwoBusyAtMost);
		ISshConnection oldest = await RentAndReturnAsync(client, PoolClient.Identity());
		await RentAndReturnAsync(client, PoolClient.Identity());

		await RentAndReturnAsync(client, PoolClient.Identity());

		await oldest.Closed.WaitAsync(Token);
		Assert.Equal(3, server.Connector.Attempts);
	}

	[Fact]
	[Trait("Case", "TC-CLIENT-013")]
	public async Task PolicyThatNeverReuses_GetsANewConnectionWithinTheBounds()
	{
		NeverReusing policy = new();
		await using ServingServer server = new();
		await using TestClient client = PoolClient.Create(server, builder => builder
			.UsePoolPolicy(TestClient.OWNER, policy)
			.UpdatePoolOptions(TestClient.OWNER, static options => options.MaximumConnectionsPerIdentity = 1));
		SshConnectionIdentity identity = PoolClient.Identity();
		ISshConnection first = await RentAndReturnAsync(client, identity);

		ISshConnection second = await RentAndReturnAsync(client, identity);

		Assert.NotSame(first, second);
		await first.Closed.WaitAsync(Token);
		Assert.True(policy.Calls > 0);
	}

	[Fact]
	[Trait("Case", "TC-CLIENT-013")]
	public async Task PolicyThatFails_FailsTheRent()
	{
		await using ServingServer server = new();
		await using TestClient client = PoolClient.Create(server, static builder => builder
			.UsePoolPolicy(TestClient.OWNER, "failing", static _ => new FailingPolicy()));
		SshConnectionIdentity identity = PoolClient.Identity();
		await RentAndReturnAsync(client, identity);

		await Assert.ThrowsAsync<InvalidOperationException>(() => client.Pool.RentAsync(identity, Token).AsTask());
	}

	[Fact]
	[Trait("Case", "TC-CLIENT-016")]
	public async Task ConnectThatFails_FailsAllWhoWaitForIt_WithOneAttempt()
	{
		TaskCompletionSource gate = new(TaskCreationOptions.RunContinuationsAsynchronously);
		await using ServingServer server = new();
		await using TestClient client = PoolClient.Create(server);
		server.Connector.Gate = gate.Task;
		server.Connector.Refusing = true;
		SshConnectionIdentity identity = PoolClient.Identity();
		Task<ISshConnectionLease>[] rents = [.. Enumerable.Range(0, 5).Select(_ => client.Pool.RentAsync(identity, Token).AsTask())];
		await server.Connector.WaitForAttemptsAsync(1, Token);

		gate.SetResult();

		foreach (Task<ISshConnectionLease> rent in rents)
		{
			await Assert.ThrowsAsync<SshCarrierException>(() => rent);
		}

		Assert.Equal(1, server.Connector.Attempts);
	}

	[Fact]
	[Trait("Case", "TC-CLIENT-014")]
	public async Task ConnectNobodyWaitsFor_IsGivenUp()
	{
		await using ServingServer server = new();
		await using TestClient client = PoolClient.Create(server, TwoBusyAtMost);
		server.Connector.Gate = new TaskCompletionSource().Task;
		using CancellationTokenSource caller = CancellationTokenSource.CreateLinkedTokenSource(Token);
		SshConnectionIdentity identity = PoolClient.Identity();
		Task<ISshConnectionLease> abandoned = client.Pool.RentAsync(identity, caller.Token).AsTask();
		await server.Connector.WaitForAttemptsAsync(1, Token);

		await caller.CancelAsync();
		await Assert.ThrowsAnyAsync<OperationCanceledException>(() => abandoned);
		server.Connector.Gate = null;

		await client.Pool.RentAsync(identity, Token).AsTask().WaitAsync(Token);
		Assert.Equal(2, server.Connector.Attempts);
	}

	// Giving up a login half way looks like a failed one to a server, so it is only done for a caller that gave up.
	[Fact]
	[Trait("Case", "TC-CLIENT-013")]
	public async Task ConnectWhoseCallerGotAnotherPlace_IsKeptForTheNext()
	{
		await using ServingServer server = new();
		await using TestClient client = PoolClient.Create(server, static builder => builder
			.UpdatePoolOptions(TestClient.OWNER, static options => options.MaximumLeasesPerConnection = 1));
		SshConnectionIdentity identity = PoolClient.Identity();
		ISshConnectionLease first = await client.Pool.RentAsync(identity, Token);
		TaskCompletionSource gate = new(TaskCreationOptions.RunContinuationsAsynchronously);
		server.Connector.Gate = gate.Task;
		Task<ISshConnectionLease> second = client.Pool.RentAsync(identity, Token).AsTask();
		await server.Connector.WaitForAttemptsAsync(2, Token);

		await first.DisposeAsync();
		await second.WaitAsync(Token);
		gate.SetResult();

		await client.Pool.RentAsync(identity, Token).AsTask().WaitAsync(Token);
		Assert.Equal(2, server.Connector.Attempts);
	}

	[Fact]
	[Trait("Case", "TC-CLIENT-015")]
	public async Task IdleTimerThatFiresEarly_StillEndsTheConnection()
	{
		ManualTimeProvider time = new();
		await using ServingServer server = new();
		await using TestClient client = PoolClient.Create(
			server,
			static builder => builder.UpdatePoolOptions(TestClient.OWNER, static options => options.IdleTimeout = TimeSpan.FromMinutes(1)),
			new EarlyTimers(time));
		await RentAndReturnAsync(client, PoolClient.Identity());
		SshConnection served = await server.ConnectionAsync(0, Token);

		time.Advance(TimeSpan.FromSeconds(31));
		time.Advance(TimeSpan.FromMinutes(1));

		await served.Closed.WaitAsync(Token);
	}

	[Fact]
	[Trait("Case", "TC-CLIENT-017")]
	public async Task DisposingWhileConnecting_FailsTheWaiter()
	{
		await using ServingServer server = new();
		TestClient client = PoolClient.Create(server);
		server.Connector.Gate = new TaskCompletionSource().Task;
		Task<ISshConnectionLease> waiting = client.Pool.RentAsync(PoolClient.Identity(), Token).AsTask();
		await server.Connector.WaitForAttemptsAsync(1, Token);

		await client.DisposeAsync().AsTask().WaitAsync(Token);

		await Assert.ThrowsAsync<ObjectDisposedException>(() => waiting);
	}

	[Fact]
	[Trait("Case", "TC-CLIENT-009")]
	public async Task DisposingTheStreamOfAPooledChannel_GivesItsPlaceBack()
	{
		ProgramDouble program = new();
		await using ServingServer server = new(program.Configure);
		await using TestClient client = PoolClient.Create(server, static builder => builder.UpdatePoolOptions(TestClient.OWNER, static options =>
		{
			options.MaximumConnections = 1;
			options.MaximumLeasesPerConnection = 1;
		}));
		SshConnectionIdentity identity = PoolClient.Identity();
		ISshChannel first = await client.Pool.OpenChannelAsync(identity, SshChannelTypes.SESSION, cancellationToken: Token);

		await first.Stream.DisposeAsync();

		await using ISshChannel second = await client.Pool.OpenChannelAsync(identity, SshChannelTypes.SESSION, cancellationToken: Token);
		Assert.Equal(1, server.Connector.Attempts);
	}

	[Fact]
	[Trait("Case", "TC-CLIENT-008")]
	public async Task ChannelRefusedForItsType_IsNotTriedElsewhere()
	{
		ProgramDouble program = new();
		await using ServingServer server = new(program.Configure);
		await using TestClient client = PoolClient.Create(server);

		SshChannelOpenException refusal = await Assert.ThrowsAsync<SshChannelOpenException>(
			() => client.Pool.OpenChannelAsync(PoolClient.Identity(), "unknown@goldbull.test", cancellationToken: Token).AsTask());

		Assert.Equal(SshChannelOpenFailureReason.UnknownChannelType, refusal.FailureReason);
		Assert.Equal(1, server.Connector.Attempts);
	}

	[Fact]
	[Trait("Case", "TC-CLIENT-008")]
	public async Task ShortageWithNoOtherConnectionToTake_IsTheRefusal()
	{
		ProgramDouble program = new();
		await using ServingServer server = new(options =>
		{
			program.Configure(options);
			options.Limits = new SshLimits { MaximumChannels = 1 };
		});
		await using TestClient client = PoolClient.Create(server, static builder => builder
			.UpdatePoolOptions(TestClient.OWNER, static options => options.MaximumConnectionsPerIdentity = 1));
		SshConnectionIdentity identity = PoolClient.Identity();
		await using ISshChannel first = await client.Pool.OpenChannelAsync(identity, SshChannelTypes.SESSION, cancellationToken: Token);

		SshChannelOpenException refusal = await Assert.ThrowsAsync<SshChannelOpenException>(
			() => client.Pool.OpenChannelAsync(identity, SshChannelTypes.SESSION, cancellationToken: Token).AsTask());

		Assert.Equal(SshChannelOpenFailureReason.ResourceShortage, refusal.FailureReason);
		Assert.Equal(1, server.Connector.Attempts);
	}

	// The server ends the connection with an open in flight: the borrower was lent a connection that was dying.
	[Fact]
	[Trait("Case", "TC-CLIENT-016")]
	public async Task ConnectionThatDiesUnderAnOpen_IsReplaced()
	{
		HoldingSecondOpen handler = new();
		await using ServingServer server = new(options => options.ChannelHandlers = [handler]);
		await using TestClient client = PoolClient.Create(server);
		SshConnectionIdentity identity = PoolClient.Identity();
		await using ISshChannel first = await client.Pool.OpenChannelAsync(identity, SshChannelTypes.SESSION, cancellationToken: Token);
		Task<ISshChannel> second = client.Pool.OpenChannelAsync(identity, SshChannelTypes.SESSION, cancellationToken: Token).AsTask();
		await handler.Held.WaitAsync(Token);

		await server.DropAsync();

		await using ISshChannel channel = await second.WaitAsync(Token);
		Assert.NotSame(first.Connection, channel.Connection);
		Assert.Equal(2, server.Connector.Attempts);
	}

	[Fact]
	[Trait("Case", "TC-CLIENT-013")]
	public async Task ManyCallersAtOnce_StayWithinTheBounds_AndNoneWaitsForEver()
	{
		await using ServingServer server = new();
		await using TestClient client = PoolClient.Create(server, static builder => builder.UpdatePoolOptions(TestClient.OWNER, static options =>
		{
			options.MaximumConnections = 3;
			options.MaximumConnectionsPerIdentity = 2;
			options.MaximumLeasesPerConnection = 2;
		}));
		SshConnectionIdentity[] identities = [PoolClient.Identity(), PoolClient.Identity(), PoolClient.Identity()];
		ConcurrentDictionary<ISshConnection, int> holders = new();
		int most = 0;
		int served = 0;

		await Task.WhenAll(Enumerable.Range(0, 120).Select(async index =>
		{
			using CancellationTokenSource impatient = CancellationTokenSource.CreateLinkedTokenSource(Token);

			if (index % 7 == 0)
			{
				impatient.CancelAfter(TimeSpan.FromMilliseconds(index % 5));
			}

			try
			{
				await using ISshConnectionLease lease = await client.Pool.RentAsync(identities[index % identities.Length], impatient.Token);
				int now = holders.AddOrUpdate(lease.Connection, 1, static (_, held) => held + 1);
				int seen = Volatile.Read(ref most);

				while (now > seen && Interlocked.CompareExchange(ref most, now, seen) != seen)
				{
					seen = Volatile.Read(ref most);
				}

				await Task.Yield();
				holders.AddOrUpdate(lease.Connection, 0, static (_, held) => held - 1);

				if (Interlocked.Increment(ref served) == 40)
				{
					await server.DropAsync();
				}
			}
			catch (OperationCanceledException) when (impatient.IsCancellationRequested)
			{
				// The caller gave up.
			}
		})).WaitAsync(Token);

		Assert.InRange(most, 1, 2);
		Assert.True(served > 100, $"{served} callers were served.");

		foreach (SshConnectionIdentity identity in identities)
		{
			await client.Pool.RentAsync(identity, Token).AsTask().WaitAsync(Token);
		}
	}

	[Theory]
	[InlineData("leases")]
	[InlineData("connections")]
	[InlineData("per-identity")]
	[InlineData("idle")]
	[InlineData("rent")]
	[InlineData("shutdown")]
	[InlineData("waiters")]
	[Trait("Case", "TC-CLIENT-033")]
	public async Task PoolSettingsOutOfRange_AreRefused(string setting)
	{
		await using ServingServer server = new();
		await using TestClient client = PoolClient.Create(server, builder => builder.UpdatePoolOptions(TestClient.OWNER, options =>
		{
			options.MaximumLeasesPerConnection = setting == "leases" ? 0 : 1;
			options.MaximumConnections = setting == "connections" ? 0 : 1;
			options.MaximumConnectionsPerIdentity = setting == "per-identity" ? 0 : 1;
			options.MaximumWaiters = setting == "waiters" ? -1 : 0;
			options.IdleTimeout = setting == "idle" ? TimeSpan.Zero : TimeSpan.FromMinutes(1);
			options.RentTimeout = setting == "rent" ? TimeSpan.FromDays(60) : TimeSpan.FromMinutes(1);
			options.ShutdownTimeout = setting == "shutdown" ? TimeSpan.FromSeconds(-2) : TimeSpan.Zero;
		}));

		Assert.Throws<OptionsValidationException>(() => client.Pool);
	}

	// Timers that are half as patient as they were asked to be, on a clock that stays right.
	private sealed class EarlyTimers(ManualTimeProvider clock) : TimeProvider
	{
		public override long TimestampFrequency => clock.TimestampFrequency;

		public override long GetTimestamp() => clock.GetTimestamp();

		public override DateTimeOffset GetUtcNow() => clock.GetUtcNow();

		public override ITimer CreateTimer(TimerCallback callback, object? state, TimeSpan dueTime, TimeSpan period) =>
			new Timer(clock.CreateTimer(callback, state, Half(dueTime), period));

		private static TimeSpan Half(TimeSpan time) => time == Timeout.InfiniteTimeSpan ? time : time / 2;

		private sealed class Timer(ITimer inner) : ITimer
		{
			public bool Change(TimeSpan dueTime, TimeSpan period) => inner.Change(Half(dueTime), period);

			public void Dispose() => inner.Dispose();

			public ValueTask DisposeAsync() => inner.DisposeAsync();
		}
	}

	private sealed class AlikeConnector(ISshCarrierConnector inner) : ISshCarrierConnector
	{
		public ValueTask<ISshCarrier> ConnectAsync(EndPoint target, CancellationToken cancellationToken = default) =>
			inner.ConnectAsync(target, cancellationToken);

		public override bool Equals(object? obj) => obj is AlikeConnector;

		public override int GetHashCode() => 1;
	}

	private sealed class FailingPolicy : ISshPoolPolicy
	{
		public bool CanReuse(SshPooledConnectionInfo connection) => throw new InvalidOperationException("The policy fails.");
	}

	[SuppressMessage("Design", "CA1001:Types that own disposable fields should be disposable", Justification = "A source without a timer or a wait handle.")]
	private sealed class Reload<TOptions> : IOptionsChangeTokenSource<TOptions>
	{
		private CancellationTokenSource _changed = new();

		public string Name => Options.DefaultName;

		public IChangeToken GetChangeToken() => new CancellationChangeToken(_changed.Token);

		public void Fire() => Interlocked.Exchange(ref _changed, new CancellationTokenSource()).Cancel();
	}

	private sealed class HoldingSecondOpen : ISshChannelHandler
	{
		private readonly TaskCompletionSource _held = new(TaskCreationOptions.RunContinuationsAsynchronously);
		private int _opens;

		public Task Held => _held.Task;

		public string ChannelType => SshChannelTypes.SESSION;

		public async ValueTask HandleAsync(ISshChannelOpenRequest request, CancellationToken cancellationToken = default)
		{
			if (Interlocked.Increment(ref _opens) == 2)
			{
				_held.SetResult();
				await Task.Delay(Timeout.Infinite, cancellationToken);
			}

			ISshChannel channel = await request.AcceptAsync(options: null, cancellationToken);
			await channel.Closed.WaitAsync(cancellationToken);
		}
	}
}
