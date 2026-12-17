// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Core.Features;

public sealed partial class DefaultSetTests
{
	#region RemoveDefaults

	/// <summary>
	/// Verifies that <c>RemoveDefaults</c> on the default builder removes the groups that have a remover, the group of the container and the group of the default domain, and leaves the groups that have none.
	/// </summary>
	[Fact]
	public void RemoveDefaults_OnTheDefaultBuilder_RemovesTheRemovableGroupsAndLeavesTheOthers()
	{
		// Arrange
		ServiceCollection services = new();
		Probe probe = new();
		_ = probe.Seed(services);
		INetTillerBuilder builder = services.AddNetTiller();
		probe.Events.Clear();

		// Act
		_ = builder.RemoveDefaults();

		// Assert
		Assert.Equal(["remove container-removable -", "remove domain-removable -"], probe.Events);
		Assert.Empty(MarkersOf(services, CONTAINER_REMOVABLE));
		Assert.Empty(MarkersOf(services, DOMAIN_REMOVABLE));
		Assert.Equal([UNKEYED], MarkersOf(services, EXCLUSIVE_DEFAULT));
		Assert.Equal([UNKEYED], MarkersOf(services, SECURITY));
	}

	/// <summary>
	/// Verifies that <c>RemoveDefaults</c> on a keyed builder removes the group of the container, which belongs to every domain, and the group of the domain of that key only: the other domains keep theirs.
	/// </summary>
	[Fact]
	public void RemoveDefaults_OnAKeyedBuilder_RemovesTheContainerGroupAndTheDomainGroupOfThatKeyOnly()
	{
		// Arrange
		ServiceCollection services = new();
		Probe probe = new();
		_ = probe.Seed(services);
		_ = services.AddNetTiller();
		_ = services.AddNetTiller(serviceKey: "edge");
		INetTillerBuilder lab = services.AddNetTiller(serviceKey: LAB);
		probe.Events.Clear();

		// Act
		_ = lab.RemoveDefaults();

		// Assert
		Assert.Equal(["remove container-removable lab", "remove domain-removable lab"], probe.Events);
		Assert.Empty(MarkersOf(services, CONTAINER_REMOVABLE));
		Assert.Equal([UNKEYED, "edge"], MarkersOf(services, DOMAIN_REMOVABLE));
		Assert.Equal([UNKEYED], MarkersOf(services, EXCLUSIVE_DEFAULT));
	}

	/// <summary>
	/// Verifies that the registrations <c>RemoveDefaults</c> removes are those of the removable groups and nothing else: validators, options, the clock, the telemetry, the drivers and every other registration of NetTiller stay,
	/// whatever the host registered before and after.
	/// </summary>
	[Fact]
	public void RemoveDefaults_WithTheGroupsOfTheTest_RemovesOnlyTheRegistrationsOfTheRemovableGroups()
	{
		// Arrange
		ServiceCollection services = new();
		Probe probe = new();
		_ = probe.Seed(services);
		_ = services.AddSingleton(new Marker("host-before", null));
		INetTillerBuilder builder = services.AddNetTiller(Options());
		_ = services.AddSingleton(new Marker("host-after", null));
		List<string> removed = [.. RegistrationSet.Of(services)];

		// Act
		_ = builder.RemoveDefaults();

		// Assert
		foreach (string line in RegistrationSet.Of(services))
		{
			Assert.True(removed.Remove(line), "RemoveDefaults added a registration: " + line);
		}

		Assert.Equal(2, removed.Count);
		Assert.All(removed, static line => Assert.EndsWith("DefaultSetTests+Marker", line, StringComparison.Ordinal));
		Assert.Empty(MarkersOf(services, CONTAINER_REMOVABLE));
		Assert.Empty(MarkersOf(services, DOMAIN_REMOVABLE));
		Assert.Equal([UNKEYED], MarkersOf(services, "host-before"));
		Assert.Equal([UNKEYED], MarkersOf(services, "host-after"));
		Assert.Equal([UNKEYED], MarkersOf(services, EXCLUSIVE_DEFAULT));
		Assert.Equal([UNKEYED], MarkersOf(services, SECURITY));
	}

