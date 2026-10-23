// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Core.Detection;

/// <summary>
/// Tests of the signature detector as a default group of NetTiller.Core: the first <c>AddNetTiller</c> of a collection selects it once and the feature catalog lists it, a verb of the host that comes later replaces it, and
/// <c>RemoveDefaults</c> leaves it, or its replacement, in place.
/// </summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class DefaultDetectorGroupTests : IDisposable
{
	private const string SIGNATURE = "SignatureDeviceTypeDetector";

	private const string HOST = "HostDetector";

	private readonly ManualTimeProvider _time = new();

	private readonly List<ServiceProvider> _providers = [];

	private static CancellationToken Ct => TestContext.Current.CancellationToken;

	/// <inheritdoc/>
	public void Dispose()
	{
		foreach (ServiceProvider provider in _providers)
		{
			provider.Dispose();
		}
	}

	private static void Domain(NetTillerOptions options)
	{
		options.DeviceType = "linux";
		options.Username = "netops";
		options.Password = TestSessions.PASSWORD;
		options.Port = 22;
	}

	private ServiceCollection NewServices()
	{
		ServiceCollection services = new();
		services.AddSingleton<TimeProvider>(_time);
		services.AddSingleton<IDeviceSessionFactory>(new FakeDeviceSessionFactory(_ => DetectionDevices.Vyos.Attach(_time)));
		return services;
	}

	private ServiceProvider Build(IServiceCollection services)
	{
		ServiceProvider provider = services.BuildServiceProvider();
		_providers.Add(provider);
		return provider;
	}

	private static List<FeatureRecord> DetectorRecords(IEnumerable<FeatureRecord> records) => [.. records.Where(static record => record.Seam == FeatureSeams.DEVICE_TYPE_DETECTOR)];

	/// <summary>
	/// Verifies that the first <c>AddNetTiller</c> lists the signature detector in the catalog as a selection of the default domain, under the owner of NetTiller.Core, without a finding.
	/// </summary>
	[Fact]
	public void AddNetTiller_OnAnEmptyCollection_ListsTheSignatureDetectorUnderTheOwnerOfNetTillerCore()
	{
		// Arrange
		ServiceCollection services = NewServices();
		_ = services.AddNetTiller(Domain).UseSshLikeProtocol();
		ServiceProvider provider = Build(services);

		// Act
		FeatureCatalog catalog = provider.GetRequiredService<FeatureCatalog>();

		// Assert
		FeatureRecord inForce = Assert.Single(DetectorRecords(catalog.Effective));
		Assert.Equal(new FeatureRecord(FeatureSeams.DEVICE_TYPE_DETECTOR, SIGNATURE, FeatureAction.Selected, FeatureScope.Domain, null, FeatureOwners.CORE), inForce);
		Assert.Equal(FeatureOwners.CORE, inForce.Owner);
		Assert.DoesNotContain(catalog.Findings, static finding => finding.Seam == FeatureSeams.DEVICE_TYPE_DETECTOR);
		Assert.True(catalog.Has(FeatureSeams.DEVICE_TYPE_DETECTOR, SIGNATURE, null));
		_ = Assert.IsType<SignatureDeviceTypeDetector>(provider.GetRequiredService<IDeviceTypeDetector>());
	}

	/// <summary>
	/// Verifies that a client built from the container detects with the default, and that the detection reads the signatures of the driver registry.
	/// </summary>
	/// <returns>A task that completes when the test has run.</returns>
	[Fact]
	public async Task DetectDeviceTypeAsync_OnAClientOfAddNetTiller_DetectsWithTheSignatureDetector()
	{
		// Arrange
		ServiceCollection services = NewServices();
		_ = services.AddNetTillerWithDefaultDrivers(Domain).UseSshLikeProtocol();
		ServiceProvider provider = Build(services);

		// Act
		DeviceTypeDetectionResult result = await provider.GetRequiredService<INetTillerClient>().DetectDeviceTypeAsync(ClientRig.Target, cancellationToken: Ct);

		// Assert
		Assert.Equal("vyos", result.BestMatch);
	}

	/// <summary>
	/// Verifies that calling <c>AddNetTiller</c> again, for the default domain or for a key, lists the signature detector once.
	/// </summary>
	[Fact]
	public void AddNetTiller_CalledAgainOrForAKey_ListsTheSignatureDetectorOnce()
	{
		// Arrange
		ServiceCollection services = NewServices();

		// Act
		_ = services.AddNetTiller(Domain).UseSshLikeProtocol();
		_ = services.AddNetTiller(Domain);
		_ = services.AddNetTiller(Domain, "lab").UseSshLikeProtocol();
		ServiceProvider provider = Build(services);

		// Assert
		FeatureCatalog catalog = provider.GetRequiredService<FeatureCatalog>();
		_ = Assert.Single(DetectorRecords(catalog.History));
		_ = Assert.Single(services, static descriptor => descriptor.ServiceType == typeof(IDeviceTypeDetector));
	}

	/// <summary>
	/// Verifies that a keyed call that is the first of the collection selects the detector for the default domain, which is where a keyed domain without a detector of its own reads it.
	/// </summary>
	[Fact]
	public void AddNetTiller_WithAKeyFirst_SelectsTheSignatureDetectorForTheDefaultDomain()
	{
		// Arrange
		ServiceCollection services = NewServices();
		_ = services.AddNetTiller(Domain, "lab").UseSshLikeProtocol();
		ServiceProvider provider = Build(services);

		// Act
		FeatureCatalog catalog = provider.GetRequiredService<FeatureCatalog>();

		// Assert
		FeatureRecord inForce = Assert.Single(DetectorRecords(catalog.Effective));
		Assert.Null(inForce.Domain);
		_ = Assert.IsType<SignatureDeviceTypeDetector>(provider.GetRequiredService<IDeviceTypeDetector>());
	}

	/// <summary>
	/// Verifies that a verb of the host that comes after the defaults replaces the signature detector, recorded as a replacement with information only, and that the client uses the replacement.
	/// </summary>
	/// <returns>A task that completes when the test has run.</returns>
	[Fact]
	public async Task UseDeviceTypeDetector_AfterTheDefaults_ReplacesTheSignatureDetectorWithInformation()
	{
		// Arrange
		ServiceCollection services = NewServices();
		_ = services.AddNetTiller(Domain).UseSshLikeProtocol().UseDeviceTypeDetector<HostDetector>();
		ServiceProvider provider = Build(services);

		// Act
		FeatureCatalog catalog = provider.GetRequiredService<FeatureCatalog>();
		DeviceTypeDetectionResult result = await provider.GetRequiredService<INetTillerClient>().DetectDeviceTypeAsync(ClientRig.Target, cancellationToken: Ct);

		// Assert
		Assert.Equal(
			[
				new FeatureRecord(FeatureSeams.DEVICE_TYPE_DETECTOR, SIGNATURE, FeatureAction.Selected, FeatureScope.Domain, null, FeatureOwners.CORE),
				new FeatureRecord(FeatureSeams.DEVICE_TYPE_DETECTOR, HOST, FeatureAction.Replaced, FeatureScope.Domain, null, FeatureOwners.CORE),
			],
			DetectorRecords(catalog.History));
		FeatureRecord inForce = Assert.Single(DetectorRecords(catalog.Effective));
		Assert.Equal(HOST, inForce.Key);
		FeatureFinding finding = Assert.Single(catalog.Findings, static finding => finding.Seam == FeatureSeams.DEVICE_TYPE_DETECTOR);
		Assert.Equal(FeatureSeverity.Information, finding.Severity);
		Assert.Equal(HOST, finding.Key);
		Assert.Empty(catalog.OpenProblems);
		Assert.Equal("host", result.BestMatch);
		_ = provider.GetRequiredService<IOptions<NetTillerOptions>>().Value;
	}

	/// <summary>
	/// Verifies that a keyed builder selects for its own domain, which the default selection of the default domain does not touch: both are in force, and nothing is replaced.
	/// </summary>
	[Fact]
	public void UseDeviceTypeDetector_OnAKeyedBuilder_LeavesTheSelectionOfTheDefaultDomainInForce()
	{
		// Arrange
		ServiceCollection services = NewServices();
		_ = services.AddNetTiller(Domain).UseSshLikeProtocol();
		_ = services.AddNetTiller(Domain, "lab").UseSshLikeProtocol().UseDeviceTypeDetector<HostDetector>();
		ServiceProvider provider = Build(services);

		// Act
		FeatureCatalog catalog = provider.GetRequiredService<FeatureCatalog>();

		// Assert
		Assert.Equal(
			[
				new FeatureRecord(FeatureSeams.DEVICE_TYPE_DETECTOR, SIGNATURE, FeatureAction.Selected, FeatureScope.Domain, null, FeatureOwners.CORE),
				new FeatureRecord(FeatureSeams.DEVICE_TYPE_DETECTOR, HOST, FeatureAction.Selected, FeatureScope.Domain, "lab", FeatureOwners.CORE),
			],
			DetectorRecords(catalog.Effective));
		Assert.DoesNotContain(catalog.Findings, static finding => finding.Seam == FeatureSeams.DEVICE_TYPE_DETECTOR);
	}

	/// <summary>
	/// Verifies that <c>RemoveDefaults</c> leaves the signature detector in place, in the container and in the catalog.
	/// </summary>
	[Fact]
	public void RemoveDefaults_AfterTheDefaults_LeavesTheSignatureDetectorInPlace()
	{
		// Arrange
		ServiceCollection services = NewServices();
		_ = services.AddNetTiller(Domain).UseSshLikeProtocol().RemoveDefaults();
		ServiceProvider provider = Build(services);

		// Act
		FeatureCatalog catalog = provider.GetRequiredService<FeatureCatalog>();

		// Assert
		_ = Assert.IsType<SignatureDeviceTypeDetector>(provider.GetRequiredService<IDeviceTypeDetector>());
		Assert.True(catalog.Has(FeatureSeams.DEVICE_TYPE_DETECTOR, SIGNATURE, null));
		Assert.DoesNotContain(catalog.History, static record => record.Seam == FeatureSeams.DEVICE_TYPE_DETECTOR && record.Action == FeatureAction.Removed);
	}

	/// <summary>
	/// Verifies that <c>RemoveDefaults</c> leaves the replacement of the host alone, whichever side of the removal the selection is on, and that a later <c>AddNetTiller</c> does not bring the signature detector back.
	/// </summary>
	/// <param name="removeFirst"><see langword="true"/> when <c>RemoveDefaults</c> is called before the host selects its detector.</param>
	[Theory]
	[InlineData(true)]
	[InlineData(false)]
	public void RemoveDefaults_WithAReplacement_LeavesTheReplacementAlone(bool removeFirst)
	{
		// Arrange
		ServiceCollection services = NewServices();
		INetTillerBuilder builder = services.AddNetTiller(Domain).UseSshLikeProtocol();

		// Act
		if (removeFirst)
		{
			_ = builder.RemoveDefaults().UseDeviceTypeDetector<HostDetector>();
		}
		else
		{
			_ = builder.UseDeviceTypeDetector<HostDetector>().RemoveDefaults();
		}

		_ = services.AddNetTiller(Domain);
		ServiceProvider provider = Build(services);

		// Assert
		FeatureCatalog catalog = provider.GetRequiredService<FeatureCatalog>();
		_ = Assert.IsType<HostDetector>(provider.GetRequiredService<IDeviceTypeDetector>());
		_ = Assert.Single(services, static descriptor => descriptor.ServiceType == typeof(IDeviceTypeDetector) && !descriptor.IsKeyedService);
		Assert.Equal(HOST, Assert.Single(DetectorRecords(catalog.Effective)).Key);
	}

	/// <summary>
	/// Verifies that a detector the application registered before <c>AddNetTiller</c> keeps its place and is not listed as a selection, because the default group only fills a place that nothing holds.
	/// </summary>
	[Fact]
	public void AddNetTiller_WithADetectorRegisteredBefore_KeepsItAndListsNothing()
	{
		// Arrange
		ServiceCollection services = NewServices();
		HostDetector registered = new();
		services.AddSingleton<IDeviceTypeDetector>(registered);
		_ = services.AddNetTiller(Domain).UseSshLikeProtocol();
		ServiceProvider provider = Build(services);

		// Act
		FeatureCatalog catalog = provider.GetRequiredService<FeatureCatalog>();

		// Assert
		Assert.Same(registered, provider.GetRequiredService<IDeviceTypeDetector>());
		Assert.Empty(DetectorRecords(catalog.History));
	}

	/// <summary>
	/// Verifies that a detector registered for a key before <c>AddNetTiller</c> does not stop the default group from filling the place of the default domain, as a registration with a key never stopped the default one.
	/// </summary>
	[Fact]
	public void AddNetTiller_WithAKeyedDetectorRegisteredBefore_StillSelectsTheSignatureDetector()
	{
		// Arrange
		ServiceCollection services = NewServices();
		HostDetector keyed = new();
		services.AddKeyedSingleton<IDeviceTypeDetector>("lab", keyed);
		_ = services.AddNetTiller(Domain).UseSshLikeProtocol();
		ServiceProvider provider = Build(services);

		// Act
		FeatureCatalog catalog = provider.GetRequiredService<FeatureCatalog>();

		// Assert
		_ = Assert.IsType<SignatureDeviceTypeDetector>(provider.GetRequiredService<IDeviceTypeDetector>());
		Assert.Same(keyed, provider.GetRequiredKeyedService<IDeviceTypeDetector>("lab"));
		Assert.Equal(SIGNATURE, Assert.Single(DetectorRecords(catalog.Effective)).Key);
	}

	[SuppressMessage("Performance", "CA1812:Avoid uninstantiated internal classes", Justification = "Created by the container under test.")]
	private sealed class HostDetector : IDeviceTypeDetector
	{
		public Task<DeviceTypeDetectionResult> DetectAsync(DeviceSession session, string? hintedDeviceType, DeviceTypeDetectionOptions options, CancellationToken cancellationToken = default) =>
			Task.FromResult(new DeviceTypeDetectionResult([new DeviceTypeMatch("host", 50)], "host", 50));
	}
}
