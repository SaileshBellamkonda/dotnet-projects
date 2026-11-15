// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using static GoldBull.NetTiller.Sample.SampleTestSupport;

namespace GoldBull.NetTiller.Sample;

/// <summary>
/// What the verbs of the sample register on a builder, read from the container a host builds: the transport, the platform and the platform over the transport, with one factory for each credential domain however often a
/// verb is called, and the checks of the arguments of the verbs.
/// </summary>
public sealed class SampleVerbTests
{
	private static CancellationToken Ct => TestContext.Current.CancellationToken;

	[Fact]
	public void AddSample_WithTheDefaults_IsAccepted_ByTheValidationOfTheOptions()
	{
		// The sample adds a template provider, which needs the template engine of the host: the engine verb is the host's call.
		ServiceCollection services = new();
		_ = services.AddNetTillerWithDefaultDrivers().UseTextExtractTemplates(static _ => { }).AddSample();
		using ServiceProvider provider = services.BuildServiceProvider();

		NetTillerOptions options = provider.GetRequiredService<IOptions<NetTillerOptions>>().Value;

		// Reading the value above forces the binding and the validation of the options; that read is the check.
		Assert.NotNull(options);
	}

	[Fact]
	public void AddSample_RegistersTheTransportTheDriverAndThePlatformOverTheTransport()
	{
		ServiceCollection services = new();
		_ = services.AddNetTillerWithDefaultDrivers().AddSample();
		using ServiceProvider provider = services.BuildServiceProvider();
		DeviceDriverRegistry registry = provider.GetRequiredService<DeviceDriverRegistry>();

		Assert.Equal([SampleTransportFactory.TRANSPORT_NAME], provider.GetServices<IDeviceTransportFactory>().Select(static factory => factory.Name));
		Assert.DoesNotContain(services, static descriptor => descriptor.ServiceType.IsGenericType && descriptor.ServiceType.GetGenericTypeDefinition() == typeof(IDeviceCapabilityProvider<>));
		Assert.True(registry.TryGetPlatform(SampleNames.DEVICE_TYPE, out PlatformDescriptor? platform));
		Assert.NotNull(platform);
		Assert.Equal([TransportLoginStyle.TransportAuthenticated], platform.AcceptedLogins);
		Assert.Contains(SampleTransportFactory.Descriptor.Login, platform.AcceptedLogins);
		Assert.IsAssignableFrom<DeviceDriver>(registry.Resolve(SampleNames.DEVICE_TYPE));
	}

	[Fact]
	public void DeviceType_NamesThePlatformAndNoTransport()
	{
		Assert.Equal("loopback", SampleNames.DEVICE_TYPE);
		Assert.Equal(SampleNames.PLATFORM, SampleNames.DEVICE_TYPE);
		Assert.DoesNotContain(SampleTransportFactory.TRANSPORT_NAME, SampleNames.DEVICE_TYPE, StringComparison.Ordinal);
	}

	[Fact]
	public void AddSample_CalledTwice_RegistersOneFactory()
	{
		ServiceCollection services = new();
		INetTillerBuilder builder = services.AddNetTillerWithDefaultDrivers();
		_ = builder.AddSample().AddSample();
		using ServiceProvider provider = services.BuildServiceProvider();

		IDeviceTransportFactory factory = Assert.Single(provider.GetServices<IDeviceTransportFactory>());

		Assert.Equal("sample", factory.Name);
		Assert.Single(provider.GetServices<ISecretDecoder>());
	}

	[Fact]
	public void AddSampleEnvironmentSecrets_WithTwoDifferentDecoders_ReportsTheConflictOfTheScheme()
	{
		ServiceCollection services = new();
		_ = services.AddNetTillerWithDefaultDrivers().AddSampleEnvironmentSecrets(new EnvironmentSecretDecoder()).AddSampleEnvironmentSecrets(new EnvironmentSecretDecoder());
		using ServiceProvider provider = services.BuildServiceProvider();

		OptionsValidationException failure = Assert.Throws<OptionsValidationException>(() => provider.GetRequiredService<IOptions<NetTillerOptions>>().Value);

		Assert.Contains("'env'", Assert.Single(failure.Failures), StringComparison.Ordinal);
	}

	[Fact]
	public void AddSample_ForTwoCredentialDomains_RegistersTheTransportForEach()
	{
		ServiceCollection services = new();
		SampleParts sample = new();
		_ = services.AddNetTillerWithDefaultDrivers().AddSampleParts(sample);
		_ = services.AddNetTiller(serviceKey: "lab").AddSampleParts(sample);
		using ServiceProvider provider = services.BuildServiceProvider();

		Assert.Equal("sample", Assert.Single(provider.GetServices<IDeviceTransportFactory>()).Name);
		Assert.Equal("sample", Assert.Single(provider.GetKeyedServices<IDeviceTransportFactory>("lab")).Name);
	}