	/// <summary>
	/// Verifies that <c>RemoveDefaults</c> with the groups of NetTiller.Core leaves the signature detector and the in-process lease, which cannot be removed that way, in the container and in the catalog, and removes the file
	/// transcript sink of the default domain only.
	/// </summary>
	[Fact]
	public void RemoveDefaults_WithTheGroupsOfNetTillerCore_LeavesTheExclusiveDefaultsAndRemovesTheFileSinkOfTheDomain()
	{
		// Arrange
		ServiceCollection services = new();
		INetTillerBuilder builder = services.AddNetTiller(Options()).UseSshLikeProtocol();
		_ = services.AddNetTiller(serviceKey: LAB);
		string[] exclusiveBefore = ExclusiveDefaultsOf(services);

		// Act
		_ = builder.RemoveDefaults();
		using ServiceProvider provider = services.BuildServiceProvider();

		// Assert
		FeatureCatalog catalog = provider.GetRequiredService<FeatureCatalog>();
		Assert.Equal(2, exclusiveBefore.Length);
		string[] exclusiveAfter = ExclusiveDefaultsOf(services);
		Assert.Equal(exclusiveBefore, exclusiveAfter);
		Assert.True(catalog.Has(FeatureSeams.DEVICE_TYPE_DETECTOR, "SignatureDeviceTypeDetector", null));
		Assert.False(catalog.Has(FeatureSeams.TRANSCRIPT_SINK, "file-transcript-sink", null));
		Assert.True(catalog.Has(FeatureSeams.TRANSCRIPT_SINK, "file-transcript-sink", LAB));
	}

	/// <summary>
	/// Verifies, on a container that is built, what survives <c>RemoveDefaults</c>: the validators and the options, the clock, the telemetry, the generic driver, the built-in redaction rules, the in-process lease and the signature
	/// detector; and what goes: the built-in volatile-line rules, so the normalizer keeps the lines that the rules would strip.
	/// </summary>
	[Fact]
	public void RemoveDefaults_ThenBuild_KeepsValidatorsOptionsClockTelemetryGenericDriverRedactionAndTheExclusiveDefaults()
	{
		// Arrange
		ServiceCollection services = new();
		Probe probe = new();
		_ = DefaultSet.For(services, [.. probe.Groups, .. DefaultGroups.Core]);
		_ = services.AddNetTiller(Options()).UseSshLikeProtocol().RemoveDefaults();
		using ServiceProvider provider = services.BuildServiceProvider(new ServiceProviderOptions { ValidateOnBuild = true, ValidateScopes = true });

		// Act
		NetTillerOptions options = provider.GetRequiredService<IOptions<NetTillerOptions>>().Value;
		Type[] validators = [.. provider.GetServices<IValidateOptions<NetTillerOptions>>().Select(static validator => validator.GetType())];
		string redacted = ConfigRedactor.Redact("enable password hunter2");
		string normalized = provider.GetRequiredService<ConfigNormalizer>().Normalize("hostname r1\n! System uptime is 3 weeks, 1 day\n", "generic");

		// Assert
		Assert.Equal("ops", options.Username);
		Assert.Contains(typeof(NetTillerOptionsValidator), validators);
		Assert.Contains(typeof(DriverExtensionValidator), validators);
		Assert.Same(TimeProvider.System, provider.GetRequiredService<TimeProvider>());
		_ = provider.GetRequiredService<NetTillerTelemetry>();
		Assert.True(provider.GetRequiredService<DeviceDriverRegistry>().IsSupported("generic"));
		Assert.DoesNotContain("hunter2", redacted, StringComparison.Ordinal);
		Assert.Contains("! System uptime is 3 weeks, 1 day", normalized, StringComparison.Ordinal);
		Assert.Contains(provider.GetRequiredService<FeatureCatalog>().Effective, static record => record.Seam == FeatureSeams.CONFIG_RULE && record.Key == ConfigBuilderExtensions.BUILT_IN_REDACTION_KEY);
		Assert.DoesNotContain(provider.GetRequiredService<FeatureCatalog>().Effective, static record => record.Seam == FeatureSeams.CONFIG_RULE && record.Key == ConfigBuilderExtensions.BUILT_IN_VOLATILE_KEY);
		Assert.Contains("hostname r1", normalized, StringComparison.Ordinal);
		_ = Assert.IsType<InProcessDeviceLeaseCoordinator>(provider.GetRequiredService<IDeviceLeaseCoordinator>());
		_ = Assert.IsType<SignatureDeviceTypeDetector>(provider.GetRequiredService<IDeviceTypeDetector>());
		_ = provider.GetRequiredService<INetTillerClient>();
	}

