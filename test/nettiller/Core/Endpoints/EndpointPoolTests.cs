// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using GoldBull.NetTiller.Core.Capabilities;
using GoldBull.NetTiller.Core.Health;

namespace GoldBull.NetTiller.Core.Endpoints;

/// <summary>
/// Tests of the pool of endpoint connections behind <see cref="DeviceEndpointRequest.Reuse"/>: which request is served an open connection, which never is, and when an idle connection is closed.
/// </summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
[SuppressMessage("Reliability", "CA2000:Dispose objects before losing scope", Justification = "The leases and the rig are disposed by the tests.")]
public sealed class EndpointPoolTests
{
	private static CancellationToken Ct => TestContext.Current.CancellationToken;

	/// <summary>
	/// Verifies that the same credentials are served the open connection again, through a lease of their own, with one connect and one slot, and that the lease that was given back stays unusable.
	/// </summary>
	/// <returns>A task that completes when the test has run.</returns>
	[Fact]
	public async Task OpenAsync_WithTheSameCredentials_ReusesTheConnection()
	{
		// Arrange
		await using EndpointLeaseOpenerRig rig = new();
		DeviceEndpointLease first = await rig.OpenAsync(Reused(rig));
		LoopbackEchoConnection connection = first.Connection<LoopbackEchoConnection>();
		await first.DisposeAsync();

		// Act
		await using DeviceEndpointLease second = await rig.OpenAsync(Reused(rig));

		// Assert
		Assert.NotSame(first, second);
		Assert.Same(connection, second.Connection<LoopbackEchoConnection>());
		Assert.Same(first.Info, second.Info);
		Assert.Equal(first.FenceToken, second.FenceToken);
		Assert.Single(rig.Echo.Connects);
		Assert.Single(rig.Leases.Requests);
		Assert.Equal(0, rig.Leases.Releases);
		Assert.Equal(0, connection.Disposals);
		_ = Assert.Throws<ObjectDisposedException>(() => first.Connection<LoopbackEchoConnection>());
		Assert.Equal(new NetTillerPoolCounts(Idle: 0, InUse: 1, Hits: 1, Misses: 1, Evictions: 0, Discards: 0, HealthCheckFailures: 0), rig.Telemetry.HealthCounters.EndpointPoolCounts());
	}

	/// <summary>
	/// Verifies that a connection is never served to a caller with another token, user name, certificate or additional secret: the delegate connects anew, and the first pooled connection is left as it is.
	/// </summary>
	/// <param name="member">The member of the credentials that differs.</param>
	/// <returns>A task that completes when the test has run.</returns>
	[Theory]
	[InlineData("token")]
	[InlineData("username")]
	[InlineData("certificate")]
	[InlineData("additional")]
	public async Task OpenAsync_WithOtherCredentials_NeverServesThePooledConnection(string member)
	{
		// Arrange
		await using EndpointLeaseOpenerRig rig = new();
		rig.Pools.Capacity["echo"] = 2;
		DeviceEndpointDescriptor descriptor = new() { Key = "echo", DefaultPort = 7, AcceptedSecrets = TransportSecretKinds.Token | TransportSecretKinds.ClientCertificate };
		DeviceCredentials mine = new("netops") { Token = "token-one", ClientCertificatePem = "certificate-one", Additional = new Dictionary<string, string> { ["community"] = "one" } };
		DeviceCredentials theirs = member switch
		{
			"token" => mine with { Token = "token-two" },
			"username" => mine with { Username = "audit" },
			"certificate" => mine with { ClientCertificatePem = "certificate-two" },
			_ => mine with { Additional = new Dictionary<string, string> { ["community"] = "two" } },
		};
		await (await rig.OpenAsync(Reused(rig, descriptor, mine))).DisposeAsync();
		LoopbackEchoConnection pooled = rig.Echo.Connections[0];

		// Act
		DeviceEndpointLease other = await rig.OpenAsync(Reused(rig, descriptor, theirs));
		LoopbackEchoConnection served = other.Connection<LoopbackEchoConnection>();
		await other.DisposeAsync();
		int closedAfterTheOther = pooled.Disposals;
		await using DeviceEndpointLease again = await rig.OpenAsync(Reused(rig, descriptor, mine));

		// Assert
		Assert.Equal(2, rig.Echo.Connects.Count);
		Assert.NotSame(pooled, served);
		Assert.Equal(0, closedAfterTheOther);
		Assert.Same(pooled, again.Connection<LoopbackEchoConnection>());
	}