	[Fact]
	public void UseSampleProtocol_RegistersTheDescriptorOfTheSampleTransport_ForEachDomain()
	{
		ServiceCollection services = new();
		_ = services.AddNetTillerWithDefaultDrivers().UseSampleProtocol();
		_ = services.AddNetTiller(serviceKey: "lab").UseSampleProtocol();
		using ServiceProvider provider = services.BuildServiceProvider();

		TransportDescriptor descriptor = SampleTransportFactory.Descriptor;

		Assert.Same(descriptor, provider.GetRequiredService<TransportDescriptor>());
		Assert.Same(descriptor, provider.GetRequiredKeyedService<TransportDescriptor>("lab"));
		Assert.Equal("sample", descriptor.Key);
		Assert.Null(descriptor.DefaultPort);
		Assert.False(descriptor.RequiresUsername);
		Assert.Equal(TransportSecretKinds.None, descriptor.AcceptedSecrets);
		Assert.True(descriptor.SupportsFileChannel);
		Assert.True(descriptor.SupportsShelllessConnection);
		Assert.Equal(NetTillerTelemetryNames.PROTOCOL_OTHER, descriptor.TelemetryName);
	}

	[Fact]
	public async Task UseSampleProtocol_ConnectsToTheDeviceItWasGiven_OrToANewOneWithTheDefaultPrompt()
	{
		LoopbackDevice own = new("lab> ");
		ServiceCollection withDevice = new();
		_ = withDevice.AddNetTillerWithDefaultDrivers().UseSampleProtocol(own);
		ServiceCollection withoutDevice = new();
		_ = withoutDevice.AddNetTillerWithDefaultDrivers().UseSampleProtocol();
		using ServiceProvider givenProvider = withDevice.BuildServiceProvider();
		using ServiceProvider defaultProvider = withoutDevice.BuildServiceProvider();

		await using IDeviceTransport given = await Assert.Single(givenProvider.GetServices<IDeviceTransportFactory>()).CreateAsync(Request(), Ct);
		await using IDeviceTransport defaulted = await Assert.Single(defaultProvider.GetServices<IDeviceTransportFactory>()).CreateAsync(Request(), Ct);

		Assert.Equal(1, own.Connections);
		Assert.Contains("lab>", await ReadUntilAsync(given, static text => text.Contains("lab>", StringComparison.Ordinal)), StringComparison.Ordinal);
		Assert.Contains(LoopbackDevice.DEFAULT_PROMPT.Trim(), await ReadUntilAsync(defaulted, static text => text.Contains(LoopbackDevice.DEFAULT_PROMPT.Trim(), StringComparison.Ordinal)), StringComparison.Ordinal);
	}

	[Fact]
	public void AddSample_WithoutABuilder_Throws() => _ = Assert.Throws<ArgumentNullException>(static () => SampleBuilderExtensions.AddSample(null!));

	[Fact]
	public void UseSampleProtocol_WithoutABuilder_Throws() => _ = Assert.Throws<ArgumentNullException>(static () => SampleBuilderExtensions.UseSampleProtocol(null!));

	[Fact]
	public void TheVerbsOfTheRootBuilder_WithoutABuilder_Throw()
	{
		_ = Assert.Throws<ArgumentNullException>(static () => SampleBuilderExtensions.AddSampleDriver(null!));
		_ = Assert.Throws<ArgumentNullException>(static () => SampleBuilderExtensions.AddSampleTemplates(null!));
		_ = Assert.Throws<ArgumentNullException>(static () => SampleBuilderExtensions.AddSampleConfigRules(null!));
		_ = Assert.Throws<ArgumentNullException>(static () => SampleBuilderExtensions.AddSampleInventorySource(null!));
		_ = Assert.Throws<ArgumentNullException>(static () => SampleBuilderExtensions.AddSampleEnvironmentSecrets(null!));
		_ = Assert.Throws<ArgumentNullException>(static () => SampleBuilderExtensions.AddSampleFileSecrets(null!, new FileSecretDecoder(Path.GetTempPath())));
	}

	[Fact]
	public void AddSampleFileSecrets_WithoutADecoder_Throws()
	{
		ServiceCollection services = new();
		INetTillerBuilder builder = services.AddNetTillerWithDefaultDrivers();

		_ = Assert.Throws<ArgumentNullException>(() => builder.AddSampleFileSecrets(null!));
	}

	[Fact]
	public void TheVerbsOfTheScopeBuilders_WithoutTheirArguments_Throw()
	{
		ServiceCollection services = new();
		_ = services.AddNetTillerWithDefaultDrivers()
			.ConfigureObservability(static scope =>
			{
				_ = Assert.Throws<ArgumentNullException>(() => SampleScopeBuilderExtensions.AddSampleTranscriptSink(null!, new RecordingTranscriptSink()));
				_ = Assert.Throws<ArgumentNullException>(() => scope.AddSampleTranscriptSink(null!));
			})
			.ConfigureGovernance(static scope =>
			{
				_ = Assert.Throws<ArgumentNullException>(() => SampleScopeBuilderExtensions.AddSampleAuditSink(null!, new RecordingAuditSink()));
				_ = Assert.Throws<ArgumentNullException>(() => scope.AddSampleAuditSink(null!));
				_ = Assert.Throws<ArgumentNullException>(() => SampleScopeBuilderExtensions.AddSampleApprovalHook(null!, new RecordingApprovalHook()));
				_ = Assert.Throws<ArgumentNullException>(() => scope.AddSampleApprovalHook(null!));
				_ = Assert.Throws<ArgumentNullException>(() => SampleScopeBuilderExtensions.AddSampleCommandPolicy(null!));
			});
	}
}
