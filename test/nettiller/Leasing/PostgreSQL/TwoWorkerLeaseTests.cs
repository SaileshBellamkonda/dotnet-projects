// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using GoldBull.NetTiller.Drivers;
using GoldBull.NetTiller.Testing;

namespace GoldBull.NetTiller.Leasing.PostgreSQL;

/// <summary>
/// Two workers that share a database share the session limit of a device. Each worker is a service provider of its own with a data source of its own, as two processes are; the device is the in-memory device of the test
/// support package, on a clock of its own, while the workers and the database run on real time.
/// </summary>
/// <param name="fixture">The shared container fixture, injected by xUnit via <see cref="NetTillerPostgreSqlCollection"/>.</param>
[Collection(nameof(NetTillerPostgreSqlCollection))]
[Trait("Category", "Docker")]
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
[SuppressMessage("Maintainability", "CA1515:Consider making public types internal", Justification = "xUnit test class; must be public for test discovery.")]
public sealed class TwoWorkerLeaseTests(NetTillerPostgreSqlContainerFixture fixture)
{
	private const string OWNER = "GoldBull.NetTiller.Leasing.PostgreSQL.Tests";

	// Long enough for any handover, so that only a lease that is never given back runs into it.
	private static readonly TimeSpan _patience = TimeSpan.FromMinutes(2);

	private static CancellationToken Ct => TestContext.Current.CancellationToken;

	// A device of its own for every test: the database of the collection keeps the leases of all of them.
	private static DeviceTarget NewTarget() => new($"sw-{Guid.NewGuid():N}.lab.test", DeviceType: "generic");

	/// <summary>
	/// Verifies that two workers that ask for sessions at once never have more open to one device than the limit, and do reach the limit.
	/// </summary>
	/// <returns>A task that completes when the test has run.</returns>
	[Fact]
	public async Task TwoWorkers_OpeningSessionsAtOnce_NeverHoldMoreThanTheDeviceAllows()
	{
		// Arrange
		CountingDevice device = new();
		await using Worker first = StartWorker(device, sessions: 2, wait: _patience);
		await using Worker second = StartWorker(device, sessions: 2, wait: _patience);
		DeviceTarget target = NewTarget();

		async Task SessionAsync(Worker worker)
		{
			await using DeviceSessionLease lease = await worker.Client.OpenAsync(target, cancellationToken: Ct);

			// No session ends before two were open together, so the limit is reached; then each stays long enough for a third to show up if the limit let it.
			await device.TwoOpen.WaitAsync(_patience, Ct);
			await Task.Delay(TimeSpan.FromMilliseconds(50), TimeProvider.System, Ct);
			_ = await lease.Session.SendCommandAsync("show clock", cancellationToken: Ct);
		}

		// Act
		await Task.WhenAll(Enumerable.Range(0, 20).Select(index => SessionAsync(index % 2 == 0 ? first : second)));

		// Assert
		Assert.Equal(20, device.Opened);
		Assert.Equal(2, device.MostOpen);
	}

	/// <summary>
	/// Verifies that a lease is kept while its holder renews it and, once the holder is cut off from the database, goes to the other worker with a higher fencing token, after which the first holder cannot use its session.
	/// </summary>
	/// <returns>A task that completes when the test has run.</returns>
	[Fact]
	public async Task AWorkerThatStopsRenewing_LosesItsLease_AndTheOtherWorkerTakesTheSlot()
	{
		// Arrange
		CountingDevice device = new();
		await using Worker first = StartWorker(device, sessions: 1, wait: TimeSpan.Zero);
		await using Worker second = StartWorker(device, sessions: 1, wait: TimeSpan.Zero);
		DeviceTarget target = NewTarget();
		await using DeviceSessionLease held = await first.Client.OpenAsync(target, new DeviceOpenOptions { LeaseTtl = TimeSpan.FromSeconds(2) }, Ct);

		// The heartbeat keeps the lease for longer than its term, so the other worker finds the device busy.
		await Task.Delay(TimeSpan.FromSeconds(3), TimeProvider.System, Ct);
		_ = await Assert.ThrowsAsync<DeviceBusyException>(() => second.Client.OpenAsync(target, cancellationToken: Ct));
		Assert.False(held.LostToken.IsCancellationRequested);

		// Act: the first worker is cut off from the database, so no renewal of its lease reaches it any more.
		await first.DataSource.DisposeAsync();
		await using DeviceSessionLease taken = await OpenWhenFreeAsync(second.Client, target);
		await CancelledAsync(held.LostToken).WaitAsync(_patience, Ct);

		// Assert: a session is opened to change a device, so it fails closed: the holder cannot use it any more.
		_ = Assert.Throws<DeviceConnectionException>(() => held.Session);
		Assert.True(taken.FenceToken > held.FenceToken);
		_ = await taken.Session.SendCommandAsync("show clock", cancellationToken: Ct);
	}

