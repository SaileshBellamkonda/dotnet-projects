// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using Microsoft.Extensions.Diagnostics.HealthChecks;

namespace GoldBull.NetTiller.Health;

/// <summary>
/// Tests of the health checks over the real pipeline: a client built by the container runs commands against scripted devices, and a real <c>HealthCheckService</c> reports what the counters saw. They cover the lease observer
/// wiring, the states a busy device, a failing credential domain and a lost lease produce, and the rule that no host, user, credential, device key or device text appears in any result.
/// </summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class NetTillerHealthEndToEndTests : IDisposable
{
	private const string OWNER = "GoldBull.NetTiller.Health.Tests";

	private const string HOST = "leak-host-4417.example.test";

	private const string USER = "leak-user-4417";

	private const string PASSWORD = "leak-pass-4417";

	private const string SECRET = "leak-enable-4417";

	private const string HOSTILE = "HOSTILE-DEVICE-TEXT-4417";

	private static readonly DeviceTarget _target = new(HOST);

	private static readonly string[] _markers = [HOST, USER, PASSWORD, SECRET, HOSTILE, "4417"];

	private readonly ManualTimeProvider _time = new();

	private readonly List<ServiceProvider> _providers = [];

	/// <inheritdoc/>
	public void Dispose()
	{
		foreach (ServiceProvider provider in _providers)
		{
			provider.Dispose();
		}
	}

	private static CancellationToken Ct => TestContext.Current.CancellationToken;

	private static void Domain(NetTillerOptions options)
	{
		options.DeviceType = "linux";
		options.Username = USER;
		options.Password = PASSWORD;
		options.SessionAcquireTimeout = TimeSpan.Zero;
	}

	private ScriptedTransportFactory Scripted() => new("ssh", _time)
	{
		ConfigureLinux = static shell => shell.Outputs["uname -r"] = [HOSTILE],
	};

	private ServiceProvider Build(Action<IServiceCollection> register)
	{
		ServiceCollection services = new();
		_ = services.AddSingleton<TimeProvider>(_time);
		_ = services.AddLogging();
		register(services);
		IHealthChecksBuilder checks = services.AddHealthChecks();
		foreach (HealthCheckRegistration registration in NetTillerHealthChecks.CreateRegistrations([null, "lab"]))
		{
			_ = checks.Add(registration);
		}

		ServiceProvider provider = services.BuildServiceProvider(new ServiceProviderOptions { ValidateOnBuild = true, ValidateScopes = true });
		_providers.Add(provider);
		return provider;
	}

	private ServiceProvider BuildDefault(ScriptedTransportFactory ssh, Action<IServiceCollection>? before = null, Action<IServiceCollection>? after = null) => Build(services =>
	{
		before?.Invoke(services);
		_ = services.AddNetTillerWithDefaultDrivers(Domain).UseCustomProtocol(OWNER, TransportDescriptor.ForSshLike(), ssh).ConfigureObservability(static observability => observability.AddHealthChecks());
		_ = services.AddNetTiller(Domain, "lab").UseCustomProtocol(OWNER, TransportDescriptor.ForSshLike(), ssh).ConfigureObservability(static observability => observability.AddHealthChecks());
		after?.Invoke(services);
	});

	/// <summary>Puts a coordinator in front of the one the container registered, so that the container hands out the coordinator of the test and the default one still does the work.</summary>
	private static void Decorate(IServiceCollection services, Func<IDeviceLeaseCoordinator, IDeviceLeaseCoordinator> wrap)
	{
		ServiceDescriptor original = services.Last(static descriptor => descriptor.ServiceType == typeof(IDeviceLeaseCoordinator) && descriptor.ImplementationFactory is not null);
		_ = services.Remove(original);
		_ = services.AddSingleton(provider => wrap((IDeviceLeaseCoordinator)original.ImplementationFactory!(provider)));
	}

	private static Task<HealthReport> ReportOf(ServiceProvider provider) => provider.GetRequiredService<HealthCheckService>().CheckHealthAsync(Ct);

	private static NetTillerHealthSnapshot SnapshotOf(ServiceProvider provider) => provider.GetRequiredService<NetTillerHealth>().GetSnapshot(TimeSpan.FromMinutes(5));

	private static string Flatten(HealthReport report) => string.Join(
		'\n',
		report.Entries.Select(static entry => string.Join(
			'|',
			entry.Key,
			entry.Value.Status,
			entry.Value.Description ?? string.Empty,
			entry.Value.Exception?.ToString() ?? string.Empty,
			string.Join(',', entry.Value.Tags),
			string.Join(';', entry.Value.Data.Select(static pair => $"{pair.Key}={pair.Value}")))));

	#region Wiring

	/// <summary>
	/// Verifies that the client built by the container counts its leases: one grant for one command, no slot held and no device in the table of held slots afterwards, and the success of the credential domain.
	/// </summary>
	[Fact]
	public async Task SendCommandAsync_CountsTheLeaseOfTheClient_AndTheSuccessOfTheDomain()
	{
		// Arrange
		using ServiceProvider provider = BuildDefault(Scripted());

		// Act
		_ = await provider.GetRequiredService<INetTillerClient>().SendCommandAsync(_target, "uname -r", cancellationToken: Ct);

		// Assert
		NetTillerLeaseCounts counts = SnapshotOf(provider).Leases;
		Assert.Equal(1, counts.Granted);
		Assert.Equal(0, counts.HeldSlots);
		Assert.Equal(0, counts.Devices);
		Assert.Contains("default", SnapshotOf(provider).LastSuccessByDomain.Keys);
		Assert.Equal(HealthStatus.Healthy, (await ReportOf(provider)).Status);
	}

	/// <summary>
	/// Verifies that a coordinator an application registered is observed too, and that the container still hands out the application's instance, not the wrapper.
	/// </summary>
	[Fact]
	public async Task AddNetTiller_WithAnotherCoordinator_CountsItsLeasesToo()
	{
		// Arrange
		CountingCoordinator? custom = null;
		using ServiceProvider provider = BuildDefault(Scripted(), after: services => Decorate(services, inner => custom = new CountingCoordinator(inner)));

		// Act
		_ = await provider.GetRequiredService<INetTillerClient>().SendCommandAsync(_target, "uname -r", cancellationToken: Ct);

		// Assert
		Assert.Same(custom, provider.GetRequiredService<IDeviceLeaseCoordinator>());
		Assert.Equal(1, custom!.Acquisitions);
		Assert.Equal(1, SnapshotOf(provider).Leases.Granted);
	}

	/// <summary>
	/// Verifies that the keyed credential domain's client is observed as well, since the coordinator and its counters are the process's.
	/// </summary>
	[Fact]
	public async Task SendCommandAsync_OfAKeyedDomain_CountsTheLeaseAndTheSuccessOfThatDomain()
	{
		// Arrange
		using ServiceProvider provider = BuildDefault(Scripted());

		// Act
		_ = await provider.GetRequiredKeyedService<INetTillerClient>("lab").SendCommandAsync(_target, "uname -r", cancellationToken: Ct);

		// Assert
		Assert.Equal(1, SnapshotOf(provider).Leases.Granted);
		Assert.Contains("lab", SnapshotOf(provider).LastSuccessByDomain.Keys);
		Assert.DoesNotContain("default", SnapshotOf(provider).LastSuccessByDomain.Keys);
	}

	#endregion

	#region States

	/// <summary>
	/// Verifies what a busy device looks like: while a session holds the only slot the report shows the held slot and the device at capacity, a caller who does not wait is a rejection that degrades the leases,
	/// and the credential domain is not failing, because a busy device is the limit working as designed.
	/// </summary>
	[Fact]
	public async Task WhileASessionIsHeld_ABusyCallerDegradesTheLeases_ButNotTheCredentialDomain()
	{
		// Arrange
		using ServiceProvider provider = BuildDefault(Scripted());
		INetTillerClient client = provider.GetRequiredService<INetTillerClient>();
		TaskCompletionSource entered = new(TaskCreationOptions.RunContinuationsAsynchronously);
		TaskCompletionSource release = new(TaskCreationOptions.RunContinuationsAsynchronously);
		Task<int> holder = client.ExecuteAsync(_target, async (_, _) =>
		{
			entered.SetResult();
			await release.Task;
			return 1;
		}, Ct);
		await entered.Task.WaitAsync(TimeSpan.FromSeconds(30), Ct);

		// Act
		_ = await Assert.ThrowsAsync<DeviceBusyException>(() => client.SendCommandAsync(_target, "uname -r", cancellationToken: Ct));
		HealthReport whileHeld = await ReportOf(provider);
		release.SetResult();
		_ = await holder;
		HealthReport afterwards = await ReportOf(provider);

		// Assert
		HealthReportEntry leases = whileHeld.Entries["nettiller-leases"];
		Assert.Equal(HealthStatus.Degraded, leases.Status);
		Assert.Equal(NetTillerLeaseHealthCheck.BUSY, leases.Description);
		Assert.Equal(1L, leases.Data["heldSlots"]);
		Assert.Equal(1L, leases.Data["devicesAtCapacity"]);
		Assert.Equal(1L, leases.Data["windowBusyRejections"]);
		Assert.Equal(HealthStatus.Healthy, whileHeld.Entries["nettiller-domain-default"].Status);
		Assert.Equal(HealthStatus.Healthy, whileHeld.Entries["nettiller-engine"].Status);
		Assert.Equal(0L, afterwards.Entries["nettiller-leases"].Data["heldSlots"]);
		Assert.Equal(1L, afterwards.Entries["nettiller-leases"].Data["granted"]);
	}

	/// <summary>
	/// Verifies the states of a credential domain whose devices cannot be reached: healthy for the first minutes, degraded once it has gone five minutes without a success while it fails, unhealthy after fifteen,
	/// healthy again at the first success, and the other domain is not touched.
	/// </summary>
	[Fact]
	public async Task WhenTheDevicesCannotBeReached_TheDomainGoesFromHealthyToDegradedToUnhealthy_AndRecovers()
	{
		// Arrange
		ScriptedTransportFactory ssh = Scripted();
		using ServiceProvider provider = BuildDefault(ssh);
		INetTillerClient client = provider.GetRequiredService<INetTillerClient>();
		ssh.FailNext(new DeviceConnectionException($"cannot reach {HOST}:22 as {USER}, {PASSWORD}, {SECRET}: {HOSTILE}"), times: 3);

		// Act
		_ = await Assert.ThrowsAsync<DeviceConnectionException>(() => client.SendCommandAsync(_target, "uname -r", cancellationToken: Ct));
		HealthReport first = await ReportOf(provider);
		_time.Advance(TimeSpan.FromMinutes(5));
		_ = await Assert.ThrowsAsync<DeviceConnectionException>(() => client.SendCommandAsync(_target, "uname -r", cancellationToken: Ct));
		HealthReport second = await ReportOf(provider);
		_time.Advance(TimeSpan.FromMinutes(10));
		_ = await Assert.ThrowsAsync<DeviceConnectionException>(() => client.SendCommandAsync(_target, "uname -r", cancellationToken: Ct));
		HealthReport third = await ReportOf(provider);
		_ = await client.SendCommandAsync(_target, "uname -r", cancellationToken: Ct);
		HealthReport recovered = await ReportOf(provider);

		// Assert
		Assert.Equal(HealthStatus.Healthy, first.Entries["nettiller-domain-default"].Status);
		Assert.Equal(HealthStatus.Degraded, second.Entries["nettiller-domain-default"].Status);
		Assert.Equal(HealthStatus.Unhealthy, third.Entries["nettiller-domain-default"].Status);
		Assert.Equal(HealthStatus.Unhealthy, third.Status);
		Assert.Equal(HealthStatus.Healthy, recovered.Entries["nettiller-domain-default"].Status);
		Assert.Equal(HealthStatus.Healthy, third.Entries["nettiller-domain-lab"].Status);
		Assert.Equal(HealthStatus.Healthy, third.Entries["nettiller-engine"].Status);
	}

	/// <summary>
	/// Verifies, with a real busy rejection, that the source of the container and the lease check read the window they are asked for: the rejection is in a window of ten minutes and no longer in the window of five that the
	/// check uses by default, and the totals keep it.
	/// </summary>
	[Fact]
	public async Task AfterABusyRejection_TheWindowDecidesWhetherTheLeasesStillSeeIt()
	{
		// Arrange
		using ServiceProvider provider = BuildDefault(Scripted());
		INetTillerClient client = provider.GetRequiredService<INetTillerClient>();
		TaskCompletionSource entered = new(TaskCreationOptions.RunContinuationsAsynchronously);
		TaskCompletionSource release = new(TaskCreationOptions.RunContinuationsAsynchronously);
		Task<int> holder = client.ExecuteAsync(_target, async (_, _) =>
		{
			entered.SetResult();
			await release.Task;
			return 1;
		}, Ct);
		await entered.Task.WaitAsync(TimeSpan.FromSeconds(30), Ct);
		_ = await Assert.ThrowsAsync<DeviceBusyException>(() => client.SendCommandAsync(_target, "uname -r", cancellationToken: Ct));
		release.SetResult();
		_ = await holder;
		IHealthSource source = provider.GetRequiredService<IHealthSource>();
		HealthReport recent = await ReportOf(provider);
		_time.Advance(TimeSpan.FromMinutes(6));

		// Act
		HealthReport later = await ReportOf(provider);
		NetTillerLeaseCounts fiveMinutes = source.Read(TimeSpan.FromMinutes(5)).Leases;
		NetTillerLeaseCounts tenMinutes = source.Read(TimeSpan.FromMinutes(10)).Leases;

		// Assert
		Assert.Equal(HealthStatus.Degraded, recent.Entries["nettiller-leases"].Status);
		Assert.Equal(HealthStatus.Healthy, later.Entries["nettiller-leases"].Status);
		Assert.Equal(0, fiveMinutes.BusyInWindow);
		Assert.Equal(1, tenMinutes.BusyInWindow);
		Assert.Equal(1, fiveMinutes.BusyRejections);
		Assert.Equal(1L, later.Entries["nettiller-leases"].Data["busyRejections"]);
		Assert.Equal(0L, later.Entries["nettiller-leases"].Data["windowBusyRejections"]);
	}

	/// <summary>
	/// Verifies that a lease the coordinator reports lost while a caller holds it degrades the leases, end to end through the container.
	/// </summary>
	[Fact]
	public async Task WhenTheCoordinatorLosesALease_TheLeasesAreDegraded()
	{
		// Arrange
		LosableCoordinator? coordinator = null;
		using ServiceProvider provider = BuildDefault(Scripted(), after: services => Decorate(services, inner => coordinator = new LosableCoordinator(inner)));
		INetTillerClient client = provider.GetRequiredService<INetTillerClient>();

		// Act
		_ = await client.ExecuteAsync(_target, async (_, _) =>
		{
			await coordinator!.LoseAllAsync();
			return 1;
		}, Ct);
		HealthReport report = await ReportOf(provider);

		// Assert
		HealthReportEntry leases = report.Entries["nettiller-leases"];
		Assert.Equal(HealthStatus.Degraded, leases.Status);
		Assert.Equal(NetTillerLeaseHealthCheck.LOST, leases.Description);
		Assert.Equal(1L, leases.Data["lostLeases"]);
	}

	#endregion

	#region No leak

	/// <summary>
	/// Verifies, for every path that can carry a string, that nothing a caller or a device supplied reaches a result: a command whose output is hostile, a connection that fails with a message holding the host, the user, the
	/// password, the secret and device text, a busy device whose message holds the key of the device, and a lease that is lost. The scan covers the name, the status, the description, the exception, the tags and every key and
	/// value of the data of every check, and the data holds counts and flags only.
	/// </summary>
	[Fact]
	public async Task NoHostUserCredentialOrDeviceTextReachesAnyResult()
	{
		// Arrange
		ScriptedTransportFactory ssh = Scripted();
		LosableCoordinator? coordinator = null;
		bool overlay = false;
		using ServiceProvider provider = BuildDefault(
			ssh,
			services =>
			{
				// No scripted device abandons a close or fails a pooled session on its own, so the real snapshot is changed for those numbers once the traffic is done.
				_ = services.AddSingleton<IHealthSource>(provider => new OverlayHealthSource(
					provider.GetRequiredService<NetTillerHealth>(),
					snapshot => overlay
						? snapshot with { AbandonedCloses = 12, AbandonedClosesWithin = 12, PoolFailuresWithin = 12, Pool = snapshot.Pool with { HealthCheckFailures = 12 } }
						: snapshot));
			},
			services => Decorate(services, inner => coordinator = new LosableCoordinator(inner)));
		INetTillerClient client = provider.GetRequiredService<INetTillerClient>();
		List<string> scans = [];

		// Act
		_ = await client.SendCommandAsync(_target, "uname -r", cancellationToken: Ct);
		scans.Add(Flatten(await ReportOf(provider)));

		ssh.FailNext(new DeviceConnectionException($"cannot reach {HOST}:22 as {USER}, {PASSWORD}, {SECRET}: {HOSTILE}"));
		_ = await Assert.ThrowsAsync<DeviceConnectionException>(() => client.SendCommandAsync(_target, "uname -r", cancellationToken: Ct));
		_time.Advance(TimeSpan.FromMinutes(20));
		ssh.FailNext(new DeviceAuthenticationException($"{USER} rejected at {HOST} with {PASSWORD}: {HOSTILE}"));
		_ = await Assert.ThrowsAsync<DeviceAuthenticationException>(() => client.SendCommandAsync(_target, "uname -r", cancellationToken: Ct));
		scans.Add(Flatten(await ReportOf(provider)));

		TaskCompletionSource entered = new(TaskCreationOptions.RunContinuationsAsynchronously);
		TaskCompletionSource release = new(TaskCreationOptions.RunContinuationsAsynchronously);
		Task<int> holder = client.ExecuteAsync(_target, async (_, _) =>
		{
			entered.SetResult();
			await release.Task;
			await coordinator!.LoseAllAsync();
			return 1;
		}, Ct);
		await entered.Task.WaitAsync(TimeSpan.FromSeconds(30), Ct);
		DeviceBusyException busy = await Assert.ThrowsAsync<DeviceBusyException>(() => client.SendCommandAsync(_target, "uname -r", cancellationToken: Ct));
		scans.Add(Flatten(await ReportOf(provider)));
		release.SetResult();
		_ = await holder;
		overlay = true;

		HealthReport last = await ReportOf(provider);
		scans.Add(Flatten(last));

		// Assert
		Assert.Contains(HOST, busy.Message, StringComparison.Ordinal);
		foreach (string scan in scans)
		{
			foreach (string marker in _markers)
			{
				Assert.DoesNotContain(marker, scan, StringComparison.OrdinalIgnoreCase);
			}
		}

		Assert.Equal(HealthStatus.Unhealthy, last.Status);
		Assert.All(last.Entries.Values, static entry =>
		{
			Assert.Null(entry.Exception);
			Assert.All(entry.Data.Values, static value => Assert.True(value is long or bool, $"A data value of type {value.GetType().Name} is not a count or a flag."));
		});
	}

	#endregion

	private sealed class CountingCoordinator(IDeviceLeaseCoordinator inner) : IDeviceLeaseCoordinator
	{
		private int _acquisitions;

		public int Acquisitions => Volatile.Read(ref _acquisitions);

		public ValueTask<DeviceLease> AcquireAsync(DeviceLeaseRequest request, CancellationToken cancellationToken = default)
		{
			_ = Interlocked.Increment(ref _acquisitions);
			return inner.AcquireAsync(request, cancellationToken);
		}
	}

	private sealed class LosableCoordinator(IDeviceLeaseCoordinator inner) : IDeviceLeaseCoordinator
	{
		private readonly List<CancellationTokenSource> _sources = [];

		public async ValueTask<DeviceLease> AcquireAsync(DeviceLeaseRequest request, CancellationToken cancellationToken = default)
		{
			DeviceLease lease = await inner.AcquireAsync(request, cancellationToken);
			CancellationTokenSource source = new();
			lock (_sources)
			{
				_sources.Add(source);
			}

			return new DeviceLease(lease.Key, lease.Slots, lease.FenceToken, lease.DisposeAsync, source.Token);
		}

		public async Task LoseAllAsync()
		{
			CancellationTokenSource[] all;
			lock (_sources)
			{
				all = [.. _sources];
			}

			foreach (CancellationTokenSource source in all)
			{
				await source.CancelAsync();
			}
		}
	}
}
