// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Templates.TextExtract.Providers;

/// <summary>
/// Tests of <see cref="TemplateSourceCache.IsListedByADriver"/>: the platforms that the device types of a driver registry list, the fallbacks and the aliases included, read at every call from the registry that the container hands over.
/// </summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class TemplateSourceCacheListingTests
{
	private const string FALLBACK_DEVICE_TYPE = "acme_os";
	private const string FALLBACK_PLATFORM = "acme_base";

	private static PlatformDescriptor FallbackDescriptor { get; } = new() { Name = FALLBACK_DEVICE_TYPE, TemplateFallbackPlatforms = [FALLBACK_PLATFORM] };

	private static TemplateSourceCache CacheOver(DeviceDriverRegistry registry) => new(() => registry);

	/// <summary>A registry that is not the built-in one: the built-in drivers without <c>cisco_asa</c>.</summary>
	private static DeviceDriverRegistry WithoutAsa() => TestRegistries.Build(static drivers => drivers.RemoveDriver("cisco_asa"));

	/// <summary>A platform that a registered device type lists is listed, whatever the case.</summary>
	/// <param name="platform">The platform, as it is asked.</param>
	[Theory]
	[InlineData("cisco_ios")]
	[InlineData("CISCO_IOS")]
	[InlineData("cisco_asa")]
	[InlineData("juniper_junos")]
	public void IsListedByADriver_PlatformOfARegisteredDeviceType_IsTrue(string platform)
	{
		// Arrange
		TemplateSourceCache cache = CacheOver(AllDrivers.Registry);

		// Act
		bool listed = cache.IsListedByADriver(platform);

		// Assert
		Assert.True(listed);
	}

	/// <summary>A name that no device type lists is not listed; the name of an alias is a device type and not a platform, so the alias <c>juniper</c> lists <c>juniper_junos</c> and not itself.</summary>
	/// <param name="platform">The platform, as it is asked.</param>
	[Theory]
	[InlineData("nobody_os")]
	[InlineData("juniper")]
	[InlineData("")]
	public void IsListedByADriver_NameNoDeviceTypeLists_IsFalse(string platform)
	{
		// Arrange
		TemplateSourceCache cache = CacheOver(AllDrivers.Registry);
		Assert.Contains("juniper", AllDrivers.Registry.DeviceTypes);

		// Act
		bool listed = cache.IsListedByADriver(platform);

		// Assert
		Assert.False(listed);
	}

	/// <summary>A platform that only the fallback list of a registered driver names is listed, and a platform that only a removed driver listed is not.</summary>
	[Fact]
	public void IsListedByADriver_FallbackOfARegisteredDriverAndPlatformOfARemovedDriver_AreTrueAndFalse()
	{
		// Arrange
		DeviceDriverRegistry registry = TestRegistries.Build(static drivers => drivers.AddDriver(FallbackDescriptor, static () => new ListingDrivers.ListingDriver(FallbackDescriptor)).RemoveDriver("cisco_asa"));
		TemplateSourceCache cache = CacheOver(registry);
		Assert.False(registry.IsSupported(FALLBACK_PLATFORM));

		// Act
		bool fallback = cache.IsListedByADriver(FALLBACK_PLATFORM);
		bool removed = cache.IsListedByADriver("cisco_asa");
		bool kept = cache.IsListedByADriver("cisco_ios");

		// Assert
		Assert.True(fallback);
		Assert.False(removed);
		Assert.True(kept);
	}

	/// <summary>The registry is asked for at every call: when the container hands over another registry, the answer follows it, and it follows it back.</summary>
	[Fact]
	public void IsListedByADriver_RegistryThatIsReplaced_IsReadAgain()
	{
		// Arrange
		DeviceDriverRegistry withAsa = AllDrivers.Registry;
		DeviceDriverRegistry withoutAsa = WithoutAsa();
		DeviceDriverRegistry current = withAsa;
		TemplateSourceCache cache = new(() => current);

		// Act
		bool first = cache.IsListedByADriver("cisco_asa");
		current = withoutAsa;
		bool second = cache.IsListedByADriver("cisco_asa");
		current = withAsa;
		bool third = cache.IsListedByADriver("cisco_asa");

		// Assert
		Assert.True(first);
		Assert.False(second);
		Assert.True(third);
	}

	/// <summary>The platforms of a registry are collected once for the registry: the drivers are created for the first question and not for the later ones.</summary>
	[Fact]
	public void IsListedByADriver_SameRegistryAskedManyTimes_CreatesTheDriversOnce()
	{
		// Arrange
		int created = 0;
		DeviceDriverRegistry registry = TestRegistries.Build(drivers => drivers.AddDriver(FallbackDescriptor, () =>
		{
			_ = Interlocked.Increment(ref created);
			return new ListingDrivers.ListingDriver(FallbackDescriptor);
		}));
		TemplateSourceCache cache = CacheOver(registry);
		int createdBefore = Volatile.Read(ref created);

		// Act
		_ = cache.IsListedByADriver(FALLBACK_PLATFORM);
		_ = cache.IsListedByADriver(FALLBACK_PLATFORM);
		_ = cache.IsListedByADriver("cisco_ios");
		int createdAfter = Volatile.Read(ref created);

		// Assert
		Assert.Equal(1, createdAfter - createdBefore);
	}

	/// <summary>A device type whose driver cannot be created lists nothing, and the other device types still list their platforms.</summary>
	[Fact]
	public void IsListedByADriver_DriverThatCannotBeCreated_ListsNothingAndTheOthersStillList()
	{
		// Arrange
		DeviceDriverRegistry registry = TestRegistries.Build(static drivers => drivers.AddDriver(new PlatformDescriptor { Name = "boom_os" }, static () => throw new ArgumentException("The driver cannot be created.")));
		TemplateSourceCache cache = CacheOver(registry);
		Assert.Contains("boom_os", registry.DeviceTypes);

		// Act
		bool broken = cache.IsListedByADriver("boom_os");
		bool other = cache.IsListedByADriver("cisco_ios");

		// Assert
		Assert.False(broken);
		Assert.True(other);
	}

	/// <summary>
	/// An override of the list of template platforms that throws costs the platforms of that device type and no other: the throwing device type sorts first, so a containment that is too wide, around the whole scan, would lose the
	/// platforms of every device type after it.
	/// </summary>
	[Fact]
	public void IsListedByADriver_OverrideOfTheListThatThrows_ListsNothingAndTheOthersStillList()
	{
		// Arrange
		PlatformDescriptor throwing = new() { Name = "aa_override_os" };
		DeviceDriverRegistry registry = TestRegistries.Build(drivers => drivers.AddDriver(throwing, () => new ListingDrivers.ThrowingOverrideDriver(throwing)));
		Assert.Equal("aa_override_os", registry.DeviceTypes[0]);
		TemplateSourceCache cache = CacheOver(registry);

		// Act
		bool broken = cache.IsListedByADriver("aa_override_os");
		bool first = cache.IsListedByADriver("arista_eos");
		bool last = cache.IsListedByADriver("vyos");

		// Assert
		Assert.False(broken);
		Assert.True(first);
		Assert.True(last);
	}

	/// <summary>
	/// A list that throws while it is enumerated lists nothing, not even the name that it yielded before it failed, and the device types after it (it sorts first) still list their platforms.
	/// </summary>
	[Fact]
	public void IsListedByADriver_ListThatThrowsWhileItIsEnumerated_ListsNothingAndTheOthersStillList()
	{
		// Arrange
		PlatformDescriptor throwing = new() { Name = "aa_list_os" };
		DeviceDriverRegistry registry = TestRegistries.Build(drivers => drivers.AddDriver(throwing, () => new ListingDrivers.ThrowingListDriver(throwing)));
		Assert.Equal("aa_list_os", registry.DeviceTypes[0]);
		TemplateSourceCache cache = CacheOver(registry);

		// Act
		bool broken = cache.IsListedByADriver("aa_list_os");
		bool yielded = cache.IsListedByADriver(ListingDrivers.ThrowingListDriver.YIELDED_NAME);
		bool first = cache.IsListedByADriver("arista_eos");
		bool last = cache.IsListedByADriver("vyos");

		// Assert
		Assert.False(broken);
		Assert.False(yielded);
		Assert.True(first);
		Assert.True(last);
	}

	/// <summary>A null registry source and a null platform are rejected, and the exceptions name the parameters.</summary>
	[Fact]
	public void Constructor_NullRegistrySourceAndNullPlatform_ThrowArgumentNullException()
	{
		// Arrange
		TemplateSourceCache cache = CacheOver(AllDrivers.Registry);

		// Act
		ArgumentNullException registry = Assert.Throws<ArgumentNullException>(static () => new TemplateSourceCache(null!));
		ArgumentNullException platform = Assert.Throws<ArgumentNullException>(() => cache.IsListedByADriver(null!));

		// Assert
		Assert.Equal("registry", registry.ParamName);
		Assert.Equal("platform", platform.ParamName);
	}
}