	/// <summary>
	/// Verifies that another device type, pool group or protocol is not served the pooled connection.
	/// </summary>
	/// <param name="what">What differs.</param>
	/// <returns>A task that completes when the test has run.</returns>
	[Theory]
	[InlineData("device-type")]
	[InlineData("group")]
	[InlineData("protocol")]
	[InlineData("device")]
	public async Task OpenAsync_ForAnotherKey_ConnectsAnew(string what)
	{
		// Arrange
		await using EndpointLeaseOpenerRig rig = new();
		rig.Pools.Capacity["echo"] = 2;
		await (await rig.OpenAsync(Reused(rig))).DisposeAsync();
		DeviceEndpointRequest request = Reused(rig);
		DeviceEndpointRequest other = what switch
		{
			"device-type" => request with { Target = request.Target with { DeviceType = "vyos" } },
			"group" => request with { PoolGroup = "bulk" },
			"protocol" => request with { Descriptor = LoopbackEchoEndpoint.Descriptor("mirror") },
			_ => request with { Target = request.Target with { Host = "other.example.com" } },
		};

		// Act
		await using DeviceEndpointLease lease = await rig.OpenAsync(other);

		// Assert
		Assert.Equal(2, rig.Echo.Connects.Count);
		Assert.NotSame(rig.Echo.Connections[0], lease.Connection<LoopbackEchoConnection>());
	}

	/// <summary>
	/// Verifies that an idle connection that holds the only slot is closed for a caller with other credentials, which is then given the slot.
	/// </summary>
	/// <param name="reuse">Whether the other caller asks for reuse itself.</param>
	/// <returns>A task that completes when the test has run.</returns>
	[Theory]
	[InlineData(true)]
	[InlineData(false)]
	public async Task OpenAsync_WhenAnIdleConnectionHoldsTheOnlySlot_ClosesItForTheNextCaller(bool reuse)
	{
		// Arrange
		await using EndpointLeaseOpenerRig rig = new();
		await (await rig.OpenAsync(Reused(rig))).DisposeAsync();

		// Act
		await using DeviceEndpointLease other = await rig.OpenAsync(Reused(rig, credentials: new DeviceCredentials { Token = "token-two" }) with { Reuse = reuse });

		// Assert
		Assert.Equal(2, rig.Echo.Connects.Count);
		Assert.Equal(1, rig.Echo.Connections[0].Disposals);
		Assert.Equal(1, rig.Leases.Releases);
		Assert.Equal(0, rig.Echo.Connections[1].Disposals);
	}

	/// <summary>
	/// Verifies that a connection that comes back while a caller waits for its slot is closed, so the caller gets the slot.
	/// </summary>
	/// <returns>A task that completes when the test has run.</returns>
	[Fact]
	public async Task DisposeAsync_WhileACallerWaitsForTheSlot_ClosesInsteadOfPooling()
	{
		// Arrange
		await using EndpointLeaseOpenerRig rig = new();
		rig.Options.SessionAcquireTimeout = TimeSpan.FromSeconds(30);
		DeviceEndpointLease held = await rig.OpenAsync(Reused(rig));
		Task<DeviceEndpointLease> waiting = rig.OpenAsync(Reused(rig, credentials: new DeviceCredentials { Token = "token-two" }));
		await UntilAsync(() => rig.Leases.Requests.Count == 2);

		// Act
		await held.DisposeAsync();
		await using DeviceEndpointLease granted = await waiting;

		// Assert
		Assert.Equal(1, rig.Echo.Connections[0].Disposals);
		Assert.Equal(0, rig.Telemetry.HealthCounters.EndpointPoolCounts().Idle);
		Assert.Equal(1, rig.Telemetry.HealthCounters.EndpointPoolCounts().Discards);
	}