	/// <summary>
	/// Verifies that a second call asks every removable group that was applied again: a group that the host added back, with its own verb, is removed again, and a group that is gone makes its own remover report that.
	/// </summary>
	[Fact]
	public void RemoveDefaults_CalledTwice_AsksEveryAppliedRemovableGroupAgain()
	{
		// Arrange
		ServiceCollection services = new();
		Probe probe = new();
		_ = probe.Seed(services);
		INetTillerBuilder builder = services.AddNetTiller().RemoveDefaults();
		Mark(builder, CONTAINER_REMOVABLE);
		probe.Events.Clear();

		// Act
		_ = builder.RemoveDefaults();

		// Assert
		Assert.Equal(["remove container-removable -", "remove domain-removable -"], probe.Events);
		Assert.Empty(MarkersOf(services, CONTAINER_REMOVABLE));
	}

	/// <summary>
	/// Verifies that a latch that applied nothing removes nothing: a group that was never applied is not asked to remove what it never added.
	/// </summary>
	[Fact]
	public void RemoveDefaults_BeforeAnyGroupWasApplied_RemovesNothing()
	{
		// Arrange
		ServiceCollection services = new();
		Probe probe = new();
		DefaultSet latch = probe.Seed(services);
		NetTillerBuilder builder = new(services, null);

		// Act
		_ = builder.RemoveDefaults();

		// Assert
		Assert.Empty(probe.Events);
		Assert.Same(latch, DefaultSet.Find(services));
	}

	/// <summary>
	/// Verifies that a builder for a domain that <c>AddNetTiller</c> never applied the groups for does not remove the group of that domain, while the group of the container, which was applied, goes.
	/// </summary>
	[Fact]
	public void RemoveDefaults_ForADomainThatWasNeverApplied_LeavesTheDomainGroupAlone()
	{
		// Arrange
		ServiceCollection services = new();
		Probe probe = new();
		_ = probe.Seed(services);
		_ = services.AddNetTiller();
		probe.Events.Clear();
		NetTillerBuilder stranger = new(services, "stranger");

		// Act
		_ = stranger.RemoveDefaults();

		// Assert
		Assert.Equal(["remove container-removable stranger"], probe.Events);
		Assert.Equal([UNKEYED], MarkersOf(services, DOMAIN_REMOVABLE));
	}

	/// <summary>
	/// Verifies that a builder over a collection that has no latch has no defaults to remove, that asking does not create a latch, and that the builder comes back for chaining.
	/// </summary>
	[Fact]
	public void RemoveDefaults_OnACollectionWithoutALatch_CreatesNothingAndReturnsTheBuilder()
	{
		// Arrange
		ServiceCollection services = new();
		NetTillerBuilder builder = new(services, null);

		// Act
		INetTillerBuilder returned = builder.RemoveDefaults();

		// Assert
		Assert.Same(builder, returned);
		Assert.Empty(services);
	}

	/// <summary>
	/// Verifies that the builder of <c>AddNetTiller</c> comes back from <c>RemoveDefaults</c>, so the verb chains.
	/// </summary>
	[Fact]
	public void RemoveDefaults_OnTheBuilderOfAddNetTiller_ReturnsTheSameBuilder()
	{
		// Arrange
		ServiceCollection services = new();
		INetTillerBuilder builder = services.AddNetTiller();

		// Act
		INetTillerBuilder returned = builder.RemoveDefaults();

		// Assert
		Assert.Same(builder, returned);
	}

	/// <summary>
	/// Verifies that <c>RemoveDefaults</c> refuses a missing builder.
	/// </summary>
	[Fact]
	public void RemoveDefaults_WithoutABuilder_Throws()
	{
		// Arrange
		INetTillerBuilder builder = null!;

		// Act
		ArgumentNullException failure = Assert.Throws<ArgumentNullException>(() => builder.RemoveDefaults());

		// Assert
		Assert.Equal("builder", failure.ParamName);
	}

	#endregion
}
