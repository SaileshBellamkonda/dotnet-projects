// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Core.Connections;

/// <summary>
/// Tests of <see cref="SessionPool"/>: when a session goes back into the pool, when it is reused and when it is closed, how the device slot is held and released, and how the sweep and the disposal close what is idle.
/// </summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed partial class SessionPoolTests : IAsyncDisposable
{
	private const string HOST = "device.example.com";

	private readonly ManualTimeProvider _time = new();

	private readonly RecordingPoolObserver _observer = new();

	private readonly List<(PooledSession Session, ScriptedDeviceTransport Transport)> _closed = [];

	private readonly Dictionary<DeviceSession, ScriptedDeviceTransport> _transports = [];

	private readonly InProcessDeviceLeaseCoordinator _leases;

	private readonly SessionPool _pool;

	public SessionPoolTests()
	{
		_leases = new InProcessDeviceLeaseCoordinator(_time);
		_pool = NewPool(new SessionPoolOptions { Enabled = true });
	}

	private static CancellationToken Ct => TestSessions.Token;

	private static ResolvedDevice Device(string host = HOST) => new(host, 22, "cisco_ios", TransportDescriptor.ForSshLike(), null, $"{host}:22");

	private SessionPool NewPool(SessionPoolOptions options, TimeProvider? time = null) =>
		new(
			options,
			time ?? _time,
			_observer,
			async pooled =>
			{
				await pooled.Session.DisposeAsync();
				await pooled.Lease.DisposeAsync();
				_closed.Add((pooled, _transports[pooled.Session]));
			});

	private DeviceConnectionOptions Connection(string password = TestSessions.PASSWORD, string host = HOST) =>
		new()
		{
			Host = host,
			DriverRegistry = AllDrivers.Registry,
			Port = 22,
			DeviceType = "cisco_ios",
			Transport = TransportDescriptor.ForSshLike(),
			Username = "netops",
			Password = password,
			PrivilegedModeSecret = TestSessions.SECRET,
			TimeProvider = _time,
		};

	/// <summary>Opens a scripted session the way the client does: the device slot first, then the connection.</summary>
	private Func<CancellationToken, Task<(DeviceLease Lease, DeviceSession Session)>> Fresh(string password = TestSessions.PASSWORD, int capacity = 1, TimeSpan? wait = null, string host = HOST, Action<ScriptedDeviceTransport>? configure = null) =>
		async token =>
		{
			DeviceLease lease = await _leases.AcquireAsync(new DeviceLeaseRequest { Key = $"{host}:22", Capacity = capacity, WaitTimeout = wait ?? TimeSpan.Zero }, token);
			try
			{
				CiscoIosScript device = new("router", startPrivileged: true);
				ScriptedDeviceTransport transport = device.Attach(_time);
				configure?.Invoke(transport);
				DeviceSession session = await DeviceSession.CreateAsync(transport, Connection(password, host), token);
				_transports[session] = transport;
				return (lease, session);
			}
			catch
			{
				await lease.DisposeAsync();
				throw;
			}
		};

	private async Task<PooledSession> AcquireAsync(string password = TestSessions.PASSWORD, int capacity = 1, TimeSpan? wait = null, string host = HOST, Action<ScriptedDeviceTransport>? configure = null)
	{
		PoolKey key = _pool.KeyOf(Device(host), Connection(password, host));
		return await _pool.AcquireAsync(key, Fresh(password, capacity, wait, host, configure), Ct);
	}

	/// <inheritdoc/>
	public async ValueTask DisposeAsync() => await _pool.DisposeAsync();

	/// <summary>
	/// Verifies that an empty pool opens a new session with the delegate of the caller, counts a miss, and holds the session for the call.
	/// </summary>
	[Fact]
	public async Task AcquireAsync_OnAnEmptyPool_OpensASessionAndCountsAMiss()
	{
		// Arrange
		// Act
		PooledSession pooled = await AcquireAsync();

		// Assert
		Assert.True(pooled.Session.IsAlive);
		Assert.Equal(1, _observer.Misses);
		Assert.Equal(0, _observer.Hits);
		Assert.Equal(1, _observer.InUse);
		Assert.Equal(0, _pool.IdleCount);
		await _pool.ReleaseAsync(pooled, succeeded: false);
	}

	/// <summary>
	/// Verifies that a session that comes back from a call that ended well is pooled, with its device slot held, and that the next call takes the same session after a health check.
	/// </summary>
	[Fact]
	public async Task ReleaseAsync_WhenTheCallSucceeded_PoolsTheSessionAndTheNextCallReusesIt()
	{
		// Arrange
		PooledSession first = await AcquireAsync();
		ScriptedDeviceTransport transport = _transports[first.Session];
		int writesBefore = transport.Writes.Count;

		// Act
		await _pool.ReleaseAsync(first, succeeded: true);
		int idleAfterRelease = _pool.IdleCount;
		PooledSession second = await AcquireAsync();

		// Assert
		Assert.Equal(1, idleAfterRelease);
		Assert.Same(first, second);
		Assert.Equal(1, _observer.Hits);
		Assert.Equal(1, _observer.Misses);
		Assert.Equal("\n", transport.Writes[writesBefore]);
		Assert.Equal(0, _pool.IdleCount);
		Assert.Equal(1, _observer.InUse);
		Assert.Empty(_closed);
		await _pool.ReleaseAsync(second, succeeded: false);
	}

	/// <summary>
	/// Verifies that a pooled session counts against the limit of sessions of its device: a second connection to the device is refused while it sits in the pool, for the same credentials it is reused instead.
	/// </summary>
	[Fact]
	public async Task ReleaseAsync_KeepsTheDeviceSlotOfThePooledSession()
	{
		// Arrange
		PooledSession first = await AcquireAsync();
		await _pool.ReleaseAsync(first, succeeded: true);

		// Act
		DeviceLease? probe = null;
		DeviceBusyException busy = await Assert.ThrowsAsync<DeviceBusyException>(async () => probe = await _leases.AcquireAsync(new DeviceLeaseRequest { Key = $"{HOST}:22", Capacity = 1, WaitTimeout = TimeSpan.Zero }, Ct));

		// Assert
		Assert.Null(probe);
		Assert.NotNull(busy);
	}

	/// <summary>
	/// Verifies that a session that comes back from a call that failed is closed with its device slot released, and counted as discarded.
	/// </summary>
	[Fact]
	public async Task ReleaseAsync_WhenTheCallFailed_ClosesTheSessionAndReleasesTheSlot()
	{
		// Arrange
		PooledSession pooled = await AcquireAsync();

		// Act
		await _pool.ReleaseAsync(pooled, succeeded: false);

		// Assert
		Assert.Equal(0, _pool.IdleCount);
		Assert.Single(_closed);
		Assert.Equal(1, _observer.Discards);
		Assert.Equal(0, _observer.InUse);
		await using DeviceLease lease = await _leases.AcquireAsync(new DeviceLeaseRequest { Key = $"{HOST}:22", Capacity = 1, WaitTimeout = TimeSpan.Zero }, Ct);
	}

	/// <summary>
	/// Verifies that a session whose shell state is not known is closed, not pooled, although the call that used it ended well.
	/// </summary>
	[Fact]
	public async Task ReleaseAsync_WhenTheShellStateIsNotKnown_ClosesTheSession()
	{
		// Arrange
		PooledSession pooled = await AcquireAsync();
		pooled.Session.NoteOperationFailure(new TimeoutException());

		// Act
		await _pool.ReleaseAsync(pooled, succeeded: true);

		// Assert
		Assert.Single(_closed);
		Assert.Equal(0, _pool.IdleCount);
	}

	/// <summary>
	/// Verifies that a session that is in a configuration mode is closed, not pooled: the next caller would work in the candidate of the last.
	/// </summary>
	[Fact]
	public async Task ReleaseAsync_WhenTheSessionIsInConfigurationMode_ClosesTheSession()
	{
		// Arrange
		PooledSession pooled = await AcquireAsync();
		_ = await pooled.Session.EnterConfigModeAsync(cancellationToken: Ct);

		// Act
		await _pool.ReleaseAsync(pooled, succeeded: true);

		// Assert
		Assert.Single(_closed);
		Assert.Equal(0, _pool.IdleCount);
	}

	/// <summary>
	/// Verifies that a session that has lived longer than the maximum lifetime is closed when it comes back.
	/// </summary>
	[Fact]
	public async Task ReleaseAsync_WhenTheSessionIsOlderThanTheLifetime_ClosesTheSession()
	{
		// Arrange
		PooledSession pooled = await AcquireAsync();
		_time.Advance(TimeSpan.FromMinutes(16));

		// Act
		await _pool.ReleaseAsync(pooled, succeeded: true);

		// Assert
		Assert.Single(_closed);
		Assert.Equal(1, _observer.Discards);
	}

	/// <summary>
	/// Verifies that a session that is still young at the moment it comes back is pooled, and that a later call finds it too old and connects anew.
	/// </summary>
	[Fact]
	public async Task AcquireAsync_WhenThePooledSessionHasOutlivedTheLifetime_ClosesItAndConnectsAnew()
	{
		// Arrange
		SessionPool pool = NewPool(new SessionPoolOptions { Enabled = true, IdleTimeout = TimeSpan.FromMinutes(20), MaxLifetime = TimeSpan.FromMinutes(20) });
		PoolKey key = pool.KeyOf(Device(), Connection());
		PooledSession first = await pool.AcquireAsync(key, Fresh(), Ct);
		await pool.ReleaseAsync(first, succeeded: true);
		_time.Advance(TimeSpan.FromMinutes(21));

		// Act
		PooledSession second = await pool.AcquireAsync(key, Fresh(), Ct);

		// Assert
		Assert.NotSame(first, second);
		Assert.Contains(SessionPoolEviction.Lifetime, _observer.Evictions);
		Assert.Single(_closed);
		await pool.ReleaseAsync(second, succeeded: false);
		await pool.DisposeAsync();
	}

	/// <summary>
	/// Verifies that a session that does not answer the health check is closed, counted, and replaced by a new one.
	/// </summary>
	[Fact]
	public async Task AcquireAsync_WhenThePooledSessionDoesNotAnswer_ClosesItAndConnectsAnew()
	{
		// Arrange
		PooledSession first = await AcquireAsync();
		ScriptedDeviceTransport transport = _transports[first.Session];
		await _pool.ReleaseAsync(first, succeeded: true);
		transport.Responder = static _ => [];

		// Act
		PooledSession second = await AcquireAsync();

		// Assert
		Assert.NotSame(first, second);
		Assert.Equal(1, _observer.HealthFailures);
		Assert.Equal(0, _observer.Hits);
		Assert.Equal(2, _observer.Misses);
		Assert.Contains(SessionPoolEviction.HealthCheck, _observer.Evictions);
		Assert.Single(_closed);
		await _pool.ReleaseAsync(second, succeeded: false);
	}

	/// <summary>
	/// Verifies that the health check is bounded by one second of the clock of the pool.
	/// </summary>
	[Fact]
	public async Task AcquireAsync_WhenThePooledSessionDoesNotAnswer_GivesUpAfterAboutASecond()
	{
		// Arrange
		PooledSession first = await AcquireAsync();
		ScriptedDeviceTransport transport = _transports[first.Session];
		await _pool.ReleaseAsync(first, succeeded: true);
		transport.Responder = static _ => [];
		TimeSpan before = _time.Elapsed;

		// Act
		PooledSession second = await AcquireAsync();

		// Assert
		TimeSpan spent = _time.Elapsed - before;
		Assert.InRange(spent, TimeSpan.FromSeconds(1), TimeSpan.FromSeconds(3));
		await _pool.ReleaseAsync(second, succeeded: false);
	}

	/// <summary>
	/// Verifies that a session the device closed while it was idle is closed and replaced, without a health check.
	/// </summary>
	[Fact]
	public async Task AcquireAsync_WhenTheDeviceClosedTheIdleSession_ConnectsAnew()
	{
		// Arrange
		PooledSession first = await AcquireAsync();
		await _pool.ReleaseAsync(first, succeeded: true);
		_transports[first.Session].Close();

		// Act
		PooledSession second = await AcquireAsync();

		// Assert
		Assert.NotSame(first, second);
		Assert.Contains(SessionPoolEviction.Closed, _observer.Evictions);
		Assert.Equal(0, _observer.HealthFailures);
		await _pool.ReleaseAsync(second, succeeded: false);
	}

	/// <summary>
	/// Verifies that a call with other credentials never gets a session that logged in with someone else's, and that the idle session of the device is closed to give its slot to the new one.
	/// </summary>
	[Fact]
	public async Task AcquireAsync_WithOtherCredentials_ClosesTheIdleSessionOfTheDeviceAndConnectsAnew()
	{
		// Arrange
		PooledSession first = await AcquireAsync("first-password");
		await _pool.ReleaseAsync(first, succeeded: true);

		// Act
		PooledSession second = await AcquireAsync("second-password");

		// Assert
		Assert.NotSame(first, second);
		Assert.NotEqual(first.Key, second.Key);
		Assert.Contains(SessionPoolEviction.DeviceSlot, _observer.Evictions);
		Assert.Single(_closed);
		Assert.Equal(0, _pool.IdleCount);
		await _pool.ReleaseAsync(second, succeeded: false);
	}

	/// <summary>
	/// Verifies that the idle session of another device is left alone when a call needs a slot of this one.
	/// </summary>
	[Fact]
	public async Task AcquireAsync_ForAnotherDevice_LeavesTheIdleSessionAlone()
	{
		// Arrange
		PooledSession first = await AcquireAsync(host: "one.example.com");
		await _pool.ReleaseAsync(first, succeeded: true);

		// Act
		PooledSession second = await AcquireAsync(host: "two.example.com");

		// Assert
		Assert.Equal(1, _pool.IdleCount);
		Assert.Empty(_closed);
		await _pool.ReleaseAsync(second, succeeded: false);
	}

	/// <summary>
	/// Verifies that a session that comes back while another call waits for a slot of its device is closed and not pooled, so the waiting call gets the slot.
	/// </summary>
	[Fact]
	public async Task ReleaseAsync_WhileACallWaitsForTheSlot_ClosesTheSessionAndTheWaiterConnects()
	{
		// Arrange
		PooledSession holder = await AcquireAsync();
		Task<PooledSession> waiter = AcquireAsync(wait: TimeSpan.FromSeconds(30));
		Assert.False(waiter.IsCompleted);

		// Act
		await _pool.ReleaseAsync(holder, succeeded: true);
		PooledSession fresh = await waiter.WaitAsync(TimeSpan.FromSeconds(10), TestContext.Current.CancellationToken);

		// Assert
		Assert.NotSame(holder, fresh);
		Assert.Equal(1, _observer.Discards);
		Assert.Equal(0, _pool.IdleCount);
		await _pool.ReleaseAsync(fresh, succeeded: false);
	}

	/// <summary>
	/// Verifies that the pool keeps at most the configured number of idle sessions and closes the one that has been idle longest to make room.
	/// </summary>
	[Fact]
	public async Task ReleaseAsync_WhenThePoolIsFull_ClosesTheSessionThatHasBeenIdleLongest()
	{
		// Arrange
		SessionPool pool = NewPool(new SessionPoolOptions { Enabled = true, MaxIdleSessions = 2 });
		PooledSession a = await pool.AcquireAsync(pool.KeyOf(Device("a.example.com"), Connection(host: "a.example.com")), Fresh(host: "a.example.com"), Ct);
		PooledSession b = await pool.AcquireAsync(pool.KeyOf(Device("b.example.com"), Connection(host: "b.example.com")), Fresh(host: "b.example.com"), Ct);
		PooledSession c = await pool.AcquireAsync(pool.KeyOf(Device("c.example.com"), Connection(host: "c.example.com")), Fresh(host: "c.example.com"), Ct);

		// Act
		await pool.ReleaseAsync(a, succeeded: true);
		_time.Advance(TimeSpan.FromSeconds(1));
		await pool.ReleaseAsync(b, succeeded: true);
		_time.Advance(TimeSpan.FromSeconds(1));
		await pool.ReleaseAsync(c, succeeded: true);

		// Assert
		Assert.Equal(2, pool.IdleCount);
		Assert.Same(a, Assert.Single(_closed).Session);
		Assert.Contains(SessionPoolEviction.Capacity, _observer.Evictions);
		await pool.DisposeAsync();
	}
}