	/// <summary>
	/// Verifies that the pool keeps closing what comes back while another caller still waits, after one of two waiting callers was served.
	/// </summary>
	/// <returns>A task that completes when the test has run.</returns>
	[Fact]
	public async Task DisposeAsync_WhileASecondCallerStillWaits_ClosesInsteadOfPooling()
	{
		// Arrange
		await using EndpointLeaseOpenerRig rig = new();
		rig.Options.SessionAcquireTimeout = TimeSpan.FromSeconds(30);
		DeviceEndpointLease held = await rig.OpenAsync(Reused(rig));
		Task<DeviceEndpointLease> second = rig.OpenAsync(Reused(rig, credentials: new DeviceCredentials { Token = "token-two" }));
		await UntilAsync(() => rig.Leases.Requests.Count == 2);
		Task<DeviceEndpointLease> third = rig.OpenAsync(Reused(rig, credentials: new DeviceCredentials { Token = "token-three" }));
		await UntilAsync(() => rig.Leases.Requests.Count == 3);

		// Act
		await held.DisposeAsync();
		await (await second).DisposeAsync();
		await using DeviceEndpointLease last = await third;

		// Assert
		Assert.Equal(1, rig.Echo.Connections[0].Disposals);
		Assert.Equal(1, rig.Echo.Connections[1].Disposals);
		Assert.Equal(2, rig.Telemetry.HealthCounters.EndpointPoolCounts().Discards);
	}

	/// <summary>
	/// Verifies that an open connection is closed and its slot given back once, however often it is disposed.
	/// </summary>
	/// <returns>A task that completes when the test has run.</returns>
	[Fact]
	public async Task DisposeAsync_OfAnOpenConnectionTwice_ReleasesOnce()
	{
		// Arrange
		await using EndpointLeaseOpenerRig rig = new();
		LoopbackEchoConnection connection = new(rig.Echo);
		int releases = 0;
		BoundedCloser closer = new(TimeSpan.FromSeconds(30), null, null, "h.example.com", 7, "linux");
		LeaseCapabilities capabilities = new(rig.Capabilities, "linux", LoopbackEchoEndpoint.Descriptor().ToTransportDescriptor(), InertDeviceTransport.Instance, closer);
		EndpointSession session = new(connection, new DeviceEndpointInfo(), capabilities, closer, () =>
		{
			releases++;
			return ValueTask.CompletedTask;
		});

		// Act
		await session.DisposeAsync();
		await session.DisposeAsync();

		// Assert
		Assert.Equal(1, connection.Disposals);
		Assert.Equal(1, releases);
	}

	/// <summary>
	/// Verifies that a connection that is idle for longer than the pool allows is closed by the sweep, which gives its slot back.
	/// </summary>
	/// <returns>A task that completes when the test has run.</returns>
	[Fact]
	public async Task Sweep_AfterTheIdleTimeout_ClosesTheConnectionAndGivesTheSlotBack()
	{
		// Arrange
		await using EndpointLeaseOpenerRig rig = new();
		rig.Pools.PoolIdleTimeout = TimeSpan.FromSeconds(10);
		await (await rig.OpenAsync(Reused(rig))).DisposeAsync();

		// Act
		rig.Time.Advance(TimeSpan.FromSeconds(5));
		int releasedEarly = rig.Leases.Releases;
		rig.Time.Advance(TimeSpan.FromSeconds(5));
		await UntilAsync(() => rig.Leases.Releases == 1);

		// Assert
		Assert.Equal(0, releasedEarly);
		Assert.Equal(1, rig.Echo.Connections[0].Disposals);
		Assert.Equal(1, rig.Telemetry.HealthCounters.EndpointPoolCounts().Evictions);
		Assert.Equal(0, rig.Telemetry.HealthCounters.EndpointPoolCounts().Idle);
	}

	/// <summary>
	/// Verifies that the idle time of a request replaces that of the pool options for its connection, longer or shorter, both for the sweep and for the next request.
	/// </summary>
	/// <param name="own">The idle time of the request in seconds.</param>
	/// <param name="pool">The idle time of the pool options in seconds.</param>
	/// <returns>A task that completes when the test has run.</returns>
	[Theory]
	[InlineData(300, 10)]
	[InlineData(4, 600)]
	public async Task Sweep_WithAnIdleTimeoutOfTheRequest_UsesThatOne(int own, int pool)
	{
		// Arrange
		await using EndpointLeaseOpenerRig rig = new();
		rig.Pools.PoolIdleTimeout = TimeSpan.FromSeconds(pool);
		DeviceEndpointRequest request = Reused(rig) with { IdleTimeout = TimeSpan.FromSeconds(own) };
		await (await rig.OpenAsync(request)).DisposeAsync();

		// Act
		rig.Time.Advance(TimeSpan.FromSeconds(own - 1));
		int releasedEarly = rig.Leases.Releases;
		await (await rig.OpenAsync(request)).DisposeAsync();
		// The sweep lags by at most its period, which is half the idle time and at most 30 seconds.
		rig.Time.Advance(TimeSpan.FromSeconds(own * 2));
		await UntilAsync(() => rig.Leases.Releases == 1);

		// Assert
		Assert.Equal(0, releasedEarly);
		Assert.Single(rig.Echo.Connects);
		Assert.Equal(1, rig.Echo.Connections[0].Disposals);
	}

