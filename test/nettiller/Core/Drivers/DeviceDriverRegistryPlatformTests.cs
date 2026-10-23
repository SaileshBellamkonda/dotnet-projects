// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Core;

/// <summary>
/// Tests of the read path to the platform data: <see cref="DeviceDriver.Platform"/> and <see cref="DeviceDriverRegistry.TryGetPlatform"/>, including the cache of the descriptor that a registration keeps.
/// </summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class DeviceDriverRegistryPlatformTests
{
	private static readonly PlatformDescriptor _acme = new() { Name = "acme_os", Aliases = ["acme_legacy"] };

	/// <summary>
	/// Verifies that the driver reports the descriptor it was built on.
	/// </summary>
	[Fact]
	public void Platform_OfADriver_IsTheDescriptorItWasBuiltOn()
	{
		// Arrange
		DescriptorDriver driver = new(_acme);

		// Act & Assert
		Assert.Same(_acme, driver.Platform);
	}

	/// <summary>
	/// Verifies that every registered key of the default registry returns the descriptor that the driver of that key reports.
	/// </summary>
	[Fact]
	public void TryGetPlatform_ForEveryRegisteredKey_ReturnsTheDescriptorOfItsDriver()
	{
		// Arrange
		DeviceDriverRegistry registry = AllDrivers.Registry;

		// Act & Assert
		foreach (string key in registry.DeviceTypes)
		{
			Assert.True(registry.TryGetPlatform(key, out PlatformDescriptor? platform), key);
			Assert.Same(registry.Resolve(key).Platform, platform);
		}
	}

	/// <summary>
	/// Verifies that the lookup ignores letter case and surrounding white space, and that an alias returns the descriptor of its platform.
	/// </summary>
	[Theory]
	[InlineData("cisco_ios", "cisco_ios")]
	[InlineData("CISCO_IOS", "cisco_ios")]
	[InlineData("  cisco_ios\t", "cisco_ios")]
	[InlineData("cisco_xe", "cisco_ios")]
	[InlineData("cisco_ioswlc", "cisco_ios")]
	[InlineData("Cisco_IOSWLC", "cisco_ios")]
	[InlineData("juniper", "juniper_junos")]
	[InlineData("huawei_vrp", "huawei")]
	[InlineData("generic_termserver", "generic")]
	[InlineData("terminal_server", "generic")]
	public void TryGetPlatform_WithARegisteredKey_ReturnsTheDescriptorOfThePlatform(string deviceType, string platformName)
	{
		// Act
		bool found = AllDrivers.Registry.TryGetPlatform(deviceType, out PlatformDescriptor? platform);

		// Assert
		Assert.True(found);
		Assert.NotNull(platform);
		Assert.Equal(platformName, platform.Name);
	}

	/// <summary>
	/// Verifies that a key with a protocol suffix names no platform: the base key is not found behind it, and the lookup agrees with <see cref="DeviceDriverRegistry.IsSupported"/>.
	/// </summary>
	[Theory]
	[InlineData("linux_telnet")]
	[InlineData("juniper_telnet")]
	[InlineData("huawei_vrp_telnet")]
	[InlineData("huawei_vrpv8_telnet")]
	[InlineData("terminal_server_ssh")]
	[InlineData("TERMINAL_SERVER_TELNET")]
	[InlineData("cisco_ios_ssh")]
	[InlineData("cisco_ios_telnet")]
	public void TryGetPlatform_WithAKeyThatCarriesAProtocolSuffix_FindsNothing(string deviceType)
	{
		// Arrange
		DeviceDriverRegistry registry = AllDrivers.Registry;

		// Act
		bool found = registry.TryGetPlatform(deviceType, out PlatformDescriptor? platform);

		// Assert
		Assert.False(registry.IsSupported(deviceType));
		Assert.False(found);
		Assert.Null(platform);
	}

	/// <summary>
	/// Verifies the keys that do not resolve: an unknown platform, a base key with any suffix, a bare suffix, and blank or absent input.
	/// </summary>
	[Theory]
	[InlineData("no_such_platform")]
	[InlineData("cisco_ios_serial")]
	[InlineData("cisco_ios_ssh_ssh")]
	[InlineData("cisco_ios_telnet_ssh")]
	[InlineData("_ssh")]
	[InlineData("_telnet")]
	[InlineData("ssh")]
	[InlineData("")]
	[InlineData("   ")]
	[InlineData(null)]
	public void TryGetPlatform_WithAKeyThatNamesNoPlatform_ReturnsFalse(string? deviceType)
	{
		// Act
		bool found = AllDrivers.Registry.TryGetPlatform(deviceType, out PlatformDescriptor? platform);

		// Assert
		Assert.False(found);
		Assert.Null(platform);
	}

	/// <summary>
	/// Verifies that only the exact key is found: a platform registered under a name that ends in a protocol suffix is found by that name and by no other.
	/// </summary>
	[Fact]
	public void TryGetPlatform_WithAnExactSuffixedKey_FindsItByThatNameOnly()
	{
		// Arrange
		DeviceDriverRegistry registry = DeviceDriverRegistry.CreateEmptyBuilder().Add("acme_os_telnet", () => new DescriptorDriver(_acme)).Build();

		// Act
		bool found = registry.TryGetPlatform("ACME_OS_TELNET", out PlatformDescriptor? platform);

		// Assert
		Assert.True(found);
		Assert.Same(_acme, platform);
		Assert.False(registry.TryGetPlatform("acme_os", out _));
		Assert.False(registry.TryGetPlatform("acme_os_ssh", out _));
	}

	/// <summary>
	/// Verifies that the descriptor is answered for the platform name and its alias, whatever the letter case.
	/// </summary>
	[Theory]
	[InlineData("acme_os")]
	[InlineData("ACME_OS")]
	[InlineData("acme_legacy")]
	[InlineData("ACME_LEGACY")]
	public void TryGetPlatform_ForANameAndAnAlias_ReturnsTheDescriptorOfThePlatform(string deviceType)
	{
		// Arrange
		DeviceDriverRegistry registry = DeviceDriverRegistry.CreateEmptyBuilder().Add("acme_os", () => new DescriptorDriver(_acme)).AddAlias("acme_legacy", "acme_os").Build();

		// Act
		bool found = registry.TryGetPlatform(deviceType, out PlatformDescriptor? platform);

		// Assert
		Assert.True(found);
		Assert.Same(_acme, platform);
	}

	/// <summary>
	/// Verifies that the descriptor is built once for a registration: the driver is not created again by a later lookup, and all the keys of one registration share the descriptor.
	/// </summary>
	[Fact]
	public void TryGetPlatform_ForTheKeysOfOneRegistration_CreatesTheDriverOnce()
	{
		// Arrange
		int created = 0;
		DeviceDriverRegistry registry = DeviceDriverRegistry.CreateEmptyBuilder()
			.Add("acme_os", () =>
			{
				created++;
				return new DescriptorDriver(_acme);
			})
			.AddAlias("acme_legacy", "acme_os")
			.Build();

		// Act
		bool first = registry.TryGetPlatform("acme_os", out PlatformDescriptor? one);
		bool second = registry.TryGetPlatform("ACME_OS", out PlatformDescriptor? two);
		bool third = registry.TryGetPlatform("ACME_LEGACY", out PlatformDescriptor? three);

		// Assert
		Assert.True(first && second && third);
		Assert.Equal(1, created);
		Assert.Same(one, two);
		Assert.Same(one, three);
	}

	/// <summary>
	/// Verifies that resolving a driver still creates a new one every time and does not touch the cache.
	/// </summary>
	[Fact]
	public void Resolve_AfterALookup_StillCreatesANewDriverEveryTime()
	{
		// Arrange
		int created = 0;
		DeviceDriverRegistry registry = DeviceDriverRegistry.CreateEmptyBuilder()
			.Add("acme_os", () =>
			{
				created++;
				return new DescriptorDriver(_acme);
			})
			.Build();

		// Act
		bool found = registry.TryGetPlatform("acme_os", out _);
		DeviceDriver first = registry.Resolve("acme_os");
		DeviceDriver second = registry.Resolve("acme_os");
		bool again = registry.TryGetPlatform("acme_os", out PlatformDescriptor? platform);

		// Assert
		Assert.True(found && again);
		Assert.NotSame(first, second);
		Assert.Equal(3, created);
		Assert.Same(_acme, platform);
	}

	/// <summary>
	/// Verifies that a registry copied from another one keeps the cache of the registration, so the copy does not create the driver again.
	/// </summary>
	[Fact]
	public void TryGetPlatform_OnACopyOfTheRegistry_ReusesTheCachedDescriptor()
	{
		// Arrange
		int created = 0;
		DeviceDriverRegistry registry = DeviceDriverRegistry.CreateEmptyBuilder()
			.Add("acme_os", () =>
			{
				created++;
				return new DescriptorDriver(_acme);
			})
			.Build();
		_ = registry.TryGetPlatform("acme_os", out PlatformDescriptor? original);

		// Act
		DeviceDriverRegistry copy = registry.ToBuilder().Build();
		bool found = copy.TryGetPlatform("acme_os", out PlatformDescriptor? copied);

		// Assert
		Assert.True(found);
		Assert.Same(original, copied);
		Assert.Equal(1, created);
	}

	/// <summary>
	/// Verifies that lookups from many threads at once create the driver once.
	/// </summary>
	[Fact]
	public void TryGetPlatform_FromManyThreads_CreatesTheDriverOnce()
	{
		// Arrange
		int created = 0;
		DeviceDriverRegistry registry = DeviceDriverRegistry.CreateEmptyBuilder()
			.Add("acme_os", () =>
			{
				_ = Interlocked.Increment(ref created);
				return new DescriptorDriver(_acme);
			})
			.Build();
		PlatformDescriptor?[] found = new PlatformDescriptor?[64];

		// Act
		_ = Parallel.For(0, found.Length, index => registry.TryGetPlatform("acme_os", out found[index]));

		// Assert
		Assert.Equal(1, created);
		Assert.All(found, platform => Assert.Same(_acme, platform));
	}

	/// <summary>
	/// Verifies that a factory that fails fails the lookup with the exception it throws, and that a lookup of another key is not affected.
	/// </summary>
	[Fact]
	public void TryGetPlatform_WithAFactoryThatFails_ThrowsWhatTheFactoryThrows()
	{
		// Arrange
		DeviceDriverRegistry registry = DeviceDriverRegistry.CreateEmptyBuilder()
			.Add("broken_os", static () => throw new InvalidOperationException("The driver cannot be created."))
			.Add("acme_os", () => new DescriptorDriver(_acme))
			.Build();

		// Act
		Exception? failure = Record.Exception(() => registry.TryGetPlatform("broken_os", out _));
		bool other = registry.TryGetPlatform("acme_os", out PlatformDescriptor? platform);

		// Assert
		Assert.IsType<InvalidOperationException>(failure);
		Assert.True(other);
		Assert.Same(_acme, platform);
	}
}
