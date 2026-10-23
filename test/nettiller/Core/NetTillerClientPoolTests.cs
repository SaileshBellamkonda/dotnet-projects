// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Diagnostics.Metrics;

using Microsoft.Extensions.Configuration;

namespace GoldBull.NetTiller.Core;

/// <summary>
/// Tests of the session pool as a <see cref="NetTillerClient"/> uses it: it does not exist unless it is switched on, it keeps the session of a command between calls, it holds the device slot of the sessions it keeps, it
/// closes them when the client is disposed, and it feeds the metrics and the counters of the health.
/// </summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class NetTillerClientPoolTests : IDisposable
{
	private const string OWNER = "GoldBull.NetTiller.Core.Tests";

	private static readonly TimeSpan _second = TimeSpan.FromSeconds(1);

	private readonly TelemetryMeterFactory _meters = new();

	private readonly ManualTimeProvider _time = new();

	private readonly List<ServiceProvider> _providers = [];

	private static CancellationToken Ct => TestContext.Current.CancellationToken;

	private static DeviceTarget Target => ClientRig.Target;

	/// <inheritdoc/>
	public void Dispose()
	{
		foreach (ServiceProvider provider in _providers)
		{
			provider.Dispose();
		}

		_meters.Dispose();
	}

	private static void Pooled(NetTillerOptions options)
	{
		options.SessionPoolEnabled = true;
		options.SessionPoolIdleTimeout = TimeSpan.FromSeconds(10);
		options.SessionPoolMaxLifetime = TimeSpan.FromMinutes(5);
	}

	private ServiceProvider Build(Action<NetTillerOptions> configure, ScriptedTransportFactory ssh)
	{
		ServiceCollection services = new();
		_ = services.AddSingleton<TimeProvider>(_time);
		_ = services.AddSingleton<IMeterFactory>(_meters);
		_ = services.AddSingleton<IConfiguration>(new ConfigurationBuilder().Build());
		_ = services.AddNetTillerWithDefaultDrivers(options =>
		{
			options.DeviceType = "linux";
			options.Username = "netops";
			options.Password = TestSessions.PASSWORD;
			options.SessionAcquireTimeout = TimeSpan.Zero;
			configure(options);
		}).UseCustomProtocol(OWNER, TransportDescriptor.ForSshLike(), ssh);
		ServiceProvider provider = services.BuildServiceProvider(new ServiceProviderOptions { ValidateOnBuild = true, ValidateScopes = true });
		_providers.Add(provider);
		return provider;
	}

	/// <summary>Lets the work that runs on the thread pool, such as the close of a session, finish.</summary>
	private static async Task SettleAsync(Func<bool> done)
	{
		for (int spin = 0; spin < 100_000 && !done(); spin++)
		{
			await Task.Yield();
		}

		Assert.True(done(), "The work did not finish.");
	}

	// ---------------------------------------------------------------- off by default

	/// <summary>
	/// Verifies that the default registration never constructs a pool: the client has none, no timer runs after calls, a call opens, runs and closes its session as before, and none of the pool instruments records.
	/// </summary>
	[Fact]
	public async Task AddNetTiller_WithTheDefaultOptions_NeverConstructsAPool()
	{
		// Arrange
		using MeterObservation observation = MeterObservation.Of(_meters);
		ScriptedTransportFactory ssh = new("ssh", _time) { ConfigureLinux = static shell => shell.Outputs["uname -r"] = ["6.8.0-generic"] };
		ServiceProvider provider = Build(static _ => { }, ssh);
		NetTillerClient client = Assert.IsType<NetTillerClient>(provider.GetRequiredService<INetTillerClient>());

		// Act
		_ = await client.SendCommandAsync(Target, "uname -r", cancellationToken: Ct);
		_ = await client.SendCommandsAsync(Target, ["uname -r"], cancellationToken: Ct);

		// Assert
		Assert.False(client.HasPool);
		Assert.Equal(0, _time.LiveTimerCount);
		Assert.Equal(2, ssh.Transports.Count);
		Assert.All(ssh.Scripts, static script => Assert.True(script.LoggedOut));
		Assert.Equal(default, provider.GetRequiredService<NetTillerTelemetry>().HealthCounters.PoolCounts());
		foreach (string name in (string[])[NetTillerTelemetryNames.METRIC_POOL_HITS, NetTillerTelemetryNames.METRIC_POOL_MISSES, NetTillerTelemetryNames.METRIC_POOL_EVICTIONS, NetTillerTelemetryNames.METRIC_POOL_DISCARDS])
		{
			Assert.Empty(observation.Of(name));
		}
	}

	/// <summary>
	/// Verifies that the pool exists only when the options switch it on.
	/// </summary>
	[Fact]
	public void AddNetTiller_WithThePoolEnabled_ConstructsAPool()
	{
		// Arrange
		ScriptedTransportFactory ssh = new("ssh", _time);
		ServiceProvider provider = Build(static o => o.SessionPoolEnabled = true, ssh);

		// Act
		NetTillerClient client = Assert.IsType<NetTillerClient>(provider.GetRequiredService<INetTillerClient>());

		// Assert
		Assert.True(client.HasPool);
		Assert.Equal(0, _time.LiveTimerCount);
	}

	/// <summary>
	/// Verifies that a client without a pool closes the session of every call and releases the slot, with no timer left, so the off path is the plain open-run-close one.
	/// </summary>
	[Fact]
	public async Task SendCommandAsync_WithoutAPool_ClosesTheSessionOfEveryCall()
	{
		// Arrange
		using ClientRig rig = new();

		// Act
		_ = await rig.Client.SendCommandAsync(Target, "uname -r", cancellationToken: Ct);
		_ = await rig.Client.SendCommandAsync(Target, "uname -r", cancellationToken: Ct);

		// Assert
		Assert.False(rig.Client.HasPool);
		Assert.Equal(2, rig.Transports.Requests.Count);
		Assert.Equal(2, rig.Leases.Releases);
		Assert.Equal(0, rig.Time.LiveTimerCount);
	}

	// ---------------------------------------------------------------- reuse

	/// <summary>
	/// Verifies that the second call for the same device and credentials takes the session of the first: one connection, the same output, and the device slot still held while the session waits.
	/// </summary>
	[Fact]
	public async Task SendCommandAsync_WithThePool_ReusesTheSessionOfThePreviousCall()
	{
		// Arrange
		using ClientRig rig = new(Pooled);

		// Act
		CommandResult first = await rig.Client.SendCommandAsync(Target, "uname -r", cancellationToken: Ct);
		CommandResult second = await rig.Client.SendCommandAsync(Target, "uname -r", cancellationToken: Ct);

		// Assert
		Assert.Equal("6.8.0-generic", first.Output);
		Assert.Equal("6.8.0-generic", second.Output);
		Assert.Single(rig.Transports.Requests);
		Assert.Single(rig.Leases.Requests);
		Assert.Equal(0, rig.Leases.Releases);
		Assert.Equal(1, rig.InProcess!.TrackedKeyCount);
		Assert.False(rig.Transports.Scripts[0].LoggedOut);
	}

	/// <summary>
	/// Verifies that a batch of commands takes the pooled session too.
	/// </summary>
	[Fact]
	public async Task SendCommandsAsync_WithThePool_ReusesTheSessionOfThePreviousCall()
	{
		// Arrange
		using ClientRig rig = new(Pooled);
		_ = await rig.Client.SendCommandAsync(Target, "uname -r", cancellationToken: Ct);

		// Act
		IReadOnlyList<CommandResult> results = await rig.Client.SendCommandsAsync(Target, ["uname -r", "uname -r"], cancellationToken: Ct);

		// Assert
		Assert.Equal(2, results.Count);
		Assert.Single(rig.Transports.Requests);
	}

	/// <summary>
	/// Verifies that a configuration send that committed leaves its session at the base prompt, so the session is pooled and the next send takes it.
	/// </summary>
	[Fact]
	public async Task SendConfigAsync_WithThePool_PoolsASessionThatLeftConfigurationMode()
	{
		// Arrange
		CandidateDevice device = new(_time);
		FakeDeviceSessionFactory factory = new(_ => device.Attach());
		using ClientRig rig = new(
			static options =>
			{
				options.DeviceType = "candidate_test";
				Pooled(options);
			},
			registry: DescriptorDriver.RegistryOf(CandidateDescriptors.Base()),
			sessions: factory,
			time: _time);

		// Act
		_ = await rig.Client.SendConfigAsync(Target, ["set a"], new ConfigOptions { CommitAfter = true }, Ct);
		_ = await rig.Client.SendConfigAsync(Target, ["set b"], new ConfigOptions { CommitAfter = true }, Ct);

		// Assert
		Assert.Single(factory.Connections);
		Assert.Equal(["set a", "set b"], device.Running);
		Assert.Equal(1, rig.Telemetry.HealthCounters.PoolCounts().Hits);
	}

	/// <summary>
	/// Verifies that a caller-defined operation neither takes the pooled session of the command calls nor pools its own session.
	/// </summary>
	[Fact]
	public async Task ExecuteAsync_WithThePool_NeverUsesTheSessionOfTheCommandCalls()
	{
		// Arrange
		using ClientRig rig = new(o =>
		{
			Pooled(o);
			o.MaxConcurrentSessionsPerDevice = 2;
		});
		_ = await rig.Client.SendCommandAsync(Target, "uname -r", cancellationToken: Ct);

		// Act
		_ = await rig.Client.ExecuteAsync(Target, static (_, _) => Task.FromResult(1), Ct);
		_ = await rig.Client.ExecuteAsync(Target, static (_, _) => Task.FromResult(2), Ct);

		// Assert
		Assert.Equal(3, rig.Transports.Requests.Count);
		Assert.Equal(2, rig.Leases.Releases);
		Assert.Equal(1, rig.InProcess!.TrackedKeyCount);
	}

	/// <summary>
	/// Verifies that a call with other credentials for the same device does not get the session of the first: the pooled session is closed (it holds the only slot) and the call connects with its own credentials.
	/// </summary>
	[Fact]
	public async Task SendCommandAsync_WithOtherCredentials_DoesNotShareThePooledSession()
	{
		// Arrange
		using ClientRig rig = new(Pooled);
		DeviceTarget other = Target with { Credentials = new DeviceCredentials("other-user", "other-p4ssword") };
		_ = await rig.Client.SendCommandAsync(Target, "uname -r", cancellationToken: Ct);

		// Act
		CommandResult result = await rig.Client.SendCommandAsync(other, "uname -r", cancellationToken: Ct);

		// Assert
		Assert.Equal("6.8.0-generic", result.Output);
		Assert.Equal(2, rig.Transports.Requests.Count);
		Assert.Equal(["netops", "other-user"], rig.Transports.Requests.Select(static request => request.Username));
		Assert.True(rig.Transports.Scripts[0].LoggedOut);
		Assert.Equal(1, rig.Leases.Releases);
	}

	/// <summary>
	/// Verifies that a call that fails is not pooled: its session is closed and its slot released, and the next call connects anew.
	/// </summary>
	[Fact]
	public async Task SendCommandAsync_AfterAFailedCall_DoesNotPoolItsSession()
	{
		// Arrange
		using ClientRig rig = new(o =>
		{
			Pooled(o);
			o.ReadTimeout = TimeSpan.FromSeconds(2);
		});
		_ = await rig.Client.SendCommandAsync(Target, "uname -r", cancellationToken: Ct);
		ScriptedDeviceTransport transport = rig.Transports.Transports[0];
		Func<string, IReadOnlyList<ScriptChunk>?> inner = transport.Responder!;
		transport.Responder = write => write.Contains("hang", StringComparison.Ordinal) ? [] : inner(write);

		// Act
		Task<CommandResult> failing = rig.Client.SendCommandAsync(Target, "hang", cancellationToken: Ct);
		await rig.Time.AdvanceUntilCompletedAsync(failing, _second);
		_ = await Assert.ThrowsAnyAsync<NetTillerException>(() => failing);
		CommandResult next = await rig.Client.SendCommandAsync(Target, "uname -r", cancellationToken: Ct);

		// Assert
		Assert.Equal("6.8.0-generic", next.Output);
		Assert.Equal(2, rig.Transports.Requests.Count);
		Assert.Equal(1, rig.Leases.Releases);
		Assert.Equal(1, rig.Telemetry.HealthCounters.PoolCounts().Discards);
	}

	/// <summary>
	/// Verifies that a pooled session that no longer answers the health check is closed and the call connects anew, and that the failed check is counted for the health.
	/// </summary>
	[Fact]
	public async Task SendCommandAsync_WhenThePooledSessionDoesNotAnswer_ConnectsAnew()
	{
		// Arrange
		using ClientRig rig = new(Pooled);
		_ = await rig.Client.SendCommandAsync(Target, "uname -r", cancellationToken: Ct);
		rig.Transports.Transports[0].Responder = static _ => [];

		// Act
		Task<CommandResult> call = rig.Client.SendCommandAsync(Target, "uname -r", cancellationToken: Ct);
		await rig.Time.AdvanceUntilCompletedAsync(call, TimeSpan.FromMilliseconds(250));
		CommandResult result = await call;

		// Assert
		Assert.Equal("6.8.0-generic", result.Output);
		Assert.Equal(2, rig.Transports.Requests.Count);
		NetTillerPoolCounts counts = rig.Telemetry.HealthCounters.PoolCounts();
		Assert.Equal(1, counts.HealthCheckFailures);
		Assert.Equal(0, counts.Hits);
		Assert.Equal(2, counts.Misses);
	}

	/// <summary>
	/// Verifies that the transcript of a pooled session is one transcript for all the calls that use the session.
	/// </summary>
	[Fact]
	public async Task SendCommandAsync_WithThePool_KeepsOneTranscriptForTheSession()
	{
		// Arrange
		RecordingTranscriptSink sink = new();
		using ClientRig rig = new(Pooled, transcriptSink: sink);

		// Act
		_ = await rig.Client.SendCommandAsync(Target, "uname -r", cancellationToken: Ct);
		_ = await rig.Client.SendCommandAsync(Target, "uname -r", cancellationToken: Ct);

		// Assert
		Assert.Single(sink.Opened);
		Assert.Equal(0, sink.Transcript.Disposals);
	}

	// ---------------------------------------------------------------- closing

	/// <summary>
	/// Verifies that disposing the client closes the pooled sessions with the logout and releases their device slots.
	/// </summary>
	[Fact]
	public async Task DisposeAsync_ClosesThePooledSessions_AndReleasesTheirSlots()
	{
		// Arrange
		using ClientRig rig = new(Pooled);
		_ = await rig.Client.SendCommandAsync(Target, "uname -r", cancellationToken: Ct);

		// Act
		await rig.Client.DisposeAsync();

		// Assert
		Assert.True(rig.Transports.Scripts[0].LoggedOut);
		Assert.Equal(1, rig.Leases.Releases);
		Assert.Equal(0, rig.InProcess!.TrackedKeyCount);
		Assert.Equal(0, rig.Time.LiveTimerCount);
		Assert.Contains("transport:dispose", rig.Events.Events);
	}

	/// <summary>
	/// Verifies that the synchronous Dispose of the client closes the pooled sessions as well, which is what a container does when it is not disposed asynchronously.
	/// </summary>
	[Fact]
	public async Task Dispose_ClosesThePooledSessions()
	{
		// Arrange
		using ClientRig rig = new(Pooled);
		_ = await rig.Client.SendCommandAsync(Target, "uname -r", cancellationToken: Ct);

		// Act
		await Task.Run(rig.Client.Dispose, Ct);

		// Assert
		Assert.True(rig.Transports.Scripts[0].LoggedOut);
		Assert.Equal(1, rig.Leases.Releases);
		Assert.Equal(0, rig.InProcess!.TrackedKeyCount);
	}

	/// <summary>
	/// Verifies that disposing the service provider disposes the client and so closes the pooled sessions.
	/// </summary>
	[Fact]
	public async Task DisposingTheProvider_ClosesThePooledSessions()
	{
		// Arrange
		ScriptedTransportFactory ssh = new("ssh", _time) { ConfigureLinux = static shell => shell.Outputs["uname -r"] = ["6.8.0-generic"] };
		ServiceProvider provider = Build(static o => o.SessionPoolEnabled = true, ssh);
		_ = await provider.GetRequiredService<INetTillerClient>().SendCommandAsync(Target, "uname -r", cancellationToken: Ct);
		Assert.False(ssh.Scripts[0].LoggedOut);

		// Act
		await provider.DisposeAsync();

		// Assert
		Assert.True(ssh.Scripts[0].LoggedOut);
	}

	/// <summary>
	/// Verifies that a call made after the client was disposed still works, and that its session is closed at the end of the call, not pooled.
	/// </summary>
	[Fact]
	public async Task SendCommandAsync_AfterTheClientIsDisposed_StillWorks_AndKeepsNothing()
	{
		// Arrange
		using ClientRig rig = new(Pooled);
		_ = await rig.Client.SendCommandAsync(Target, "uname -r", cancellationToken: Ct);
		await rig.Client.DisposeAsync();

		// Act
		CommandResult result = await rig.Client.SendCommandAsync(Target, "uname -r", cancellationToken: Ct);

		// Assert
		Assert.Equal("6.8.0-generic", result.Output);
		Assert.Equal(2, rig.Transports.Requests.Count);
		Assert.Equal(2, rig.Leases.Releases);
		Assert.Equal(0, rig.InProcess!.TrackedKeyCount);
		Assert.Equal(0, rig.Telemetry.HealthCounters.PoolCounts().Idle);
	}

	/// <summary>
	/// Verifies that a pooled session that stays idle longer than the idle timeout is closed by the sweep, its slot released, and the eviction counted.
	/// </summary>
	[Fact]
	public async Task SweepClosesASessionThatStaysIdleTooLong()
	{
		// Arrange
		using ClientRig rig = new(Pooled);
		_ = await rig.Client.SendCommandAsync(Target, "uname -r", cancellationToken: Ct);

		// Act
		rig.Time.Advance(TimeSpan.FromSeconds(11));
		await SettleAsync(() => rig.Leases.Releases == 1);

		// Assert
		Assert.True(rig.Transports.Scripts[0].LoggedOut);
		Assert.Equal(0, rig.InProcess!.TrackedKeyCount);
		Assert.Equal(1, rig.Telemetry.HealthCounters.PoolCounts().Evictions);
		Assert.Equal(0, rig.Telemetry.HealthCounters.PoolCounts().Idle);
	}

	// ---------------------------------------------------------------- telemetry

	/// <summary>
	/// Verifies that the pool instruments count the hits, the misses and the discards, with the device type as the only tag.
	/// </summary>
	[Fact]
	public async Task SendCommandAsync_WithThePool_CountsHitsAndMisses_WithOnlyTheDeviceTypeTag()
	{
		// Arrange
		using ClientRig rig = new(Pooled);

		// Act
		_ = await rig.Client.SendCommandAsync(Target, "uname -r", cancellationToken: Ct);
		_ = await rig.Client.SendCommandAsync(Target, "uname -r", cancellationToken: Ct);
		_ = await rig.Client.SendCommandAsync(Target, "uname -r", cancellationToken: Ct);

		// Assert
		Assert.Equal(2, rig.Observation.Of(NetTillerTelemetryNames.METRIC_POOL_HITS).Count);
		ObservedMeasurement miss = Assert.Single(rig.Observation.Of(NetTillerTelemetryNames.METRIC_POOL_MISSES));
		Assert.Equal([NetTillerTelemetryNames.TAG_DEVICE_TYPE], miss.Tags.Keys);
		Assert.Equal("linux", miss.Tags[NetTillerTelemetryNames.TAG_DEVICE_TYPE]);
		Assert.Single(rig.Observation.Of(NetTillerTelemetryNames.METRIC_CONNECT_ATTEMPTS));
		Assert.Equal(3, rig.Observation.Of(NetTillerTelemetryNames.METRIC_COMMAND_RUNS).Count);
	}

	/// <summary>
	/// Verifies that the counters behind the health follow the pool: one idle session after a call, none in use, one miss, then one hit.
	/// </summary>
	[Fact]
	public async Task SendCommandAsync_WithThePool_FeedsTheCountersOfTheHealth()
	{
		// Arrange
		using ClientRig rig = new(Pooled);

		// Act
		_ = await rig.Client.SendCommandAsync(Target, "uname -r", cancellationToken: Ct);
		NetTillerPoolCounts afterFirst = rig.Telemetry.HealthCounters.PoolCounts();
		_ = await rig.Client.SendCommandAsync(Target, "uname -r", cancellationToken: Ct);
		NetTillerPoolCounts afterSecond = rig.Telemetry.HealthCounters.PoolCounts();

		// Assert
		Assert.Equal(new NetTillerPoolCounts(Idle: 1, InUse: 0, Hits: 0, Misses: 1, Evictions: 0, Discards: 0, HealthCheckFailures: 0), afterFirst);
		Assert.Equal(new NetTillerPoolCounts(Idle: 1, InUse: 0, Hits: 1, Misses: 1, Evictions: 0, Discards: 0, HealthCheckFailures: 0), afterSecond);
		Assert.Equal(1, rig.Telemetry.Health.GetSnapshot().ActiveSessions);
	}
}