	/// <summary>
	/// Verifies that the idle time is that of the request at hand: a shorter one than the connection was pooled with does not serve it once it has passed.
	/// </summary>
	/// <returns>A task that completes when the test has run.</returns>
	[Fact]
	public async Task OpenAsync_WithAShorterIdleTimeoutThanBefore_ConnectsAnew()
	{
		// Arrange
		await using EndpointLeaseOpenerRig rig = new();
		await (await rig.OpenAsync(Reused(rig) with { IdleTimeout = TimeSpan.FromHours(1) })).DisposeAsync();
		rig.Time.Advance(TimeSpan.FromSeconds(20));

		// Act
		await using DeviceEndpointLease second = await rig.OpenAsync(Reused(rig) with { IdleTimeout = TimeSpan.FromSeconds(10) });

		// Assert
		Assert.Equal(2, rig.Echo.Connects.Count);
	}

	/// <summary>
	/// Verifies that an idle connection whose lease is lost is closed and not served.
	/// </summary>
	/// <returns>A task that completes when the test has run.</returns>
	[Fact]
	public async Task OpenAsync_AfterAnIdleLeaseWasLost_ConnectsAnew()
	{
		// Arrange
		await using EndpointLeaseOpenerRig rig = new();
		LosableLeaseCoordinator coordinator = new(new InProcessDeviceLeaseCoordinator(rig.Time));
		rig.Coordinator = coordinator;
		await (await rig.OpenAsync(Reused(rig))).DisposeAsync();

		// Act
		coordinator.Lose();
		await UntilAsync(() => rig.Echo.Connections[0].Disposals == 1);
		await using DeviceEndpointLease next = await rig.OpenAsync(Reused(rig));

		// Assert
		Assert.Equal(2, rig.Echo.Connects.Count);
		Assert.Same(rig.Echo.Connections[1], next.Connection<LoopbackEchoConnection>());
	}

	/// <summary>
	/// Verifies that a lease that was lost while a caller held it, and a lease that an operation failed on, are not returned to the pool.
	/// </summary>
	/// <param name="what">What happened to the lease.</param>
	/// <returns>A task that completes when the test has run.</returns>
	[Theory]
	[InlineData("lost")]
	[InlineData("failed")]
	public async Task DisposeAsync_OfALeaseThatIsNotGood_DoesNotPoolIt(string what)
	{
		// Arrange
		await using EndpointLeaseOpenerRig rig = new();
		LosableLeaseCoordinator coordinator = new(new InProcessDeviceLeaseCoordinator(rig.Time));
		rig.Coordinator = coordinator;
		DeviceEndpointLease lease = await rig.OpenAsync(Reused(rig));

		// Act
		if (what == "lost")
		{
			coordinator.Lose();
		}
		else
		{
			lease.NoteFailure();
		}

		await lease.DisposeAsync();
		await using DeviceEndpointLease next = await rig.OpenAsync(Reused(rig));

		// Assert
		Assert.Equal(1, rig.Echo.Connections[0].Disposals);
		Assert.Equal(2, rig.Echo.Connects.Count);
	}

	/// <summary>
	/// Verifies that an idle connection whose carrier is dead is closed and not served.
	/// </summary>
	/// <returns>A task that completes when the test has run.</returns>
	[Fact]
	public async Task OpenAsync_WhenTheCarrierOfAnIdleConnectionIsDead_ConnectsAnew()
	{
		// Arrange
		await using EndpointLeaseOpenerRig rig = new();
		DeviceEndpointDescriptor carried = new() { Key = "echo", DefaultPort = 830, Carrier = EndpointCarrier.Channel, CarrierService = "echo", AcceptedSecrets = TransportSecretKinds.Password };
		DeviceEndpointRequest request = Reused(rig, carried, new DeviceCredentials("netops", "carrier-fake"));
		await (await rig.OpenAsync(request)).DisposeAsync();

		// Act
		rig.Echo.CarrierIsDead = true;
		await using DeviceEndpointLease next = await rig.OpenAsync(request);

		// Assert
		Assert.Equal(2, rig.Echo.Connects.Count);
		Assert.Equal(["connection", "transport"], rig.Echo.Closed);
	}

