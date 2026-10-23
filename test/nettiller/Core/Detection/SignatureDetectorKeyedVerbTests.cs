// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Core.Detection;

/// <summary>
/// Tests of <see cref="DetectorBuilderExtensions.UseSignatureDetector"/> on a keyed builder: the selection is made for the service key only, it replaces what the key had, and the feature log records it under the key.
/// </summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class SignatureDetectorKeyedVerbTests : IDisposable
{
	private const string LAB = "lab";

	private const string OTHER = "other";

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

	private ServiceCollection NewServices(DetectionDevice? device = null)
	{
		DetectionDevice behind = device ?? DetectionDevices.Vyos;
		ServiceCollection services = new();
		services.AddSingleton<TimeProvider>(_time);
		services.AddSingleton<IDeviceSessionFactory>(new FakeDeviceSessionFactory(_ => behind.Attach(_time)));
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
	/// Verifies that the signature detector selected on a keyed builder serves the keyed client only: the client of the key reads the signatures of the registry, and the default domain keeps the detector it selected.
	/// </summary>
	/// <returns>A task that completes when the test has run.</returns>
	[Fact]
	public async Task UseSignatureDetector_OnAKeyedBuilder_SelectsTheSignatureDetectorForThatKeyOnly()
	{
		// Arrange
		ServiceCollection services = NewServices();
		_ = services.AddNetTillerWithDefaultDrivers(Domain).UseSshLikeProtocol().UseDeviceTypeDetector<RecordingDetector>();
		_ = services.AddNetTiller(Domain, LAB).UseSshLikeProtocol().UseSignatureDetector();
		ServiceProvider provider = Build(services);

		// Act
		DeviceTypeDetectionResult lab = await provider.GetRequiredKeyedService<INetTillerClient>(LAB).DetectDeviceTypeAsync(ClientRig.Target, cancellationToken: Ct);
		DeviceTypeDetectionResult unkeyed = await provider.GetRequiredService<INetTillerClient>().DetectDeviceTypeAsync(ClientRig.Target, cancellationToken: Ct);

		// Assert
		_ = Assert.IsType<SignatureDeviceTypeDetector>(provider.GetRequiredKeyedService<IDeviceTypeDetector>(LAB));
		_ = Assert.IsType<RecordingDetector>(provider.GetRequiredService<IDeviceTypeDetector>());
		Assert.Equal("vyos", lab.BestMatch);
		Assert.Equal("recorded", unkeyed.BestMatch);
	}

	/// <summary>
	/// Verifies that the signature detector selected on a keyed builder replaces the detector that key had, whoever selected it, and leaves the registrations of the other keys alone.
	/// </summary>
	[Fact]
	public void UseSignatureDetector_OnAKeyedBuilderAfterACustomDetector_ReplacesOnlyTheRegistrationOfThatKey()
	{
		// Arrange
		ServiceCollection services = NewServices();
		_ = services.AddNetTillerWithDefaultDrivers(Domain, LAB).UseSshLikeProtocol().UseDeviceTypeDetector<RecordingDetector>().UseSignatureDetector();
		_ = services.AddNetTiller(Domain, OTHER).UseSshLikeProtocol().UseDeviceTypeDetector<RecordingDetector>();

		// Act
		ServiceProvider provider = Build(services);

		// Assert
		_ = Assert.Single(services, static descriptor => descriptor.ServiceType == typeof(IDeviceTypeDetector) && descriptor.IsKeyedService && Equals(descriptor.ServiceKey, LAB));
		_ = Assert.Single(services, static descriptor => descriptor.ServiceType == typeof(IDeviceTypeDetector) && descriptor.IsKeyedService && Equals(descriptor.ServiceKey, OTHER));
		_ = Assert.IsType<SignatureDeviceTypeDetector>(provider.GetRequiredKeyedService<IDeviceTypeDetector>(LAB));
		_ = Assert.IsType<RecordingDetector>(provider.GetRequiredKeyedService<IDeviceTypeDetector>(OTHER));
	}

	/// <summary>
	/// Verifies that the signature detector of a keyed builder is created over the driver registry of the container and not over the built-in one: a platform that only the registry of the container knows, with a signature added
	/// to it through the drivers scope, is what the keyed client reports for a device that answers the signature.
	/// </summary>
	/// <returns>A task that completes when the test has run.</returns>
	[Fact]
	public async Task UseSignatureDetector_OnAKeyedBuilder_ReadsTheSignaturesOfTheRegistryOfTheContainer()
	{
		// Arrange
		const string PLATFORM = "acme_os";
		DetectionSignature signature = new() { Command = "show version", Pattern = "Acme OS", Priority = 90 };
		DetectionDevice acme = new(PLATFORM, string.Empty, "\r\nhost$ ", new Dictionary<string, string> { ["show version"] = "Acme OS 1.0" }, "unknown command", 90);
		ServiceCollection services = NewServices(acme);
		_ = services.AddNetTillerWithDefaultDrivers(Domain, LAB).UseSshLikeProtocol()
			.ConfigureDrivers(drivers => drivers.Add(DriverScopes.OWNER, DriverScopes.Definition(PLATFORM)).AddDetectionSignature(PLATFORM, signature))
			.UseSignatureDetector();
		ServiceProvider provider = Build(services);

		// Act
		DeviceTypeDetectionResult result = await provider.GetRequiredKeyedService<INetTillerClient>(LAB).DetectDeviceTypeAsync(ClientRig.Target, cancellationToken: Ct);

		// Assert
		Assert.False(DeviceDriverRegistry.Default.IsSupported(PLATFORM));
		Assert.Equal(PLATFORM, result.BestMatch);
		Assert.Equal(90, result.BestAccuracy);
	}

	/// <summary>
	/// Verifies that the selection of the signature detector on a keyed builder is recorded under the key, that a second selection for the key replaces the first as information, and that the record of the other key is untouched.
	/// </summary>
	[Fact]
	public void UseSignatureDetector_OnAKeyedBuilder_RecordsTheSelectionUnderTheKey()
	{
		// Arrange
		ServiceCollection services = NewServices();
		_ = services.AddNetTillerWithDefaultDrivers(Domain, LAB).UseSshLikeProtocol().UseDeviceTypeDetector<RecordingDetector>().UseSignatureDetector();
		_ = services.AddNetTiller(Domain, OTHER).UseSshLikeProtocol().UseDeviceTypeDetector<RecordingDetector>();
		ServiceProvider provider = Build(services);

		// Act
		FeatureCatalog catalog = provider.GetRequiredService<FeatureCatalog>();
		List<FeatureRecord> effective = DetectorRecords(catalog.Effective);
		FeatureFinding finding = Assert.Single(catalog.Findings, static found => found.Seam == FeatureSeams.DEVICE_TYPE_DETECTOR);

		// Assert
		Assert.Equal(3, effective.Count);
		Assert.Contains(new FeatureRecord(FeatureSeams.DEVICE_TYPE_DETECTOR, SIGNATURE, FeatureAction.Selected, FeatureScope.Domain, null, FeatureOwners.CORE), effective);
		Assert.Contains(new FeatureRecord(FeatureSeams.DEVICE_TYPE_DETECTOR, SIGNATURE, FeatureAction.Replaced, FeatureScope.Domain, LAB, FeatureOwners.CORE), effective);
		Assert.Contains(new FeatureRecord(FeatureSeams.DEVICE_TYPE_DETECTOR, RECORDING, FeatureAction.Selected, FeatureScope.Domain, OTHER, FeatureOwners.CORE), effective);
		Assert.Equal(FeatureSeverity.Information, finding.Severity);
		Assert.True(catalog.Has(FeatureSeams.DEVICE_TYPE_DETECTOR, SIGNATURE, LAB));
		Assert.False(catalog.Has(FeatureSeams.DEVICE_TYPE_DETECTOR, RECORDING, LAB));
		Assert.True(catalog.Has(FeatureSeams.DEVICE_TYPE_DETECTOR, SIGNATURE, null));
		Assert.False(catalog.Has(FeatureSeams.DEVICE_TYPE_DETECTOR, RECORDING, null));
	}

	[SuppressMessage("Performance", "CA1812:Avoid uninstantiated internal classes", Justification = "Created by the container under test.")]
	private sealed class RecordingDetector : IDeviceTypeDetector
	{
		public Task<DeviceTypeDetectionResult> DetectAsync(DeviceSession session, string? hintedDeviceType, DeviceTypeDetectionOptions options, CancellationToken cancellationToken = default) =>
			Task.FromResult(new DeviceTypeDetectionResult([new DeviceTypeMatch("recorded", 50)], "recorded", 50));
	}
}