	// Asks until the device is free, at most for the patience of the test.
	private static async Task<DeviceSessionLease> OpenWhenFreeAsync(INetTillerDeviceClient client, DeviceTarget target)
	{
		long started = TimeProvider.System.GetTimestamp();
		while (true)
		{
			try
			{
				return await client.OpenAsync(target, cancellationToken: Ct).ConfigureAwait(false);
			}
			catch (DeviceBusyException) when (TimeProvider.System.GetElapsedTime(started) < _patience)
			{
				await Task.Delay(TimeSpan.FromMilliseconds(50), TimeProvider.System, Ct).ConfigureAwait(false);
			}
		}
	}

	private static async Task CancelledAsync(CancellationToken token)
	{
		TaskCompletionSource cancelled = new(TaskCreationOptions.RunContinuationsAsynchronously);
		await using ConfiguredAsyncDisposable registration = token.Register(() => cancelled.TrySetResult()).ConfigureAwait(false);
		await cancelled.Task.ConfigureAwait(false);
	}

	[SuppressMessage("Reliability", "CA2000:Dispose objects before losing scope", Justification = "The worker owns the data source and the provider and disposes both.")]
	private Worker StartWorker(CountingDevice device, int sessions, TimeSpan wait)
	{
		NpgsqlDataSource dataSource = NpgsqlDataSource.Create(fixture.ConnectionString);
		ServiceCollection services = new();
		_ = services.AddSingleton(dataSource);
		_ = services
			.AddNetTillerWithDefaultDrivers(options =>
			{
				options.MaxConcurrentSessionsPerDevice = sessions;
				options.SessionAcquireTimeout = wait;
			})
			.UseCustomProtocol(OWNER, FakeDeviceProtocol.Descriptor, device)
			.UsePostgreSqlLeaseStore();

		return new Worker(dataSource, services.BuildServiceProvider());
	}

	private sealed class Worker(NpgsqlDataSource dataSource, ServiceProvider provider) : IAsyncDisposable
	{
		public NpgsqlDataSource DataSource { get; } = dataSource;

		public INetTillerDeviceClient Client { get; } = provider.GetRequiredService<INetTillerDeviceClient>();

		public async ValueTask DisposeAsync()
		{
			await provider.DisposeAsync().ConfigureAwait(false);
			await DataSource.DisposeAsync().ConfigureAwait(false);
		}
	}

	/// <summary>One in-memory device that both workers connect to, and the count of the connections that are open on it.</summary>
	private sealed class CountingDevice : IDeviceTransportFactory
	{
		private readonly InMemoryDevice _device = new("sw");

		private readonly Lock _sync = new();

		private readonly TaskCompletionSource _twoOpen = new(TaskCreationOptions.RunContinuationsAsynchronously);

		private int _open;

		public string Name => FakeDeviceProtocol.KEY;

		public int Opened { get; private set; }

		public int MostOpen { get; private set; }

		public Task TwoOpen => _twoOpen.Task;

		[SuppressMessage("Reliability", "CA2000:Dispose objects before losing scope", Justification = "The session that receives the transport owns and disposes it.")]
		public ValueTask<IDeviceTransport> CreateAsync(DeviceTransportRequest request, CancellationToken cancellationToken = default)
		{
			// The device keeps a clock of its own, which it advances while the session waits for it.
			Connection connection = new(this, _device.Attach(new ManualTimeProvider()));
			lock (_sync)
			{
				Opened++;
				MostOpen = Math.Max(MostOpen, ++_open);
				if (_open >= 2)
				{
					_ = _twoOpen.TrySetResult();
				}
			}

			return ValueTask.FromResult<IDeviceTransport>(connection);
		}

		private void Closed()
		{
			lock (_sync)
			{
				_open--;
			}
		}

		private sealed class Connection(CountingDevice owner, IDeviceTransport inner) : IDeviceTransport
		{
			private int _disposed;

			public bool IsAlive => inner.IsAlive;

			public ValueTask WriteAsync(string data, CancellationToken cancellationToken = default) => inner.WriteAsync(data, cancellationToken);

			public string ReadAvailable() => inner.ReadAvailable();

			public ValueTask<bool> WaitForDataAsync(TimeSpan timeout, CancellationToken cancellationToken = default) => inner.WaitForDataAsync(timeout, cancellationToken);

			public async ValueTask DisposeAsync()
			{
				if (Interlocked.Exchange(ref _disposed, 1) == 0)
				{
					await inner.DisposeAsync().ConfigureAwait(false);
					owner.Closed();
				}
			}
		}
	}
}
