// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Core;

/// <summary>
/// A <see cref="SessionPool"/> on a manual clock whose close can be hooked, so a test can make a close fail or wait, and can judge which sessions were closed.
/// </summary>
/// <remarks>
/// <para>
/// The pool closes a session the way the client does: the session first, then its device slot. The hook runs before that, and the session and its slot are released even when the hook throws, so a test that makes a close
/// fail leaves nothing open.
/// </para>
/// <para>
/// The sessions are scripted devices, opened through a device lease of the capacity and the wait that the test asks for. The transport of each session is kept, so a test can make the device answer or hang up.
/// </para>
/// </remarks>
internal sealed class SessionPoolRig : IAsyncDisposable
{
	private const string HOST = "device.example.com";

	private readonly Lock _gate = new();

	private readonly List<PooledSession> _closed = [];

	private readonly InProcessDeviceLeaseCoordinator _leases;

	/// <summary>Initializes a new instance of the <see cref="SessionPoolRig"/> class.</summary>
	/// <param name="beforeClose">Run before a session is closed; it may throw or wait. <see langword="null"/> for none. It can be set later through <see cref="BeforeClose"/>.</param>
	/// <param name="options">The options of the pool; <see langword="null"/> for a pool that is enabled and has the defaults.</param>
	public SessionPoolRig(Func<PooledSession, ValueTask>? beforeClose = null, SessionPoolOptions? options = null)
	{
		BeforeClose = beforeClose;
		Time = new ManualTimeProvider();
		Observer = new RecordingPoolObserver();
		_leases = new InProcessDeviceLeaseCoordinator(Time);
		Pool = new SessionPool(options ?? new SessionPoolOptions { Enabled = true }, Time, Observer, CloseAsync, Registry);
	}

	/// <summary>Gets the registry of idle connections that the pool is in.</summary>
	public IdleSessionRegistry Registry { get; } = new();

	/// <summary>Gets the coordinator that counts the slots of the sessions of the rig.</summary>
	public IDeviceLeaseCoordinator Leases => _leases;

	/// <summary>Gets the clock of the pool.</summary>
	public ManualTimeProvider Time { get; }

	/// <summary>Gets the observer the pool reports to.</summary>
	public RecordingPoolObserver Observer { get; }

	/// <summary>Gets the pool under test.</summary>
	public SessionPool Pool { get; }

	/// <summary>Gets the transport of every session the rig opened.</summary>
	public ConcurrentDictionary<DeviceSession, ScriptedDeviceTransport> Transports { get; } = new();

	/// <summary>Gets or sets what runs before a session is closed; it may throw or wait. <see langword="null"/> for none.</summary>
	public Func<PooledSession, ValueTask>? BeforeClose { get; set; }

	/// <summary>Gets a snapshot of the sessions that were closed, in order.</summary>
	public IReadOnlyList<PooledSession> Closed
	{
		get
		{
			lock (_gate)
			{
				return [.. _closed];
			}
		}
	}

	/// <summary>Opens a scripted session of the one device the rig knows through the pool, the way the client does: the device slot first, then the connection. The device has one slot, and the call does not wait for it.</summary>
	/// <param name="cancellationToken">A token to observe while waiting for the operation to complete.</param>
	/// <returns>The session; give it back with <see cref="SessionPool.ReleaseAsync"/>.</returns>
	public Task<PooledSession> AcquireAsync(CancellationToken cancellationToken) => AcquireAsync(HOST, capacity: 1, TimeSpan.Zero, cancellationToken);

	/// <summary>Opens a scripted session through the pool, the way the client does: the device slot first, then the connection.</summary>
	/// <param name="host">The host of the device; each host is a device of its own, with its own slots.</param>
	/// <param name="capacity">How many sessions the device allows at once.</param>
	/// <param name="wait">How long the call waits for a slot of the device; <see cref="Timeout.InfiniteTimeSpan"/> for no limit.</param>
	/// <param name="cancellationToken">A token to observe while waiting for the operation to complete.</param>
	/// <returns>The session; give it back with <see cref="SessionPool.ReleaseAsync"/>.</returns>
	public async Task<PooledSession> AcquireAsync(string host, int capacity, TimeSpan wait, CancellationToken cancellationToken)
	{
		DeviceConnectionOptions connection = new()
		{
			Host = host,
			DriverRegistry = AllDrivers.Registry,
			Port = 22,
			DeviceType = "cisco_ios",
			Transport = TransportDescriptor.ForSshLike(),
			Username = "netops",
			Password = TestSessions.PASSWORD,
			PrivilegedModeSecret = TestSessions.SECRET,
			TimeProvider = Time,
		};
		ResolvedDevice device = new(host, 22, "cisco_ios", TransportDescriptor.ForSshLike(), null, $"{host}:22");
		PoolKey key = Pool.KeyOf(device, connection);
		return await Pool.AcquireAsync(key, token => OpenFreshAsync(host, connection, capacity, wait, token), cancellationToken);
	}

	/// <inheritdoc/>
	public async ValueTask DisposeAsync() => await Pool.DisposeAsync();

	private async Task<(DeviceLease Lease, DeviceSession Session)> OpenFreshAsync(string host, DeviceConnectionOptions connection, int capacity, TimeSpan wait, CancellationToken cancellationToken)
	{
		DeviceLease lease = await _leases.AcquireAsync(new DeviceLeaseRequest { Key = $"{host}:22", Capacity = capacity, WaitTimeout = wait }, cancellationToken);
		try
		{
			CiscoIosScript device = new("router", startPrivileged: true);
			ScriptedDeviceTransport transport = device.Attach(Time);
			DeviceSession session = await DeviceSession.CreateAsync(transport, connection, cancellationToken);
			Transports[session] = transport;
			return (lease, session);
		}
		catch
		{
			await lease.DisposeAsync();
			throw;
		}
	}

	private async ValueTask CloseAsync(PooledSession pooled)
	{
		try
		{
			if (BeforeClose is { } hook)
			{
				await hook(pooled);
			}
		}
		finally
		{
			await pooled.Session.DisposeAsync();
			await pooled.Lease.DisposeAsync();
			lock (_gate)
			{
				_closed.Add(pooled);
			}
		}
	}
}
