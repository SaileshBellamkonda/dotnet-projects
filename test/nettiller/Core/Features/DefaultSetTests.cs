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
public sealed partial class DefaultSetTests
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
