// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Diagnostics.Metrics;

using Microsoft.Extensions.Diagnostics.HealthChecks;

namespace GoldBull.NetTiller.Health;

/// <summary>
/// Tests of the registrations of the NetTiller health checks, with a real <c>HealthCheckService</c> built from a <see cref="ServiceCollection"/> only (no host, no ASP.NET Core): the names, the tags that split liveness
/// from readiness, a registration that is added twice or for several credential domains, and the states that the service reports when the counters move.
/// </summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class NetTillerHealthChecksRegistrationTests : IDisposable
{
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

	private ServiceProvider Build(Action<IServiceCollection> register, IEnumerable<string?>? domains = null, HealthStatus? failureStatus = null, IHealthSource? source = null)
	{
		ServiceCollection services = new();
		_ = services.AddSingleton<TimeProvider>(_time);
		_ = services.AddLogging();
		register(services);
		if (source is not null)
		{
			_ = services.AddSingleton(source);
		}

		IHealthChecksBuilder checks = services.AddHealthChecks();
		foreach (HealthCheckRegistration registration in NetTillerHealthChecks.CreateRegistrations(domains, failureStatus))
		{
			_ = checks.Add(registration);
		}

		ServiceProvider provider = services.BuildServiceProvider(new ServiceProviderOptions { ValidateOnBuild = true, ValidateScopes = true });
		_providers.Add(provider);
		return provider;
	}

	private static HealthCheckService ServiceOf(ServiceProvider provider) => provider.GetRequiredService<HealthCheckService>();

	private static HealthCheckRegistration[] RegistrationsOf(ServiceProvider provider) => [.. provider.GetRequiredService<IOptions<HealthCheckServiceOptions>>().Value.Registrations];

	#region CreateRegistrations

	/// <summary>
	/// Verifies that the registrations are the four checks of the process and one check of the default credential domain, with unique names.
	/// </summary>
	[Fact]
	public void CreateRegistrations_WithoutDomains_ReturnsTheChecksOfTheProcessAndTheDefaultDomain()
	{
		// Act
		IReadOnlyList<HealthCheckRegistration> registrations = NetTillerHealthChecks.CreateRegistrations();

		// Assert
		Assert.Equal(
			["nettiller-engine", "nettiller-pool", "nettiller-leases", "nettiller-closes", "nettiller-domain-default"],
			[.. registrations.Select(static registration => registration.Name)]);
	}

	/// <summary>
	/// Verifies the split: the engine check serves both probes, every other check serves readiness only.
	/// </summary>
	[Fact]
	public void CreateRegistrations_TagsTheEngineForLivenessAndReadiness_AndTheOthersForReadiness()
	{
		// Act
		IReadOnlyList<HealthCheckRegistration> registrations = NetTillerHealthChecks.CreateRegistrations(["lab"]);

		// Assert
		Assert.Equal(["nettiller-live", "nettiller-ready"], [.. registrations[0].Tags.Order()]);
		Assert.All(registrations.Skip(1), static registration => Assert.Equal(["nettiller-ready"], [.. registration.Tags]));
		Assert.Equal("nettiller-live", NetTillerHealthChecks.LIVE_TAG);
		Assert.Equal("nettiller-ready", NetTillerHealthChecks.READY_TAG);
	}

	/// <summary>
	/// Verifies that a domain is registered once however it is given: twice, or as the default domain in two spellings.
	/// </summary>
	[Fact]
	public void CreateRegistrations_WithTheSameDomainTwice_RegistersItOnce()
	{
		// Act
		IReadOnlyList<HealthCheckRegistration> registrations = NetTillerHealthChecks.CreateRegistrations(["lab", "lab", null, "default", " "]);

		// Assert
		Assert.Equal(["nettiller-domain-lab", "nettiller-domain-default"], [.. registrations.Skip(4).Select(static registration => registration.Name)]);
	}

	/// <summary>
	/// Verifies that a service key that is not a plain name shares the check of <c>other</c>, so the name of a registration is bounded and never holds an arbitrary string.
	/// </summary>
	[Fact]
	public void CreateRegistrations_WithKeysThatAreNotPlainNames_SharesTheOtherCheck()
	{
		// Act
		IReadOnlyList<HealthCheckRegistration> registrations = NetTillerHealthChecks.CreateRegistrations(["not a name!", new string('x', 65), "also/bad"]);

		// Assert
		Assert.Equal("nettiller-domain-other", Assert.Single(registrations.Skip(4)).Name);
	}

	/// <summary>
	/// Verifies that the failure status given is the failure status of every registration, and that none is given by default.
	/// </summary>
	[Fact]
	public void CreateRegistrations_PassesTheFailureStatusToEveryRegistration()
	{
		// Act
		IReadOnlyList<HealthCheckRegistration> degraded = NetTillerHealthChecks.CreateRegistrations(null, HealthStatus.Degraded);
		IReadOnlyList<HealthCheckRegistration> standard = NetTillerHealthChecks.CreateRegistrations();

		// Assert
		Assert.All(degraded, static registration => Assert.Equal(HealthStatus.Degraded, registration.FailureStatus));
		Assert.All(standard, static registration => Assert.Equal(HealthStatus.Unhealthy, registration.FailureStatus));
	}

	#endregion

	#region The service

	/// <summary>
	/// Verifies that a process that has done nothing is ready and live: every check is healthy, so a fresh start is never held back.
	/// </summary>
	[Fact]
	public async Task CheckHealthAsync_OfAFreshProcess_IsHealthy()
	{
		// Arrange
		using ServiceProvider provider = Build(static services => services.AddNetTillerWithDefaultDrivers().ConfigureObservability(static observability => observability.AddHealthChecks()));

		// Act
		HealthReport report = await ServiceOf(provider).CheckHealthAsync(Ct);

		// Assert
		Assert.Equal(HealthStatus.Healthy, report.Status);
		Assert.Equal(
			["nettiller-closes", "nettiller-domain-default", "nettiller-engine", "nettiller-leases", "nettiller-pool"],
			[.. report.Entries.Keys.Order()]);
		Assert.All(report.Entries.Values, static entry => Assert.Null(entry.Exception));
	}

	/// <summary>
	/// Verifies that a liveness probe runs the engine check only, and a readiness probe runs every check.
	/// </summary>
	[Fact]
	public async Task CheckHealthAsync_WithTheTags_RunsTheLivenessChecksAndTheReadinessChecksApart()
	{
		// Arrange
		using ServiceProvider provider = Build(static services => services.AddNetTillerWithDefaultDrivers().ConfigureObservability(static observability => observability.AddHealthChecks()));
		HealthCheckService service = ServiceOf(provider);

		// Act
		HealthReport live = await service.CheckHealthAsync(static registration => registration.Tags.Contains(NetTillerHealthChecks.LIVE_TAG), Ct);
		HealthReport ready = await service.CheckHealthAsync(static registration => registration.Tags.Contains(NetTillerHealthChecks.READY_TAG), Ct);

		// Assert
		Assert.Equal(["nettiller-engine"], [.. live.Entries.Keys]);
		Assert.Equal(5, ready.Entries.Count);
	}

	/// <summary>
	/// Verifies the point of the split: closes that were abandoned make the readiness report degraded while the liveness report stays healthy, because the engine can still run an operation.
	/// </summary>
	[Fact]
	public async Task CheckHealthAsync_WhenClosesAreAbandoned_IsDegradedForReadinessAndHealthyForLiveness()
	{
		// Arrange
		TestHealthSource source = new(_time);
		using ServiceProvider provider = Build(static services => services.AddNetTillerWithDefaultDrivers().ConfigureObservability(static observability => observability.AddHealthChecks()), source: source);
		HealthCheckService service = ServiceOf(provider);
		source.Snapshot = source.Snapshot with { AbandonedCloses = 1, AbandonedClosesWithin = 1 };

		// Act
		HealthReport live = await service.CheckHealthAsync(static registration => registration.Tags.Contains(NetTillerHealthChecks.LIVE_TAG), Ct);
		HealthReport ready = await service.CheckHealthAsync(static registration => registration.Tags.Contains(NetTillerHealthChecks.READY_TAG), Ct);

		// Assert
		Assert.Equal(HealthStatus.Healthy, live.Status);
		Assert.Equal(HealthStatus.Degraded, ready.Status);
		Assert.Equal(HealthStatus.Degraded, ready.Entries["nettiller-closes"].Status);
	}

	/// <summary>
	/// Verifies that a gate that is stuck fails the liveness report and the readiness report.
	/// </summary>
	[Fact]
	public async Task CheckHealthAsync_WhenTheGateIsStuck_FailsLivenessAndReadiness()
	{
		// Arrange
		TestHealthSource source = new(_time);
		using ServiceProvider provider = Build(static services => services.AddNetTillerWithDefaultDrivers().ConfigureObservability(static observability => observability.AddHealthChecks(static o => o.GateStallAfter = TimeSpan.FromMinutes(10))), source: source);
		HealthCheckService service = ServiceOf(provider);
		source.Snapshot = source.Snapshot with { Leases = HealthNumbers.Leases(waiters: 1, sinceProgress: TimeSpan.FromMinutes(10)) };

		// Act
		HealthReport live = await service.CheckHealthAsync(static registration => registration.Tags.Contains(NetTillerHealthChecks.LIVE_TAG), Ct);
		HealthReport ready = await service.CheckHealthAsync(static registration => registration.Tags.Contains(NetTillerHealthChecks.READY_TAG), Ct);

		// Assert
		Assert.Equal(HealthStatus.Unhealthy, live.Status);
		Assert.Equal(HealthStatus.Unhealthy, ready.Status);
	}

	/// <summary>
	/// Verifies the recovery: the same service reports healthy again once the snapshot no longer holds the events, because each run judges the snapshot it reads and keeps nothing from the run before.
	/// </summary>
	[Fact]
	public async Task CheckHealthAsync_ReportsHealthyAgainOnceTheEventsHaveLeftTheWindow()
	{
		// Arrange
		TestHealthSource source = new(_time);
		using ServiceProvider provider = Build(static services => services.AddNetTillerWithDefaultDrivers().ConfigureObservability(static observability => observability.AddHealthChecks()), source: source);
		HealthCheckService service = ServiceOf(provider);
		source.Snapshot = source.Snapshot with { AbandonedCloses = 1, AbandonedClosesWithin = 1 };
		HealthReport during = await service.CheckHealthAsync(Ct);
		source.Snapshot = source.Snapshot with { AbandonedClosesWithin = 0 };

		// Act
		HealthReport after = await service.CheckHealthAsync(Ct);

		// Assert
		Assert.Equal(HealthStatus.Degraded, during.Status);
		Assert.Equal(HealthStatus.Healthy, after.Status);
	}

	/// <summary>
	/// Verifies that the failure status of the registrations decides what the service reports for an unhealthy check.
	/// </summary>
	[Fact]
	public async Task CheckHealthAsync_WithADegradedFailureStatus_NeverReportsUnhealthy()
	{
		// Arrange
		TestHealthSource source = new(_time);
		using ServiceProvider provider = Build(static services => services.AddNetTillerWithDefaultDrivers().ConfigureObservability(static observability => observability.AddHealthChecks()), failureStatus: HealthStatus.Degraded, source: source);
		HealthCheckService service = ServiceOf(provider);
		source.Snapshot = source.Snapshot with { AbandonedCloses = 10, AbandonedClosesWithin = 10 };

		// Act
		HealthReport report = await service.CheckHealthAsync(Ct);

		// Assert
		Assert.Equal(HealthStatus.Degraded, report.Status);
		Assert.Equal(HealthStatus.Degraded, report.Entries["nettiller-closes"].Status);
	}

	/// <summary>
	/// Verifies that the service runs without ASP.NET Core: it is the default service of the health check package and no ASP.NET assembly is loaded.
	/// </summary>
	[Fact]
	public async Task CheckHealthAsync_RunsWithoutAspNetCore()
	{
		// Arrange
		using ServiceProvider provider = Build(static services => services.AddNetTillerWithDefaultDrivers().ConfigureObservability(static observability => observability.AddHealthChecks()));

		// Act
		_ = await ServiceOf(provider).CheckHealthAsync(Ct);

		// Assert
		Assert.Equal("DefaultHealthCheckService", ServiceOf(provider).GetType().Name);
		Assert.DoesNotContain(AppDomain.CurrentDomain.GetAssemblies(), static assembly => assembly.GetName().Name?.StartsWith("Microsoft.AspNetCore", StringComparison.Ordinal) == true);
	}

	/// <summary>
	/// Verifies that a registration whose services were not added does not take the report down: the health check service builds a check outside the part of its run that catches failures, so the registration
	/// returns a check that reports the mistake, with a fixed description, and the other checks are not affected.
	/// </summary>
	[Fact]
	public async Task CheckHealthAsync_ForADomainThatWasNotAdded_ReportsOnlyThatCheckUnhealthy()
	{
		// Arrange
		using ServiceProvider provider = Build(static services => services.AddNetTillerWithDefaultDrivers().ConfigureObservability(static observability => observability.AddHealthChecks()), [null, "lab"]);

		// Act
		HealthReport report = await ServiceOf(provider).CheckHealthAsync(Ct);

		// Assert
		Assert.Equal(HealthStatus.Unhealthy, report.Entries["nettiller-domain-lab"].Status);
		Assert.Equal(NetTillerMissingHealthCheck.DESCRIPTION, report.Entries["nettiller-domain-lab"].Description);
		Assert.Null(report.Entries["nettiller-domain-lab"].Exception);
		Assert.Equal(HealthStatus.Healthy, report.Entries["nettiller-engine"].Status);
		Assert.Equal(HealthStatus.Healthy, report.Entries["nettiller-domain-default"].Status);
	}

	/// <summary>
	/// Verifies that the checks of the process, too, are reported rather than thrown when the services were not added at all, and that the failure status of the registration applies.
	/// </summary>
	[Fact]
	public async Task CheckHealthAsync_WhenNothingWasAdded_ReportsEveryCheckAsMissing()
	{
		// Arrange
		using ServiceProvider provider = Build(static services => services.AddNetTillerWithDefaultDrivers(), failureStatus: HealthStatus.Degraded);

		// Act
		HealthReport report = await ServiceOf(provider).CheckHealthAsync(Ct);

		// Assert
		Assert.Equal(5, report.Entries.Count);
		Assert.All(report.Entries.Values, static entry =>
		{
			Assert.Equal(HealthStatus.Degraded, entry.Status);
			Assert.Equal(NetTillerMissingHealthCheck.DESCRIPTION, entry.Description);
		});
	}

	#endregion

	#region AddHealthChecks

	/// <summary>
	/// Verifies that adding the checks twice, for the same domain, registers each service once and still builds a service that names each check once.
	/// </summary>
	[Fact]
	public async Task AddHealthChecks_CalledTwice_RegistersEachServiceOnce()
	{
		// Arrange
		ServiceCollection services = new();

		// Act
		_ = services.AddNetTillerWithDefaultDrivers().ConfigureObservability(static observability => observability.AddHealthChecks().AddHealthChecks());
		using ServiceProvider provider = Build(static s => s.AddNetTillerWithDefaultDrivers().ConfigureObservability(static observability => observability.AddHealthChecks().AddHealthChecks()));
		HealthReport report = await ServiceOf(provider).CheckHealthAsync(Ct);

		// Assert
		Assert.Single(services, static descriptor => descriptor.ServiceType == typeof(NetTillerEngineHealthCheck));
		Assert.Single(services, static descriptor => descriptor.ServiceType == typeof(NetTillerPoolHealthCheck));
		Assert.Single(services, static descriptor => descriptor.ServiceType == typeof(NetTillerLeaseHealthCheck));
		Assert.Single(services, static descriptor => descriptor.ServiceType == typeof(NetTillerCloseHealthCheck));
		Assert.Single(services, static descriptor => descriptor.ServiceType == typeof(NetTillerDomainHealthCheck) && descriptor.IsKeyedService);
		Assert.Single(services, static descriptor => descriptor.ServiceType == typeof(IValidateOptions<NetTillerHealthOptions>));
		Assert.Equal(5, report.Entries.Count);
	}

	/// <summary>
	/// Verifies a default and a keyed credential domain together: the checks of the process are added once, and each domain has its own check that sees only its own activity.
	/// </summary>
	[Fact]
	public async Task AddHealthChecks_ForADefaultAndAKeyedDomain_AddsACheckForEachDomain()
	{
		// Arrange
		TestHealthSource source = new(_time);
		using ServiceProvider provider = Build(
			static services =>
			{
				_ = services.AddNetTillerWithDefaultDrivers().ConfigureObservability(static observability => observability.AddHealthChecks());
				_ = services.AddNetTiller(serviceKey: "lab").ConfigureObservability(static observability => observability.AddHealthChecks());
			},
			[null, "lab"],
			source: source);
		_time.Advance(TimeSpan.FromMinutes(20));
		source.Snapshot = source.Snapshot with { LastFailureByDomain = new Dictionary<string, DateTimeOffset> { ["lab"] = _time.GetUtcNow() } };

		// Act
		HealthReport report = await ServiceOf(provider).CheckHealthAsync(Ct);

		// Assert
		Assert.Equal(6, report.Entries.Count);
		Assert.Equal(HealthStatus.Unhealthy, report.Entries["nettiller-domain-lab"].Status);
		Assert.Equal(HealthStatus.Healthy, report.Entries["nettiller-domain-default"].Status);
		Assert.Equal(HealthStatus.Unhealthy, report.Status);
	}

	/// <summary>
	/// Verifies that the callback configures the options named by the service key, and the options without a name for the default registration.
	/// </summary>
	[Fact]
	public void AddHealthChecks_ConfiguresTheOptionsOfItsOwnDomain()
	{
		// Arrange
		using ServiceProvider provider = Build(
			static services =>
			{
				_ = services.AddNetTillerWithDefaultDrivers().ConfigureObservability(static observability => observability.AddHealthChecks(static o => o.Window = TimeSpan.FromMinutes(20)));
				_ = services.AddNetTiller(serviceKey: "lab").ConfigureObservability(static observability => observability.AddHealthChecks(static o => o.Window = TimeSpan.FromMinutes(40)));
			},
			[null, "lab"]);
		IOptionsMonitor<NetTillerHealthOptions> monitor = provider.GetRequiredService<IOptionsMonitor<NetTillerHealthOptions>>();

		// Act and Assert
		Assert.Equal(TimeSpan.FromMinutes(20), monitor.CurrentValue.Window);
		Assert.Equal(TimeSpan.FromMinutes(40), monitor.Get("lab").Window);
		Assert.Equal(TimeSpan.FromMinutes(5), monitor.Get("other").Window);
	}

	/// <summary>
	/// Verifies that the options are validated when a check reads them: an invalid set makes the check say so, and the other checks run.
	/// </summary>
	[Fact]
	public async Task AddHealthChecks_WithInvalidOptions_ReportsThemWithAFixedDescription()
	{
		// Arrange
		using ServiceProvider provider = Build(static services => services.AddNetTillerWithDefaultDrivers().ConfigureObservability(static observability => observability.AddHealthChecks(static o => o.Window = TimeSpan.FromDays(2))));

		// Act
		HealthReport report = await ServiceOf(provider).CheckHealthAsync(Ct);

		// Assert
		Assert.All(
			report.Entries.Values.Where(static entry => entry.Status != HealthStatus.Healthy),
			static entry => Assert.Equal(NetTillerHealthResult.INVALID_OPTIONS, entry.Description));
		Assert.Equal(HealthStatus.Unhealthy, report.Status);
	}

	/// <summary>
	/// Verifies that a missing builder is refused.
	/// </summary>
	[Fact]
	public void AddHealthChecks_WithoutABuilder_Throws()
	{
		// Act and Assert
		Assert.Throws<ArgumentNullException>(static () => NetTillerHealthChecksBuilderExtensions.AddHealthChecks(null!));
	}

	/// <summary>
	/// Verifies that the checks of the service are the singletons the container hands out, so the state they keep is shared by every probe.
	/// </summary>
	[Fact]
	public void AddHealthChecks_RegistersTheChecksAsSingletons()
	{
		// Arrange
		using ServiceProvider provider = Build(static services => services.AddNetTillerWithDefaultDrivers().ConfigureObservability(static observability => observability.AddHealthChecks()));

		// Act and Assert
		Assert.Same(provider.GetRequiredService<NetTillerEngineHealthCheck>(), provider.GetRequiredService<NetTillerEngineHealthCheck>());
		Assert.Same(provider.GetRequiredKeyedService<NetTillerDomainHealthCheck>("default"), provider.GetRequiredKeyedService<NetTillerDomainHealthCheck>("default"));
		Assert.Equal(5, RegistrationsOf(provider).Length);
	}

	#endregion
}
