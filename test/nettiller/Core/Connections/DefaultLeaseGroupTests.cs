// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Core.Connections;

/// <summary>
/// Tests of the in-process lease coordinator as a default group of NetTiller.Core: it is present after the first <c>AddNetTiller</c> and listed in the feature catalog as the choice of the library, <c>RemoveDefaults</c> leaves it,
/// no verb removes it, and only the selection of another coordinator replaces it.
/// </summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class DefaultLeaseGroupTests
{
	private const string IN_PROCESS_KEY = "InProcessDeviceLeaseCoordinator";

	private static List<FeatureRecord> LeaseRecords(IEnumerable<FeatureRecord> records) => [.. records.Where(static record => record.Seam == FeatureSeams.LEASE_COORDINATOR)];

	/// <summary>
	/// Verifies that the in-process coordinator is the coordinator of a container after <c>AddNetTiller</c> alone, as one registration shared by the container.
	/// </summary>
	[Fact]
	public void AddNetTiller_OnAnEmptyCollection_ProvidesTheInProcessCoordinator()
	{
		// Arrange
		ServiceCollection services = new();
		_ = services.AddNetTiller();
		using ServiceProvider provider = services.BuildServiceProvider();

		// Act
		IDeviceLeaseCoordinator coordinator = provider.GetRequiredService<IDeviceLeaseCoordinator>();

		// Assert
		_ = Assert.IsType<InProcessDeviceLeaseCoordinator>(coordinator);
		Assert.Same(coordinator, provider.GetRequiredService<IDeviceLeaseCoordinator>());
		_ = Assert.Single(services, static descriptor => descriptor.ServiceType == typeof(IDeviceLeaseCoordinator));
	}

	/// <summary>
	/// Verifies that <c>RemoveDefaults</c> leaves the coordinator, and that the <c>AddNetTiller</c> of a step layer after it adds no second one.
	/// </summary>
	[Fact]
	public void RemoveDefaults_ThenAddNetTiller_LeavesOneInProcessCoordinator()
	{
		// Arrange
		ServiceCollection services = new();
		_ = services.AddNetTiller().RemoveDefaults();
		_ = services.AddNetTiller();
		using ServiceProvider provider = services.BuildServiceProvider();

		// Act and Assert
		_ = Assert.IsType<InProcessDeviceLeaseCoordinator>(provider.GetRequiredService<IDeviceLeaseCoordinator>());
		_ = Assert.Single(services, static descriptor => descriptor.ServiceType == typeof(IDeviceLeaseCoordinator));
	}

	/// <summary>
	/// Verifies that the coordinator is replaced by selecting another coordinator and by nothing else: <c>RemoveDefaults</c> does not take it away, and the selection of a coordinator survives <c>RemoveDefaults</c>.
	/// </summary>
	[Fact]
	public void UseLeaseCoordinator_AfterAndBeforeRemoveDefaults_ReplacesTheInProcessCoordinator()
	{
		// Arrange
		ServiceCollection services = new();
		RecordingCoordinator host = new();
		_ = services.AddNetTiller().RemoveDefaults().UseLeaseCoordinator(host).RemoveDefaults();
		using ServiceProvider provider = services.BuildServiceProvider();

		// Act and Assert
		Assert.Same(host, provider.GetRequiredService<IDeviceLeaseCoordinator>());
		_ = Assert.Single(services, static descriptor => descriptor.ServiceType == typeof(IDeviceLeaseCoordinator));
	}

	/// <summary>
	/// Verifies that a coordinator the host registered before <c>AddNetTiller</c> keeps its place over the default.
	/// </summary>
	[Fact]
	public void AddNetTiller_WithACoordinatorRegisteredBefore_KeepsIt()
	{
		// Arrange
		ServiceCollection services = new();
		RecordingCoordinator host = new();
		_ = services.AddSingleton<IDeviceLeaseCoordinator>(host);
		_ = services.AddNetTiller();
		using ServiceProvider provider = services.BuildServiceProvider();

		// Act and Assert
		Assert.Same(host, provider.GetRequiredService<IDeviceLeaseCoordinator>());
	}

	/// <summary>
	/// Verifies that a keyed builder that is the only one to select a coordinator does not conflict with the default coordinator, because the default is not a selection of a builder.
	/// </summary>
	[Fact]
	public void UseLeaseCoordinator_OnAKeyedBuilderAfterTheDefaults_IsNotAConflict()
	{
		// Arrange
		ServiceCollection services = new();
		RecordingCoordinator host = new();
		_ = services.AddNetTiller();
		_ = services.AddNetTiller(serviceKey: "lab").UseLeaseCoordinator(host);
		using ServiceProvider provider = services.BuildServiceProvider();

		// Act
		FeatureCatalog catalog = provider.GetRequiredService<FeatureCatalog>();

		// Assert
		Assert.Empty(catalog.OpenProblems);
		Assert.Same(host, provider.GetRequiredService<IDeviceLeaseCoordinator>());
		_ = provider.GetRequiredService<IOptions<NetTillerOptions>>().Value;
	}

	/// <summary>
	/// Verifies that the feature catalog lists the in-process coordinator after <c>AddNetTiller</c> alone, as a selection of the whole container under the owner of NetTiller.Core, without a finding.
	/// </summary>
	[Fact]
	public void AddNetTiller_OnAnEmptyCollection_ListsTheInProcessCoordinatorAsTheChoiceOfTheLibrary()
	{
		// Arrange
		ServiceCollection services = new();
		_ = services.AddNetTiller();
		using ServiceProvider provider = services.BuildServiceProvider();

		// Act
		FeatureCatalog catalog = provider.GetRequiredService<FeatureCatalog>();

		// Assert
		Assert.Equal(new FeatureRecord(FeatureSeams.LEASE_COORDINATOR, IN_PROCESS_KEY, FeatureAction.Selected, FeatureScope.Container, null, FeatureOwners.CORE), Assert.Single(LeaseRecords(catalog.Effective)));
		Assert.True(catalog.Has(FeatureSeams.LEASE_COORDINATOR, IN_PROCESS_KEY, "lab"));
		Assert.DoesNotContain(catalog.Findings, static finding => finding.Seam == FeatureSeams.LEASE_COORDINATOR);
	}

	/// <summary>
	/// Verifies that calling <c>AddNetTiller</c> again, for the default domain or for a key, and removing the defaults list the coordinator once and never remove it from the catalog.
	/// </summary>
	[Fact]
	public void AddNetTiller_CalledAgainAndRemoveDefaults_ListsTheInProcessCoordinatorOnce()
	{
		// Arrange
		ServiceCollection services = new();
		_ = services.AddNetTiller().RemoveDefaults();
		_ = services.AddNetTiller();
		_ = services.AddNetTiller(serviceKey: "lab");
		using ServiceProvider provider = services.BuildServiceProvider();

		// Act
		FeatureCatalog catalog = provider.GetRequiredService<FeatureCatalog>();

		// Assert
		_ = Assert.Single(LeaseRecords(catalog.History));
		Assert.Equal(IN_PROCESS_KEY, Assert.Single(LeaseRecords(catalog.Effective)).Key);
	}

	/// <summary>
	/// Verifies that however often <c>AddNetTiller</c> is called, for the default domain and for a key, the default group lists the coordinator once, under the owner of NetTiller.Core and without a finding, and that <c>RemoveDefaults</c>,
	/// which the group has no remover for, then leaves it in force, records no removal and reports nothing.
	/// </summary>
	[Fact]
	public void RemoveDefaults_AfterRepeatedAddNetTiller_LeavesTheListedDefaultOnceWithoutAFinding()
	{
		// Arrange
		ServiceCollection services = new();
		INetTillerBuilder builder = services.AddNetTiller();
		_ = services.AddNetTiller();
		_ = services.AddNetTiller(serviceKey: "lab");
		FeatureRecord listed = new(FeatureSeams.LEASE_COORDINATOR, IN_PROCESS_KEY, FeatureAction.Selected, FeatureScope.Container, null, FeatureOwners.CORE);

		// Act
		_ = builder.RemoveDefaults();
		using ServiceProvider provider = services.BuildServiceProvider();
		FeatureCatalog catalog = provider.GetRequiredService<FeatureCatalog>();

		// Assert
		Assert.Equal(listed, Assert.Single(LeaseRecords(catalog.History)));
		Assert.Equal(listed, Assert.Single(LeaseRecords(catalog.Effective)));
		Assert.DoesNotContain(catalog.Findings, static finding => finding.Seam == FeatureSeams.LEASE_COORDINATOR);
	}

	/// <summary>
	/// Verifies that a coordinator the host registered before <c>AddNetTiller</c> is not listed, because the default group did not select anything: the catalog lists what the verbs recorded.
	/// </summary>
	[Fact]
	public void AddNetTiller_WithACoordinatorRegisteredBefore_ListsNothingOnTheLeaseSeam()
	{
		// Arrange
		ServiceCollection services = new();
		services.AddSingleton<IDeviceLeaseCoordinator>(new RecordingCoordinator());
		_ = services.AddNetTiller();
		using ServiceProvider provider = services.BuildServiceProvider();

		// Act
		FeatureCatalog catalog = provider.GetRequiredService<FeatureCatalog>();

		// Assert
		Assert.Empty(LeaseRecords(catalog.History));
	}

	/// <summary>
	/// Verifies that a coordinator selected after the defaults takes the place of the listed default, as a replacement, and that the replacement of a default is not reported: the catalog has the host's coordinator and no finding.
	/// </summary>
	[Fact]
	public void UseLeaseCoordinator_AfterTheDefaults_ReplacesTheListedDefaultWithoutAFinding()
	{
		// Arrange
		ServiceCollection services = new();
		_ = services.AddNetTiller().UseLeaseCoordinator<SecondCoordinator>();
		using ServiceProvider provider = services.BuildServiceProvider();

		// Act
		FeatureCatalog catalog = provider.GetRequiredService<FeatureCatalog>();

		// Assert
		Assert.Equal([IN_PROCESS_KEY, nameof(SecondCoordinator)], LeaseRecords(catalog.History).Select(static record => record.Key));
		Assert.Equal([FeatureAction.Selected, FeatureAction.Replaced], LeaseRecords(catalog.History).Select(static record => record.Action));
		Assert.Equal(nameof(SecondCoordinator), Assert.Single(LeaseRecords(catalog.Effective)).Key);
		Assert.DoesNotContain(catalog.Findings, static finding => finding.Seam == FeatureSeams.LEASE_COORDINATOR);
		Assert.Empty(catalog.OpenProblems);
	}

	/// <summary>
	/// Verifies that a keyed builder that selects the first coordinator of the host takes the place of the listed default for the whole container, with its own domain on the record and no problem.
	/// </summary>
	[Fact]
	public void UseLeaseCoordinator_OnAKeyedBuilderAfterTheDefaults_ListsTheReplacementForTheWholeContainer()
	{
		// Arrange
		ServiceCollection services = new();
		_ = services.AddNetTiller();
		_ = services.AddNetTiller(serviceKey: "lab").UseLeaseCoordinator<SecondCoordinator>();
		using ServiceProvider provider = services.BuildServiceProvider();

		// Act
		FeatureCatalog catalog = provider.GetRequiredService<FeatureCatalog>();

		// Assert
		Assert.Equal(new FeatureRecord(FeatureSeams.LEASE_COORDINATOR, nameof(SecondCoordinator), FeatureAction.Replaced, FeatureScope.Container, "lab", FeatureOwners.CORE), Assert.Single(LeaseRecords(catalog.Effective)));
		Assert.DoesNotContain(catalog.Findings, static finding => finding.Seam == FeatureSeams.LEASE_COORDINATOR);
	}

	/// <summary>
	/// Verifies that the default does not hide a real conflict: two builders that both select a coordinator after the defaults are reported, as they are without the listed default.
	/// </summary>
	[Fact]
	public void UseLeaseCoordinator_FromTwoBuildersAfterTheDefaults_StillReportsTheConflict()
	{
		// Arrange
		ServiceCollection services = new();
		_ = services.AddNetTiller().UseLeaseCoordinator<FirstCoordinator>();
		_ = services.AddNetTiller(serviceKey: "lab").UseLeaseCoordinator<SecondCoordinator>();
		using ServiceProvider provider = services.BuildServiceProvider();

		// Act
		FeatureCatalog catalog = provider.GetRequiredService<FeatureCatalog>();

		// Assert
		FeatureFinding problem = Assert.Single(catalog.Findings, static finding => finding.Seam == FeatureSeams.LEASE_COORDINATOR);
		Assert.Equal(FeatureSeverity.Problem, problem.Severity);
		Assert.Equal(nameof(SecondCoordinator), problem.Key);
		Assert.Equal("lab", problem.Domain);
		_ = Assert.Single(catalog.OpenProblems);
	}

	[SuppressMessage("Performance", "CA1812:Avoid uninstantiated internal classes", Justification = "Registered by the dependency injection container under test.")]
	private sealed class FirstCoordinator : IDeviceLeaseCoordinator
	{
		public ValueTask<DeviceLease> AcquireAsync(DeviceLeaseRequest request, CancellationToken cancellationToken = default) => throw new NotSupportedException();
	}

	[SuppressMessage("Performance", "CA1812:Avoid uninstantiated internal classes", Justification = "Registered by the dependency injection container under test.")]
	private sealed class SecondCoordinator : IDeviceLeaseCoordinator
	{
		public ValueTask<DeviceLease> AcquireAsync(DeviceLeaseRequest request, CancellationToken cancellationToken = default) => throw new NotSupportedException();
	}

	private sealed class RecordingCoordinator : IDeviceLeaseCoordinator
	{
		[SuppressMessage("Reliability", "CA2000:Dispose objects before losing scope", Justification = "The caller owns the lease and disposes it.")]
		public ValueTask<DeviceLease> AcquireAsync(DeviceLeaseRequest request, CancellationToken cancellationToken = default) =>
			ValueTask.FromResult(new DeviceLease(request.Key, 1, 1, static () => ValueTask.CompletedTask));
	}
}
