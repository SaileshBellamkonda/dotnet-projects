// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Core.Connections;

/// <summary>
/// Tests of <see cref="NetTillerBuilderExtensions.UseInProcessLeases"/>, the verb that selects the in-process coordinator, which is the coordinator of a container that selected no other one.
/// </summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class UseInProcessLeasesTests
{
	private static readonly string _inProcessKey = FeatureNames.OfType(typeof(InProcessDeviceLeaseCoordinator));

	private static RecordingLeaseCoordinator Other() => new(new InProcessDeviceLeaseCoordinator());

	private static List<FeatureFinding> LeaseFindings(ServiceProvider provider) =>
		[.. provider.GetRequiredService<FeatureCatalog>().Findings.Where(static finding => finding.Seam == FeatureSeams.LEASE_COORDINATOR)];

	/// <summary>
	/// Verifies that the verb replaces a coordinator that another selection made with the in-process coordinator, leaving one registration of the service.
	/// </summary>
	[Fact]
	public void UseInProcessLeases_AfterAnotherCoordinator_SelectsTheInProcessCoordinator()
	{
		// Arrange
		ServiceCollection services = new();
		_ = services.AddNetTillerWithDefaultDrivers().UseLeaseCoordinator(Other());

		// Act
		_ = services.AddNetTiller().UseInProcessLeases();

		// Assert
		using ServiceProvider provider = services.BuildServiceProvider();
		_ = Assert.Single(services, static descriptor => descriptor.ServiceType == typeof(IDeviceLeaseCoordinator));
		_ = Assert.IsType<InProcessDeviceLeaseCoordinator>(provider.GetRequiredService<IDeviceLeaseCoordinator>());
	}

	/// <summary>
	/// Verifies that a lease store and the coordinator over it are one choice of the container, so the verb removes the store as well.
	/// </summary>
	[Fact]
	public void UseInProcessLeases_AfterALeaseStore_RemovesTheStoreAndItsCoordinator()
	{
		// Arrange
		ServiceCollection services = new();
		_ = services.AddNetTillerWithDefaultDrivers().UseLeaseStore<SimpleLeaseStore>();

		// Act
		_ = services.AddNetTiller().UseInProcessLeases();

		// Assert
		using ServiceProvider provider = services.BuildServiceProvider();
		Assert.DoesNotContain(services, static descriptor => descriptor.ServiceType == typeof(IDeviceLeaseStore));
		_ = Assert.IsType<InProcessDeviceLeaseCoordinator>(provider.GetRequiredService<IDeviceLeaseCoordinator>());
	}

	/// <summary>
	/// Verifies that the coordinator is one singleton, created by the container from its clock, that every credential domain shares.
	/// </summary>
	[Fact]
	public void UseInProcessLeases_Resolved_IsOneSingletonForTheContainer()
	{
		// Arrange
		ServiceCollection services = new();
		_ = services.AddNetTillerWithDefaultDrivers().UseLeaseCoordinator(Other());
		_ = services.AddNetTiller().UseInProcessLeases();
		using ServiceProvider provider = services.BuildServiceProvider();

		// Act
		IDeviceLeaseCoordinator first = provider.GetRequiredService<IDeviceLeaseCoordinator>();
		IDeviceLeaseCoordinator second = provider.GetRequiredService<IDeviceLeaseCoordinator>();

		// Assert
		Assert.Same(first, second);
	}

	/// <summary>
	/// Verifies that a selection of another coordinator after the verb replaces the in-process coordinator: the verb makes no claim that outlives a later selection.
	/// </summary>
	[Fact]
	public void UseLeaseCoordinator_AfterUseInProcessLeases_ReplacesTheInProcessCoordinator()
	{
		// Arrange
		ServiceCollection services = new();
		RecordingLeaseCoordinator other = Other();
		_ = services.AddNetTillerWithDefaultDrivers().UseInProcessLeases();

		// Act
		_ = services.AddNetTiller().UseLeaseCoordinator(other);

		// Assert
		using ServiceProvider provider = services.BuildServiceProvider();
		Assert.Same(other, provider.GetRequiredService<IDeviceLeaseCoordinator>());
		FeatureFinding finding = Assert.Single(LeaseFindings(provider));
		Assert.Equal(FeatureSeverity.Information, finding.Severity);
	}

	/// <summary>
	/// Verifies that the selection is recorded on the lease seam of the whole container, under the owner of NetTiller.Core, with the name of the type of the coordinator as its key, and that it is in force.
	/// </summary>
	[Fact]
	public void UseInProcessLeases_Called_RecordsTheSelectionUnderTheOwnerOfNetTillerCore()
	{
		// Arrange
		ServiceCollection services = new();

		// Act
		_ = services.AddNetTillerWithoutDefaultRecords().UseInProcessLeases();

		// Assert
		using ServiceProvider provider = services.BuildServiceProvider();
		FeatureCatalog catalog = provider.GetRequiredService<FeatureCatalog>();
		FeatureRecord record = Assert.Single(catalog.Effective, static item => item.Seam == FeatureSeams.LEASE_COORDINATOR);
		Assert.Equal(new FeatureRecord(FeatureSeams.LEASE_COORDINATOR, _inProcessKey, FeatureAction.Selected, FeatureScope.Container, null, FeatureOwners.CORE), record);
		Assert.True(catalog.Has(FeatureSeams.LEASE_COORDINATOR, _inProcessKey));
	}

	/// <summary>
	/// Verifies that the verb, called after the defaults, takes the place of the default that is listed for the same coordinator: it is recorded as a replacement, the coordinator stays listed once, and nothing is reported, because a
	/// default is the choice of the library and not the selection of a builder.
	/// </summary>
	[Fact]
	public void UseInProcessLeases_AfterTheDefaults_ReplacesTheListedDefaultWithoutAFinding()
	{
		// Arrange
		ServiceCollection services = new();
		INetTillerBuilder builder = services.AddNetTillerWithDefaultDrivers();

		// Act
		_ = builder.UseInProcessLeases();

		// Assert
		using ServiceProvider provider = services.BuildServiceProvider();
		FeatureCatalog catalog = provider.GetRequiredService<FeatureCatalog>();
		Assert.Equal(
			[FeatureAction.Selected, FeatureAction.Replaced],
			catalog.History.Where(static item => item.Seam == FeatureSeams.LEASE_COORDINATOR).Select(static item => item.Action));
		Assert.Equal(_inProcessKey, Assert.Single(catalog.Effective, static item => item.Seam == FeatureSeams.LEASE_COORDINATOR).Key);
		Assert.Empty(LeaseFindings(provider));
	}

	/// <summary>
	/// Verifies that calling the verb twice from one builder leaves one registration and reports the repeat as information, not as a problem.
	/// </summary>
	[Fact]
	public void UseInProcessLeases_CalledTwice_KeepsOneRegistrationAndReportsInformation()
	{
		// Arrange
		ServiceCollection services = new();
		INetTillerBuilder builder = services.AddNetTillerWithDefaultDrivers();

		// Act
		_ = builder.UseInProcessLeases().UseInProcessLeases();

		// Assert
		using ServiceProvider provider = services.BuildServiceProvider();
		_ = Assert.Single(services, static descriptor => descriptor.ServiceType == typeof(IDeviceLeaseCoordinator));
		FeatureFinding finding = Assert.Single(LeaseFindings(provider));
		Assert.Equal(FeatureSeverity.Information, finding.Severity);
	}

	/// <summary>
	/// Verifies that the selection belongs to the whole container: a second builder that makes it too is reported as a problem, as it is for every other selection of the coordinator.
	/// </summary>
	[Fact]
	public void UseInProcessLeases_FromTwoBuilders_ReportsAProblem()
	{
		// Arrange
		ServiceCollection services = new();
		_ = services.AddNetTillerWithDefaultDrivers().UseInProcessLeases();

		// Act
		_ = services.AddNetTiller(serviceKey: "lab").UseInProcessLeases();

		// Assert
		using ServiceProvider provider = services.BuildServiceProvider();
		FeatureFinding problem = Assert.Single(LeaseFindings(provider));
		Assert.Equal(FeatureSeverity.Problem, problem.Severity);
		Assert.Equal("lab", problem.Domain);
	}

	/// <summary>
	/// Verifies that the verb refuses a missing builder.
	/// </summary>
	[Fact]
	public void UseInProcessLeases_WithoutABuilder_Throws()
	{
		// Arrange
		INetTillerBuilder builder = null!;

		// Act
		ArgumentNullException failure = Assert.Throws<ArgumentNullException>(() => builder.UseInProcessLeases());

		// Assert
		Assert.Equal("builder", failure.ParamName);
	}
}
