// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Core.Detection;

/// <summary>
/// Tests of <see cref="DetectorBuilderExtensions"/>: the verbs that select the detector of device types, what a client built from the container does with the selection, and what the feature log records.
/// </summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class DetectorVerbTests : IDisposable
{
	private const string SIGNATURE = "SignatureDeviceTypeDetector";

	private const string RECORDING = "RecordingDetector";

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
	/// Verifies that a detector selected with the verb replaces the default registration, and that a client built from the container asks it and returns its result.
	/// </summary>
	/// <returns>A task that completes when the test has run.</returns>
	[Fact]
	public async Task UseDeviceTypeDetector_WithAType_ReplacesTheDefaultAndTheClientUsesIt()
	{
		// Arrange
		ServiceCollection services = NewServices();
		_ = services.AddNetTillerWithDefaultDrivers(Domain).UseSshLikeProtocol().UseDeviceTypeDetector<RecordingDetector>();
		ServiceProvider provider = Build(services);

		// Act
		DeviceTypeDetectionResult result = await provider.GetRequiredService<INetTillerClient>().DetectDeviceTypeAsync(ClientRig.Target, cancellationToken: Ct);

		// Assert
		RecordingDetector detector = Assert.IsType<RecordingDetector>(provider.GetRequiredService<IDeviceTypeDetector>());
		_ = Assert.Single(services, static descriptor => descriptor.ServiceType == typeof(IDeviceTypeDetector) && !descriptor.IsKeyedService);
		Assert.Equal("recorded", result.BestMatch);
		Assert.Equal(1, detector.Calls);
	}

	/// <summary>
	/// Verifies that a detector registered by the application before the registration of NetTiller is replaced too: the verb is a selection, and a selection replaces what the domain had.
	/// </summary>
	[Fact]
	public void UseDeviceTypeDetector_AfterAnApplicationRegisteredOne_ReplacesIt()
	{
		// Arrange
		ServiceCollection services = NewServices();
		services.AddSingleton<IDeviceTypeDetector>(new OtherDetector());
		_ = services.AddNetTillerWithDefaultDrivers(Domain).UseSshLikeProtocol().UseDeviceTypeDetector<RecordingDetector>();

		// Act
		ServiceProvider provider = Build(services);

		// Assert
		_ = Assert.IsType<RecordingDetector>(provider.GetRequiredService<IDeviceTypeDetector>());
		_ = Assert.Single(services, static descriptor => descriptor.ServiceType == typeof(IDeviceTypeDetector) && !descriptor.IsKeyedService);
	}

	/// <summary>
	/// Verifies that a keyed builder selects for its credential domain only: the default domain keeps the signature detector, the keyed client uses the selected one, and a keyed domain without a detector of its own
	/// falls back to the one of the default domain.
	/// </summary>
	/// <returns>A task that completes when the test has run.</returns>
	[Fact]
	public async Task UseDeviceTypeDetector_OnAKeyedBuilder_SelectsForThatDomainOnly()
	{
		// Arrange
		ServiceCollection services = NewServices();
		_ = services.AddNetTillerWithDefaultDrivers(Domain).UseSshLikeProtocol();
		_ = services.AddNetTiller(Domain, "lab").UseSshLikeProtocol().UseDeviceTypeDetector<RecordingDetector>();
		_ = services.AddNetTiller(Domain, "other").UseSshLikeProtocol();
		ServiceProvider provider = Build(services);

		// Act
		DeviceTypeDetectionResult lab = await provider.GetRequiredKeyedService<INetTillerClient>("lab").DetectDeviceTypeAsync(ClientRig.Target, cancellationToken: Ct);
		DeviceTypeDetectionResult other = await provider.GetRequiredKeyedService<INetTillerClient>("other").DetectDeviceTypeAsync(ClientRig.Target, cancellationToken: Ct);
		DeviceTypeDetectionResult unkeyed = await provider.GetRequiredService<INetTillerClient>().DetectDeviceTypeAsync(ClientRig.Target, cancellationToken: Ct);

		// Assert
		_ = Assert.IsType<SignatureDeviceTypeDetector>(provider.GetRequiredService<IDeviceTypeDetector>());
		_ = Assert.IsType<RecordingDetector>(provider.GetRequiredKeyedService<IDeviceTypeDetector>("lab"));
		Assert.Null(provider.GetKeyedService<IDeviceTypeDetector>("other"));
		Assert.Equal("recorded", lab.BestMatch);
		Assert.Equal("vyos", other.BestMatch);
		Assert.Equal("vyos", unkeyed.BestMatch);
	}

	/// <summary>
	/// Verifies that the signature detector can be selected again after another detector, and that the client then reads the signatures of the registry.
	/// </summary>
	/// <returns>A task that completes when the test has run.</returns>
	[Fact]
	public async Task UseSignatureDetector_AfterACustomDetector_SelectsTheSignatureDetectorAgain()
	{
		// Arrange
		ServiceCollection services = NewServices();
		_ = services.AddNetTillerWithDefaultDrivers(Domain).UseSshLikeProtocol().UseDeviceTypeDetector<RecordingDetector>().UseSignatureDetector();
		ServiceProvider provider = Build(services);

		// Act
		DeviceTypeDetectionResult result = await provider.GetRequiredService<INetTillerClient>().DetectDeviceTypeAsync(ClientRig.Target, cancellationToken: Ct);

		// Assert
		_ = Assert.IsType<SignatureDeviceTypeDetector>(provider.GetRequiredService<IDeviceTypeDetector>());
		_ = Assert.Single(services, static descriptor => descriptor.ServiceType == typeof(IDeviceTypeDetector) && !descriptor.IsKeyedService);
		Assert.Equal("vyos", result.BestMatch);
	}

	/// <summary>
	/// Verifies that the selection is recorded for the credential domain, under the owner of the core, with the name of the type as the key: a domain whose detector is the default one records a replacement of it as information,
	/// and a domain that has no selection yet records a plain selection with no finding.
	/// </summary>
	[Fact]
	public void UseDeviceTypeDetector_RecordsTheSelectionForTheCredentialDomain()
	{
		// Arrange
		ServiceCollection services = NewServices();
		_ = services.AddNetTillerWithDefaultDrivers(Domain).UseSshLikeProtocol().UseDeviceTypeDetector<RecordingDetector>();
		_ = services.AddNetTiller(Domain, "lab").UseSshLikeProtocol().UseDeviceTypeDetector<OtherDetector>();
		ServiceProvider provider = Build(services);

		// Act
		FeatureCatalog catalog = provider.GetRequiredService<FeatureCatalog>();

		// Assert
		List<FeatureRecord> history = DetectorRecords(catalog.History);
		Assert.Equal(
			[
				new FeatureRecord(FeatureSeams.DEVICE_TYPE_DETECTOR, SIGNATURE, FeatureAction.Selected, FeatureScope.Domain, null, FeatureOwners.CORE),
				new FeatureRecord(FeatureSeams.DEVICE_TYPE_DETECTOR, RECORDING, FeatureAction.Replaced, FeatureScope.Domain, null, FeatureOwners.CORE),
				new FeatureRecord(FeatureSeams.DEVICE_TYPE_DETECTOR, "OtherDetector", FeatureAction.Selected, FeatureScope.Domain, "lab", FeatureOwners.CORE),
			],
			history);
		FeatureFinding replaced = Assert.Single(catalog.Findings);
		Assert.Equal(FeatureSeverity.Information, replaced.Severity);
		Assert.Equal(RECORDING, replaced.Key);
		Assert.True(catalog.Has(FeatureSeams.DEVICE_TYPE_DETECTOR, RECORDING, null));
		Assert.True(catalog.Has(FeatureSeams.DEVICE_TYPE_DETECTOR, "OtherDetector", "lab"));
	}

	/// <summary>
	/// Verifies that a second selection from the same builder replaces the first as information, so it never fails the start of a host, whoever made the earlier selection; the first of them replaced the default detector, which is information too.
	/// </summary>
	[Fact]
	public void UseSignatureDetector_AfterACustomDetector_RecordsAReplacementAsInformation()
	{
		// Arrange
		ServiceCollection services = NewServices();
		_ = services.AddNetTillerWithDefaultDrivers(Domain).UseSshLikeProtocol().UseDeviceTypeDetector<RecordingDetector>().UseSignatureDetector();
		ServiceProvider provider = Build(services);

		// Act
		FeatureCatalog catalog = provider.GetRequiredService<FeatureCatalog>();
		FeatureRecord inForce = Assert.Single(DetectorRecords(catalog.Effective));
		FeatureFinding finding = catalog.Findings[^1];

		// Assert
		Assert.Equal(SIGNATURE, inForce.Key);
		Assert.Equal(FeatureAction.Replaced, inForce.Action);
		Assert.Equal(2, catalog.Findings.Count);
		Assert.All(catalog.Findings, static item => Assert.Equal(FeatureSeverity.Information, item.Severity));
		Assert.Equal(SIGNATURE, finding.Key);
		Assert.Equal(FeatureSeams.DEVICE_TYPE_DETECTOR, finding.Seam);
		_ = provider.GetRequiredService<IOptions<NetTillerOptions>>().Value;
	}

	/// <summary>
	/// Verifies that the verbs refuse a missing builder.
	/// </summary>
	[Fact]
	public void Verbs_WithAMissingBuilder_Throw()
	{
		// Arrange
		INetTillerBuilder builder = null!;

		// Act
		ArgumentNullException typed = Assert.Throws<ArgumentNullException>(() => builder.UseDeviceTypeDetector<RecordingDetector>());
		ArgumentNullException signature = Assert.Throws<ArgumentNullException>(() => builder.UseSignatureDetector());

		// Assert
		Assert.Equal("builder", typed.ParamName);
		Assert.Equal("builder", signature.ParamName);
	}

	[SuppressMessage("Performance", "CA1812:Avoid uninstantiated internal classes", Justification = "Created by the container under test.")]
	private sealed class RecordingDetector : IDeviceTypeDetector
	{
		public int Calls { get; private set; }

		public Task<DeviceTypeDetectionResult> DetectAsync(DeviceSession session, string? hintedDeviceType, DeviceTypeDetectionOptions options, CancellationToken cancellationToken = default)
		{
			Calls++;
			return Task.FromResult(new DeviceTypeDetectionResult([new DeviceTypeMatch("recorded", 50)], "recorded", 50));
		}
	}

	private sealed class OtherDetector : IDeviceTypeDetector
	{
		public Task<DeviceTypeDetectionResult> DetectAsync(DeviceSession session, string? hintedDeviceType, DeviceTypeDetectionOptions options, CancellationToken cancellationToken = default) =>
			Task.FromResult(new DeviceTypeDetectionResult([], null, 0));
	}
}
