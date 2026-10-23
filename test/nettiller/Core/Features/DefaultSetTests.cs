// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Core.Features;

/// <summary>
/// Tests of the default set: the latch that one service collection holds, the application of the default groups by the first <c>AddNetTiller</c>, and <c>RemoveDefaults</c>.
/// </summary>
/// <remarks>
/// <para>
/// The removal is proved with groups of the test, so that it does not depend on which groups NetTiller.Core has: a latch that carries them is placed in the collection before
/// <c>AddNetTiller</c> runs, which is how a collection gets a latch of its own, and each group puts a marker into the collection where a real group would put its registrations.
/// </para>
/// </remarks>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class DefaultSetTests
{
	private const string CONTAINER_REMOVABLE = "container-removable";

	private const string DOMAIN_REMOVABLE = "domain-removable";

	private const string EXCLUSIVE_DEFAULT = "exclusive-default";

	private const string SECURITY = "security";

	private const string LAB = "lab";

	private const string UNKEYED = "-";

	/// <summary>What a default group of the test puts into the collection, so that the tests can see which groups are in it.</summary>
	/// <param name="Group">The name of the group.</param>
	/// <param name="Key">The credential domain the group was applied for, or <see langword="null"/> for the container and for the default domain.</param>
	private sealed record Marker(string Group, string? Key);

	/// <summary>The four groups that the tests give a latch, and what they did.</summary>
	private sealed class Probe
	{
		/// <summary>Initializes a new instance of the <see cref="Probe"/> class.</summary>
		internal Probe()
		{
			Groups =
			[
				Removable(CONTAINER_REMOVABLE, FeatureScope.Container),
				Removable(DOMAIN_REMOVABLE, FeatureScope.Domain),
				Permanent(EXCLUSIVE_DEFAULT),
				Permanent(SECURITY),
			];
		}

		/// <summary>Gets the groups, in the order the latch applies them.</summary>
		internal IReadOnlyList<DefaultGroup> Groups { get; }

		/// <summary>Gets what the groups did, in order: <c>apply</c> or <c>remove</c>, the name of the group and the name of the builder, or <see cref="UNKEYED"/>.</summary>
		internal List<string> Events { get; } = [];

		/// <summary>Places a latch over the groups in the collection, the way a collection gets a latch of its own.</summary>
		/// <param name="services">The service collection.</param>
		/// <returns>The latch.</returns>
		internal DefaultSet Seed(IServiceCollection services) => DefaultSet.For(services, Groups);

		private DefaultGroup Removable(string name, FeatureScope scope) => new(
			name,
			scope,
			builder =>
			{
				Events.Add("apply " + name + " " + (builder.Name ?? UNKEYED));
				Mark(builder, name);
			},
			builder =>
			{
				Events.Add("remove " + name + " " + (builder.Name ?? UNKEYED));
				Unmark(builder, name, scope == FeatureScope.Domain);
			});

		private DefaultGroup Permanent(string name) => new(
			name,
			FeatureScope.Container,
			builder =>
			{
				Events.Add("apply " + name + " " + (builder.Name ?? UNKEYED));
				Mark(builder, name);
			});
	}

	private static void Mark(IFeatureBuilder builder, string group)
	{
		if (builder.Name is null)
		{
			_ = builder.Services.AddSingleton(new Marker(group, null));
		}
		else
		{
			_ = builder.Services.AddKeyedSingleton(builder.Name, new Marker(group, builder.Name));
		}
	}

	private static void Unmark(IFeatureBuilder builder, string group, bool ofTheDomain)
	{
		for (int index = builder.Services.Count - 1; index >= 0; index--)
		{
			if (MarkerOf(builder.Services[index]) is { } marker && marker.Group == group && (!ofTheDomain || string.Equals(marker.Key, builder.Name, StringComparison.Ordinal)))
			{
				builder.Services.RemoveAt(index);
			}
		}
	}

	private static Marker? MarkerOf(ServiceDescriptor descriptor) =>
		(descriptor.IsKeyedService ? descriptor.KeyedImplementationInstance : descriptor.ImplementationInstance) as Marker;

	private static string[] MarkersOf(IServiceCollection services, string group) =>
		[.. services.Select(MarkerOf).OfType<Marker>().Where(marker => marker.Group == group).Select(static marker => marker.Key ?? UNKEYED).Order(StringComparer.Ordinal)];

	private static string[] ExclusiveDefaultsOf(IServiceCollection services) =>
		[.. RegistrationSet.Of(services).Where(static line => line.Contains("IDeviceTypeDetector", StringComparison.Ordinal) || line.Contains("IDeviceLeaseCoordinator", StringComparison.Ordinal))];

	private static Action<NetTillerOptions> Options() => static options =>
	{
		options.DeviceType = "linux";
		options.Username = "ops";
		options.Password = "pw";
		options.Port = 22;
	};

	#region The latch

	/// <summary>
	/// Verifies that however many times <c>AddNetTiller</c> is called, for the default domain or for keys, the collection holds one latch, and that the latch is the one that can be found.
	/// </summary>
	[Fact]
	public void AddNetTiller_CalledForTheDefaultDomainAndKeys_RegistersOneLatchForTheCollection()
	{
		// Arrange
		ServiceCollection services = new();

		// Act
		_ = services.AddNetTiller();
		_ = services.AddNetTiller(serviceKey: LAB);
		_ = services.AddNetTiller();

		// Assert
		ServiceDescriptor latch = Assert.Single(services, static descriptor => descriptor.ServiceType == typeof(DefaultSet));
		Assert.Same(latch.ImplementationInstance, DefaultSet.Find(services));
		Assert.Same(latch.ImplementationInstance, DefaultSet.For(services));
	}

	/// <summary>
	/// Verifies that a collection that NetTiller was never added to has no latch to find.
	/// </summary>
	[Fact]
	public void Find_OnACollectionWithoutALatch_ReturnsNull()
	{
		// Arrange
		ServiceCollection services = new();

		// Act
		DefaultSet? latch = DefaultSet.Find(services);

		// Assert
		Assert.Null(latch);
		Assert.Empty(services);
	}

	/// <summary>
	/// Verifies that a collection that has a latch keeps it: asking for the latch again with other groups returns the one that is there and leaves its groups alone.
	/// </summary>
	[Fact]
	public void For_OnACollectionThatHasALatch_ReturnsItAndIgnoresTheGroupsPassed()
	{
		// Arrange
		ServiceCollection services = new();
		Probe probe = new();
		DefaultSet seeded = probe.Seed(services);

		// Act
		DefaultSet again = DefaultSet.For(services, []);

		// Assert
		Assert.Same(seeded, again);
		Assert.Equal(probe.Groups, again.Groups);
		_ = Assert.Single(services);
	}

	/// <summary>
	/// Verifies what a collection gets when nothing seeded a latch: the groups of NetTiller.Core, in the order they apply. The signature detector and the in-process lease are groups of the whole container that <c>RemoveDefaults</c>
	/// leaves alone; the file transcript sink and the fleet runner are groups of a credential domain, and each has a remover. The built-in volatile-line rules and the built-in redaction rules are groups of the whole container: the first has a remover, the second, a security group, has none.
	/// </summary>
	[Fact]
	public void For_WithoutGroups_SeedsTheGroupsOfNetTillerCore()
	{
		// Arrange
		ServiceCollection services = new();

		// Act
		DefaultSet latch = DefaultSet.For(services);

		// Assert
		Assert.Equal([DefaultGroups.SIGNATURE_DETECTOR, DefaultGroups.IN_PROCESS_LEASES, DefaultGroups.FILE_TRANSCRIPT_SINK, DefaultGroups.FLEET_RUNNER], latch.Groups.Take(4).Select(static group => group.Name));
		DefaultGroup[] exclusive = [.. latch.Groups.Take(2)];
		Assert.All(exclusive, static group => Assert.Equal(FeatureScope.Container, group.Scope));
		Assert.All(exclusive, static group => Assert.Null(group.Remove));
		DefaultGroup[] domain = [.. latch.Groups.Skip(2).Take(2)];
		Assert.All(domain, static group => Assert.Equal(FeatureScope.Domain, group.Scope));
		Assert.All(domain, static group => Assert.NotNull(group.Remove));
		DefaultGroup[] configuration = [.. latch.Groups.Skip(4)];
		Assert.Equal([ConfigDefaultGroups.BUILT_IN_VOLATILE_LINE_RULES, ConfigDefaultGroups.BUILT_IN_REDACTION_RULES], configuration.Select(static group => group.Name));
		Assert.All(configuration, static group => Assert.Equal(FeatureScope.Container, group.Scope));
		Assert.NotNull(configuration[0].Remove);
		Assert.Null(configuration[1].Remove);
	}

	/// <summary>
	/// Verifies that a set of groups that cannot be told apart or applied is refused when the latch is made, so a group never gets applied twice for the sake of a name.
	/// </summary>
	/// <param name="problem">Which defect the set of groups has.</param>
	[Theory]
	[InlineData("duplicate")]
	[InlineData("blank")]
	[InlineData("no-apply")]
	[InlineData("no-scope")]
	[InlineData("null-group")]
	public void Constructor_WithAGroupThatCannotBeApplied_Throws(string problem)
	{
		// Arrange
		DefaultGroup valid = new("valid", FeatureScope.Container, static _ => { });
		DefaultGroup[] groups = problem switch
		{
			"duplicate" => [valid, valid with { Scope = FeatureScope.Domain }],
			"blank" => [valid with { Name = " " }],
			"no-apply" => [valid with { Apply = null! }],
			"no-scope" => [valid with { Scope = (FeatureScope)99 }],
			_ => [valid, null!],
		};

		// Act
		Exception? failure = Record.Exception(() => _ = new DefaultSet(groups));

		// Assert
		Assert.IsAssignableFrom<ArgumentException>(failure);
	}

	/// <summary>
	/// Verifies that the arguments of the latch are checked: no list of groups, no collection, no builder.
	/// </summary>
	[Fact]
	public void Members_WithoutTheirArguments_Throw()
	{
		// Arrange
		DefaultSet latch = new([]);

		// Act
		ArgumentNullException groups = Assert.Throws<ArgumentNullException>(() => new DefaultSet(null!));
		ArgumentNullException find = Assert.Throws<ArgumentNullException>(() => DefaultSet.Find(null!));
		ArgumentNullException apply = Assert.Throws<ArgumentNullException>(() => latch.Apply(null!, null));
		ArgumentNullException remove = Assert.Throws<ArgumentNullException>(() => latch.Remove(null!));

		// Assert
		Assert.Equal("groups", groups.ParamName);
		Assert.Equal("services", find.ParamName);
		Assert.Equal("services", apply.ParamName);
		Assert.Equal("builder", remove.ParamName);
	}

	#endregion

	#region Applying the groups

	/// <summary>
	/// Verifies that the first call applies every group once, in the order of the set, and that a group of the container is applied through a builder without a name.
	/// </summary>
	[Fact]
	public void AddNetTiller_FirstCall_AppliesEveryGroupOnceInTheOrderOfTheSet()
	{
		// Arrange
		ServiceCollection services = new();
		Probe probe = new();
		_ = probe.Seed(services);

		// Act
		_ = services.AddNetTiller();

		// Assert
		Assert.Equal(
			["apply container-removable -", "apply domain-removable -", "apply exclusive-default -", "apply security -"],
			probe.Events);
	}

	/// <summary>
	/// Verifies that a later call for the same credential domain applies nothing, whoever makes it: this is what lets the step layers call <c>AddNetTiller</c> themselves.
	/// </summary>
	[Fact]
	public void AddNetTiller_CalledAgainForTheSameDomain_NeverAppliesAGroupAgain()
	{
		// Arrange
		ServiceCollection services = new();
		Probe probe = new();
		_ = probe.Seed(services);
		_ = services.AddNetTiller();
		_ = services.AddNetTiller(serviceKey: LAB);
		int applied = probe.Events.Count;

		// Act
		_ = services.AddNetTiller();
		_ = services.AddNetTiller(Options());
		_ = services.AddNetTiller(serviceKey: LAB);

		// Assert
		Assert.Equal(applied, probe.Events.Count);
		Assert.Equal([UNKEYED], MarkersOf(services, CONTAINER_REMOVABLE));
		Assert.Equal([UNKEYED, LAB], MarkersOf(services, DOMAIN_REMOVABLE));
	}

	/// <summary>
	/// Verifies that when the first call is for a key, the groups of the container are still applied once and through a builder without a name, and the groups of a domain are applied for that key only.
	/// </summary>
	[Fact]
	public void AddNetTiller_FirstCallForAKey_AppliesTheContainerGroupsOnceAndTheDomainGroupForThatKey()
	{
		// Arrange
		ServiceCollection services = new();
		Probe probe = new();
		_ = probe.Seed(services);

		// Act
		_ = services.AddNetTiller(serviceKey: LAB);

		// Assert
		Assert.Equal(
			["apply container-removable -", "apply domain-removable lab", "apply exclusive-default -", "apply security -"],
			probe.Events);
		Assert.Equal([UNKEYED], MarkersOf(services, CONTAINER_REMOVABLE));
		Assert.Equal([LAB], MarkersOf(services, DOMAIN_REMOVABLE));
	}

	/// <summary>
	/// Verifies that a domain group is applied once for each key, the default domain being one of them, and that a group of the container is not applied again for any of them.
	/// </summary>
	[Fact]
	public void AddNetTiller_ForSeveralKeys_AppliesADomainGroupOncePerKeyAndAContainerGroupOnce()
	{
		// Arrange
		ServiceCollection services = new();
		Probe probe = new();
		_ = probe.Seed(services);

		// Act
		_ = services.AddNetTiller(serviceKey: LAB);
		_ = services.AddNetTiller();
		_ = services.AddNetTiller(serviceKey: "edge");
		_ = services.AddNetTiller(serviceKey: LAB);
		_ = services.AddNetTiller(serviceKey: "Edge");

		// Assert
		Assert.Equal([UNKEYED], MarkersOf(services, CONTAINER_REMOVABLE));
		Assert.Equal([UNKEYED], MarkersOf(services, EXCLUSIVE_DEFAULT));
		Assert.Equal([UNKEYED, "Edge", "edge", LAB], MarkersOf(services, DOMAIN_REMOVABLE));
	}

	/// <summary>
	/// Verifies that a blank service key is the default domain, so it neither applies the groups of a domain a second time nor names a domain of its own.
	/// </summary>
	[Fact]
	public void AddNetTiller_WithABlankKeyAfterTheDefaultDomain_AppliesNothing()
	{
		// Arrange
		ServiceCollection services = new();
		Probe probe = new();
		_ = probe.Seed(services);
		_ = services.AddNetTiller();
		int applied = probe.Events.Count;

		// Act
		_ = services.AddNetTiller(serviceKey: " ");

		// Assert
		Assert.Equal(applied, probe.Events.Count);
	}

	/// <summary>
	/// Verifies that a group that throws while it is applied is not applied again by the next call, so a partial application is never repeated, and that the groups behind it are applied by the next call.
	/// </summary>
	[Fact]
	public void AddNetTiller_WhenAGroupThrows_NeverAppliesItAgain()
	{
		// Arrange
		ServiceCollection services = new();
		int attempts = 0;
		List<string> later = [];
		_ = DefaultSet.For(
			services,
			[
				new("throws", FeatureScope.Container, _ =>
				{
					attempts++;
					throw new InvalidOperationException("The group failed.");
				}),
				new("later", FeatureScope.Container, builder => later.Add(builder.Name ?? UNKEYED)),
			]);

		// Act
		InvalidOperationException failure = Assert.Throws<InvalidOperationException>(() => services.AddNetTiller());
		_ = services.AddNetTiller();

		// Assert
		Assert.Equal("The group failed.", failure.Message);
		Assert.Equal(1, attempts);
		Assert.Equal([UNKEYED], later);
	}

	/// <summary>
	/// Verifies that the groups are applied after the services of NetTiller that the call registers and before anything the host adds afterwards, so a verb of the host applies after the defaults, in the order of the calls.
	/// </summary>
	[Fact]
	public void AddNetTiller_ThenAHostRegistration_PutsTheDefaultsBeforeTheHostInTheCollection()
	{
		// Arrange
		ServiceCollection services = new();
		Probe probe = new();
		_ = probe.Seed(services);

		// Act
		_ = services.AddNetTiller();
		_ = services.AddSingleton(new Marker("host", null));
		_ = services.AddNetTiller();

		// Assert
		List<string> order = [.. services.Select(MarkerOf).OfType<Marker>().Select(static marker => marker.Group)];
		Assert.Equal([CONTAINER_REMOVABLE, DOMAIN_REMOVABLE, EXCLUSIVE_DEFAULT, SECURITY, "host"], order);
	}

	#endregion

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

	#region Later calls and the host

	/// <summary>
	/// Verifies that a call of <c>AddNetTiller</c> after <c>RemoveDefaults</c> does not bring a removed group back, whether it is made for the default domain, for the key that removed it or for a key that is new; a new key has
	/// its own groups of a domain, as the first call for it always has, and the group of the container, which is gone for good, does not come back with it.
	/// </summary>
	[Fact]
	public void AddNetTiller_AfterRemoveDefaults_NeverBringsARemovedGroupBack()
	{
		// Arrange
		ServiceCollection services = new();
		Probe probe = new();
		_ = probe.Seed(services);
		_ = services.AddNetTiller().RemoveDefaults();
		_ = services.AddNetTiller(serviceKey: LAB).RemoveDefaults();
		probe.Events.Clear();

		// Act
		_ = services.AddNetTiller();
		_ = services.AddNetTiller(serviceKey: LAB);
		_ = services.AddNetTiller(Options());
		_ = services.AddNetTiller(serviceKey: "fresh");

		// Assert
		Assert.Equal(["apply domain-removable fresh"], probe.Events);
		Assert.Empty(MarkersOf(services, CONTAINER_REMOVABLE));
		Assert.Equal(["fresh"], MarkersOf(services, DOMAIN_REMOVABLE));
	}

	/// <summary>
	/// Verifies that a verb of the host that selects the lease coordinator wins whatever the order of the packages: whether another package called <c>AddNetTiller</c> before the host did, or after the host called the verb.
	/// </summary>
	/// <param name="packageFirst"><see langword="true"/> when the call of the package comes before the host, <see langword="false"/> when it comes after the verb.</param>
	[Theory]
	[InlineData(true)]
	[InlineData(false)]
	public void HostLeaseVerb_CalledAfterTheDefaults_WinsWhateverTheOrderOfThePackages(bool packageFirst)
	{
		// Arrange
		ServiceCollection services = new();
		RecordingLeaseCoordinator host = new(new InProcessDeviceLeaseCoordinator());

		// Act
		if (packageFirst)
		{
			_ = services.AddNetTiller();
			_ = services.AddNetTiller().UseLeaseCoordinator(host);
		}
		else
		{
			_ = services.AddNetTiller().UseLeaseCoordinator(host);
			_ = services.AddNetTiller();
		}

		using ServiceProvider provider = services.BuildServiceProvider();

		// Assert
		Assert.Same(host, provider.GetRequiredService<IDeviceLeaseCoordinator>());
		_ = Assert.Single(services, static descriptor => descriptor.ServiceType == typeof(IDeviceLeaseCoordinator));
	}

	/// <summary>
	/// Verifies that a verb of the host that selects the detector wins whatever the order of the packages.
	/// </summary>
	/// <param name="packageFirst"><see langword="true"/> when the call of the package comes before the host, <see langword="false"/> when it comes after the verb.</param>
	[Theory]
	[InlineData(true)]
	[InlineData(false)]
	public void HostDetectorVerb_CalledAfterTheDefaults_WinsWhateverTheOrderOfThePackages(bool packageFirst)
	{
		// Arrange
		ServiceCollection services = new();

		// Act
		if (packageFirst)
		{
			_ = services.AddNetTiller();
			_ = services.AddNetTiller().UseDeviceTypeDetector<HostDetector>();
		}
		else
		{
			_ = services.AddNetTiller().UseDeviceTypeDetector<HostDetector>();
			_ = services.AddNetTiller();
		}

		using ServiceProvider provider = services.BuildServiceProvider();

		// Assert
		_ = Assert.IsType<HostDetector>(provider.GetRequiredService<IDeviceTypeDetector>());
		_ = Assert.Single(services, static descriptor => descriptor.ServiceType == typeof(IDeviceTypeDetector));
	}

	/// <summary>
	/// Verifies that what the host registered before the first <c>AddNetTiller</c> outranks the defaults, as it did before the defaults were groups.
	/// </summary>
	[Fact]
	public void AddNetTiller_WithHostServicesRegisteredBefore_KeepsThemOverTheDefaults()
	{
		// Arrange
		ServiceCollection services = new();
		RecordingLeaseCoordinator lease = new(new InProcessDeviceLeaseCoordinator());
		HostDetector detector = new();
		_ = services.AddSingleton<IDeviceLeaseCoordinator>(lease);
		_ = services.AddSingleton<IDeviceTypeDetector>(detector);

		// Act
		_ = services.AddNetTiller();
		using ServiceProvider provider = services.BuildServiceProvider();

		// Assert
		Assert.Same(lease, provider.GetRequiredService<IDeviceLeaseCoordinator>());
		Assert.Same(detector, provider.GetRequiredService<IDeviceTypeDetector>());
	}

	#endregion

	[SuppressMessage("Performance", "CA1812:Avoid uninstantiated internal classes", Justification = "Created by the container under test.")]
	private sealed class HostDetector : IDeviceTypeDetector
	{
		public Task<DeviceTypeDetectionResult> DetectAsync(DeviceSession session, string? hintedDeviceType, DeviceTypeDetectionOptions options, CancellationToken cancellationToken = default) =>
			Task.FromResult(new DeviceTypeDetectionResult([], null, 0));
	}
}