	/// <summary>
	/// Verifies that a request that does not ask for reuse is never pooled and never served from the pool.
	/// </summary>
	/// <returns>A task that completes when the test has run.</returns>
	[Fact]
	public async Task OpenAsync_WithoutReuse_NeitherTakesFromThePoolNorReturnsToIt()
	{
		// Arrange
		await using EndpointLeaseOpenerRig rig = new();
		rig.Pools.Capacity["echo"] = 2;
		await (await rig.OpenAsync(Reused(rig))).DisposeAsync();

		// Act
		await (await rig.OpenAsync(rig.Echo.Request())).DisposeAsync();

		// Assert
		Assert.Equal(2, rig.Echo.Connects.Count);
		Assert.Equal(0, rig.Echo.Connections[0].Disposals);
		Assert.Equal(1, rig.Echo.Connections[1].Disposals);
		Assert.Equal(1, rig.Telemetry.HealthCounters.EndpointPoolCounts().Idle);
	}

	/// <summary>
	/// Verifies that the disposal of the opener closes the idle connections without throwing, and that a lease that is given back afterwards is closed.
	/// </summary>
	/// <returns>A task that completes when the test has run.</returns>
	[Fact]
	public async Task DisposeAsync_OfTheOpener_ClosesEveryConnectionAndNeverThrows()
	{
		// Arrange
		await using EndpointLeaseOpenerRig rig = new();
		rig.Pools.Capacity["echo"] = 2;
		DeviceEndpointLease borrowed = await rig.OpenAsync(Reused(rig));
		await (await rig.OpenAsync(Reused(rig, credentials: new DeviceCredentials { Token = "token-two" }))).DisposeAsync();
		rig.Echo.OnClose = static () => throw new InvalidOperationException("close failed");

		// Act
		await rig.Opener.DisposeAsync();
		int releasedByTheOpener = rig.Leases.Releases;
		await borrowed.DisposeAsync();
		await rig.Opener.DisposeAsync();

		// The timer of a close is disposed just after the close is seen to have ended.
		await UntilAsync(() => rig.Time.LiveTimerCount == 0);

		// Assert
		Assert.Equal(1, releasedByTheOpener);
		Assert.Equal(2, rig.Leases.Releases);
		Assert.All(rig.Echo.Connections, static connection => Assert.Equal(1, connection.Disposals));
	}

	/// <summary>
	/// Verifies that the pool keeps a bounded number of idle connections and closes the oldest one for a new one.
	/// </summary>
	/// <returns>A task that completes when the test has run.</returns>
	[Fact]
	public async Task DisposeAsync_WhenThePoolIsFull_ClosesTheOldestConnection()
	{
		// Arrange
		await using EndpointLeaseOpenerRig rig = new();

		// Act
		for (int index = 0; index <= EndpointPool.MAX_IDLE; index++)
		{
			DeviceEndpointRequest request = Reused(rig);
			await (await rig.OpenAsync(request with { Target = request.Target with { Host = $"h{index}.example.com" } })).DisposeAsync();
		}

		// Assert
		Assert.Equal(EndpointPool.MAX_IDLE, rig.Telemetry.HealthCounters.EndpointPoolCounts().Idle);
		Assert.Equal(1, rig.Echo.Connections[0].Disposals);
		Assert.Equal(0, rig.Echo.Connections[1].Disposals);
	}

	/// <summary>
	/// Verifies that the key of the pool prints none of its parts, which include the fingerprint of the credentials.
	/// </summary>
	[Fact]
	public void ToString_OfThePoolKey_PrintsNoPart()
	{
		// Arrange
		EndpointPoolKey key = new("H.EXAMPLE.COM:7", "echo", "linux", "fingerprint-fake", "echo");

		// Act and Assert
		Assert.Equal("EndpointPoolKey { redacted }", key.ToString());
	}

	private static DeviceEndpointRequest Reused(EndpointLeaseOpenerRig rig, DeviceEndpointDescriptor? descriptor = null, DeviceCredentials? credentials = null) =>
		rig.Echo.Request(descriptor: descriptor, credentials: credentials) with { Reuse = true };

	private static async Task UntilAsync(Func<bool> condition)
	{
		using CancellationTokenSource deadline = CancellationTokenSource.CreateLinkedTokenSource(Ct);
		deadline.CancelAfter(TimeSpan.FromSeconds(30));
		while (!condition())
		{
			await Task.Delay(TimeSpan.FromMilliseconds(5), deadline.Token);
		}
	}
}
