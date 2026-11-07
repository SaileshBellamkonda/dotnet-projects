// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Health;

/// <summary>
/// Tests of what ties the verbs of the health package to the package: the assembly that defines them, which is the owner they record in the feature log, the credential domain they record for, what they register, and what the
/// removal takes away and what it leaves.
/// </summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class HealthPackageTests
{
	private const string PACKAGE = "GoldBull.NetTiller.Health";

	private static ServiceProvider Build(IServiceCollection services) => services.BuildServiceProvider(new ServiceProviderOptions { ValidateOnBuild = true, ValidateScopes = true });

	/// <summary>
	/// Verifies that the verbs are defined in the assembly of the package, whose name is the owner that they record.
	/// </summary>
	[Fact]
	public void NetTillerHealthChecksBuilderExtensions_IsDefinedInTheAssemblyOfThePackage()
	{
		// Act
		string? assembly = typeof(NetTillerHealthChecksBuilderExtensions).Assembly.GetName().Name;

		// Assert
		Assert.Equal(PACKAGE, assembly);
	}

	/// <summary>
	/// Verifies that the verb records the checks under the owner of the package, in the domain of the builder, and not under the owner of the core.
	/// </summary>
	[Fact]
	public void AddHealthChecks_RecordsTheChecksUnderTheOwnerOfThePackage()
	{
		// Arrange
		ServiceCollection services = new();
		_ = services.AddNetTillerWithDefaultDrivers(static options => options.Host = "device.example.com").ConfigureObservability(static observability => observability.AddHealthChecks());
		using ServiceProvider provider = services.BuildServiceProvider(new ServiceProviderOptions { ValidateOnBuild = true, ValidateScopes = true });

		// Act
		FeatureRecord record = Assert.Single(provider.GetRequiredService<FeatureCatalog>().Effective, static candidate => candidate.Seam == FeatureSeams.HEALTH_CHECK);

		// Assert
		Assert.Equal(new FeatureRecord(FeatureSeams.HEALTH_CHECK, "nettiller", FeatureAction.Added, FeatureScope.Domain, null, PACKAGE), record);
	}

	/// <summary>
	/// Verifies that the health checks are recorded for the credential domain of the builder.
	/// </summary>
	[Fact]
	public void AddHealthChecks_RecordsTheChecksInTheDomainOfTheBuilder()
	{
		// Arrange
		ServiceCollection services = new();
		_ = services.AddNetTillerWithDefaultDrivers(serviceKey: "lab").ConfigureObservability(static observability => observability.AddHealthChecks());
		using ServiceProvider provider = Build(services);

		// Act
		FeatureRecord record = Assert.Single(provider.GetRequiredService<FeatureCatalog>().Effective, static candidate => candidate.Seam == FeatureSeams.HEALTH_CHECK);

		// Assert
		Assert.Equal(new FeatureRecord(FeatureSeams.HEALTH_CHECK, "nettiller", FeatureAction.Added, FeatureScope.Domain, "lab", PACKAGE), record);
	}

	/// <summary>
	/// Verifies that the removal records itself under the owner of the package too, so that the log holds nothing of the checks once the last domain has taken them away.
	/// </summary>
	[Fact]
	public void RemoveHealthChecks_RecordsTheRemovalUnderTheOwnerOfThePackage()
	{
		// Arrange
		ServiceCollection services = new();
		_ = services.AddNetTillerWithDefaultDrivers().ConfigureObservability(static observability => observability.AddHealthChecks());
		_ = services.AddNetTiller().ConfigureObservability(static observability => observability.RemoveHealthChecks());
		using ServiceProvider provider = Build(services);

		// Act
		FeatureRecord[] history = [.. provider.GetRequiredService<FeatureCatalog>().History.Where(static record => record.Seam == FeatureSeams.HEALTH_CHECK)];

		// Assert
		Assert.Equal(
			[
				new FeatureRecord(FeatureSeams.HEALTH_CHECK, "nettiller", FeatureAction.Added, FeatureScope.Domain, null, PACKAGE),
				new FeatureRecord(FeatureSeams.HEALTH_CHECK, "nettiller", FeatureAction.Removed, FeatureScope.Domain, null, PACKAGE),
			],
			history);
	}

	/// <summary>
	/// Verifies that the checks of the process stay while another credential domain holds the NetTiller health checks, and go with the last domain, and that the check of a domain goes with its own removal.
	/// </summary>
	[Fact]
	public void RemoveHealthChecks_KeepsTheChecksOfTheProcessWhileADomainHoldsThem()
	{
		// Arrange
		ServiceCollection services = new();
		_ = services.AddNetTillerWithDefaultDrivers().ConfigureObservability(static observability => observability.AddHealthChecks());
		_ = services.AddNetTiller(serviceKey: "lab").ConfigureObservability(static observability => observability.AddHealthChecks());

		// Act
		_ = services.AddNetTiller(serviceKey: "lab").ConfigureObservability(static observability => observability.RemoveHealthChecks());
		using ServiceProvider afterLab = Build(services);
		_ = services.AddNetTiller().ConfigureObservability(static observability => observability.RemoveHealthChecks());
		using ServiceProvider afterBoth = Build(services);

		// Assert
		Assert.NotNull(afterLab.GetService<NetTillerEngineHealthCheck>());
		Assert.NotNull(afterLab.GetService<IHealthSource>());
		Assert.NotNull(afterLab.GetKeyedService<NetTillerDomainHealthCheck>("default"));
		Assert.Null(afterLab.GetKeyedService<NetTillerDomainHealthCheck>("lab"));
		Assert.Null(afterBoth.GetService<NetTillerEngineHealthCheck>());
		Assert.Null(afterBoth.GetService<NetTillerPoolHealthCheck>());
		Assert.Null(afterBoth.GetService<NetTillerLeaseHealthCheck>());
		Assert.Null(afterBoth.GetService<NetTillerCloseHealthCheck>());
		Assert.Null(afterBoth.GetService<IHealthSource>());
		Assert.Null(afterBoth.GetKeyedService<NetTillerDomainHealthCheck>("default"));
		Assert.DoesNotContain(afterBoth.GetRequiredService<FeatureCatalog>().Effective, static record => record.Seam == FeatureSeams.HEALTH_CHECK);
	}

	/// <summary>
	/// Verifies that the checks read the snapshot of the health service of the container, which is the one source that the verb registers, and that a source that was registered before the verb is kept.
	/// </summary>
	[Fact]
	public void AddHealthChecks_RegistersTheSourceOfTheTelemetryUnlessOneIsThere()
	{
		// Arrange
		ServiceCollection plain = new();
		_ = plain.AddNetTillerWithDefaultDrivers().ConfigureObservability(static observability => observability.AddHealthChecks());
		ServiceCollection withSource = new();
		TestHealthSource own = new(new ManualTimeProvider());
		_ = withSource.AddSingleton<IHealthSource>(own);
		_ = withSource.AddNetTillerWithDefaultDrivers().ConfigureObservability(static observability => observability.AddHealthChecks());

		// Act
		using ServiceProvider plainProvider = Build(plain);
		using ServiceProvider ownProvider = Build(withSource);

		// Assert
		_ = Assert.IsType<TelemetryHealthSource>(plainProvider.GetRequiredService<IHealthSource>());
		Assert.Same(own, ownProvider.GetRequiredService<IHealthSource>());
		Assert.Single(plain, static descriptor => descriptor.ServiceType == typeof(IHealthSource));
		Assert.Single(withSource, static descriptor => descriptor.ServiceType == typeof(IHealthSource));
	}

	/// <summary>
	/// Verifies that the source of a container hands out the snapshot of the health service of that container, taken at the time of its clock, for the window it is asked for.
	/// </summary>
	[Fact]
	public void TelemetryHealthSource_ReadsTheSnapshotOfTheHealthServiceOfTheContainer()
	{
		// Arrange
		ManualTimeProvider time = new();
		ServiceCollection services = new();
		_ = services.AddSingleton<TimeProvider>(time);
		_ = services.AddNetTillerWithDefaultDrivers().ConfigureObservability(static observability => observability.AddHealthChecks());
		using ServiceProvider provider = Build(services);
		IHealthSource source = provider.GetRequiredService<IHealthSource>();
		DateTimeOffset started = time.GetUtcNow();
		time.Advance(TimeSpan.FromMinutes(3));

		// Act
		NetTillerHealthSnapshot snapshot = source.Read(TimeSpan.FromMinutes(5));

		// Assert
		Assert.Equal(started, snapshot.StartedAt);
		Assert.Equal(started + TimeSpan.FromMinutes(3), snapshot.CapturedAt);
	}
}
