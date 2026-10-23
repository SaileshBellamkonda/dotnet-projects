// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Core;

/// <summary>
/// Tests of the file-transfer command sets a <see cref="DeviceDriverRegistry"/> holds: adding one to a builder, replacing one by name, the built-in sets, and that a plug-in registers a driver and its
/// command set in one callback.
/// </summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class DeviceDriverRegistryFileTransferTests
{
	#region Built-in command sets

	/// <summary>
	/// Verifies that the built-in registry of the core, a builder made from it, and a copy of it hold no command set (the Cisco IOS and the Linux ones come with their driver packages), that the registry of a container with every driver and a copy of it hold the Linux
	/// command set and the Cisco IOS command set of those packages, and that an empty builder holds none.
	/// </summary>
	[Fact]
	public void TryGetFileTransferCommandSet_OnTheBuiltInSets_FindsTheLinuxAndTheCiscoIosCommandSetsOnlyWithTheirDrivers()
	{
		// Arrange
		DeviceDriverRegistry[] builtIn = [DeviceDriverRegistry.Default, DeviceDriverRegistry.CreateBuilder().Build(), DeviceDriverRegistry.Default.ToBuilder().Build()];
		DeviceDriverRegistry[] withTheDrivers = [AllDrivers.Registry, AllDrivers.Registry.ToBuilder().Build()];
		DeviceDriverRegistry empty = DeviceDriverRegistry.CreateEmptyBuilder().Build();

		// Act and Assert
		foreach (DeviceDriverRegistry registry in builtIn)
		{
			Assert.False(registry.TryGetFileTransferCommandSet("cisco_ios", out FileTransferCommandSet? absentIos));
			Assert.Null(absentIos);
			Assert.False(registry.TryGetFileTransferCommandSet("linux", out FileTransferCommandSet? absent));
			Assert.Null(absent);
		}

		foreach (DeviceDriverRegistry registry in withTheDrivers)
		{
			Assert.True(registry.TryGetFileTransferCommandSet("linux", out FileTransferCommandSet? linux));
			Assert.Equal("LinuxFileTransferCommandSet", linux!.GetType().Name);
			Assert.Equal("GoldBull.NetTiller.Drivers.Linux", linux.GetType().Assembly.GetName().Name);
			Assert.True(registry.TryGetFileTransferCommandSet("cisco_ios", out FileTransferCommandSet? ios));
			Assert.Equal("CiscoIosFileTransferCommandSet", ios.GetType().Name);
			Assert.Equal("GoldBull.NetTiller.Drivers.Cisco", ios.GetType().Assembly.GetName().Name);
		}

		Assert.False(empty.TryGetFileTransferCommandSet("linux", out FileTransferCommandSet? none));
		Assert.Null(none);
	}

	#endregion

	#region Adding and replacing

	/// <summary>
	/// Verifies that a command set added to a builder is found by its name in the registry the builder makes, and that the lookup is by ordinal name.
	/// </summary>
	[Fact]
	public void AddFileTransferCommandSet_WithANewName_IsFoundByThatNameOnly()
	{
		// Arrange
		PlainCommandSet acme = new("acme_files");
		DeviceDriverRegistry registry = AllDrivers.Registry.ToBuilder().AddFileTransferCommandSet(acme).Build();

		// Act
		bool found = registry.TryGetFileTransferCommandSet("acme_files", out FileTransferCommandSet? set);
		bool upperCase = registry.TryGetFileTransferCommandSet("ACME_FILES", out FileTransferCommandSet? differentCase);

		// Assert
		Assert.True(found);
		Assert.Same(acme, set);
		Assert.False(upperCase);
		Assert.Null(differentCase);
		Assert.True(registry.TryGetFileTransferCommandSet("cisco_ios", out _));
		Assert.True(registry.TryGetFileTransferCommandSet("linux", out _));
		Assert.False(DeviceDriverRegistry.Default.TryGetFileTransferCommandSet("acme_files", out _));
	}

	/// <summary>
	/// Verifies that a command set with the name of an earlier one replaces it, one that a driver package supplied included, and that the other names, and the registry the builder came from, are left alone.
	/// </summary>
	[Fact]
	public void AddFileTransferCommandSet_WithTheNameOfAnEarlierSet_ReplacesIt()
	{
		// Arrange
		PlainCommandSet first = new("acme_files");
		PlainCommandSet second = new("acme_files");
		PlainCommandSet ownIos = new("cisco_ios");
		PlainCommandSet other = new("acme_other");

		// Act
		DeviceDriverRegistry registry = AllDrivers.Registry.ToBuilder().AddFileTransferCommandSet(other).AddFileTransferCommandSet(first).AddFileTransferCommandSet(second).AddFileTransferCommandSet(ownIos).Build();

		// Assert
		Assert.True(registry.TryGetFileTransferCommandSet("acme_files", out FileTransferCommandSet? acme));
		Assert.Same(second, acme);
		Assert.True(registry.TryGetFileTransferCommandSet("cisco_ios", out FileTransferCommandSet? ios));
		Assert.Same(ownIos, ios);
		Assert.True(registry.TryGetFileTransferCommandSet("acme_other", out FileTransferCommandSet? untouched));
		Assert.Same(other, untouched);
		Assert.True(registry.TryGetFileTransferCommandSet("linux", out FileTransferCommandSet? linux));
		Assert.Equal("LinuxFileTransferCommandSet", linux.GetType().Name);
		Assert.True(AllDrivers.Registry.TryGetFileTransferCommandSet("cisco_ios", out FileTransferCommandSet? supplied));
		Assert.Equal("CiscoIosFileTransferCommandSet", supplied.GetType().Name);
	}

	/// <summary>
	/// Verifies that a command set needs no driver: the registry holds it by name whether or not a device type uses it.
	/// </summary>
	[Fact]
	public void AddFileTransferCommandSet_WithoutAnyDriver_IsHeldOnItsOwn()
	{
		// Arrange
		PlainCommandSet acme = new("acme_files");

		// Act
		DeviceDriverRegistry registry = DeviceDriverRegistry.CreateEmptyBuilder().AddFileTransferCommandSet(acme).Build();

		// Assert
		Assert.Empty(registry.DeviceTypes);
		Assert.True(registry.TryGetFileTransferCommandSet("acme_files", out FileTransferCommandSet? set));
		Assert.Same(acme, set);
	}

	/// <summary>
	/// Verifies that a registry is a snapshot: a command set added to the builder afterwards, or to a builder made from the registry, does not reach it.
	/// </summary>
	[Fact]
	public void Build_TakesASnapshot_OfTheCommandSetsOfTheBuilder()
	{
		// Arrange
		DeviceDriverRegistryBuilder builder = AllDrivers.Registry.ToBuilder();
		DeviceDriverRegistry registry = builder.Build();

		// Act
		_ = builder.AddFileTransferCommandSet(new PlainCommandSet("late_files"));
		DeviceDriverRegistry copy = registry.ToBuilder().AddFileTransferCommandSet(new PlainCommandSet("copy_files")).Build();

		// Assert
		Assert.False(registry.TryGetFileTransferCommandSet("late_files", out _));
		Assert.False(registry.TryGetFileTransferCommandSet("copy_files", out _));
		Assert.True(copy.TryGetFileTransferCommandSet("copy_files", out _));
		Assert.True(copy.TryGetFileTransferCommandSet("cisco_ios", out _));
		Assert.False(copy.TryGetFileTransferCommandSet("late_files", out _));
	}

	/// <summary>
	/// Verifies the arguments: no set is refused, and so is a set without a usable name.
	/// </summary>
	[Theory]
	[InlineData("")]
	[InlineData("   ")]
	public void AddFileTransferCommandSet_WithoutASetOrAName_Throws(string name)
	{
		// Arrange
		DeviceDriverRegistryBuilder builder = DeviceDriverRegistry.CreateEmptyBuilder();

		// Act and Assert
		_ = Assert.Throws<ArgumentNullException>(() => builder.AddFileTransferCommandSet(null!));
		_ = Assert.Throws<ArgumentException>(() => builder.AddFileTransferCommandSet(new PlainCommandSet(name)));
	}

	/// <summary>
	/// Verifies that a name that is missing finds nothing and leaves the output empty.
	/// </summary>
	[Theory]
	[InlineData(null)]
	[InlineData("")]
	[InlineData("   ")]
	[InlineData("unknown_files")]
	public void TryGetFileTransferCommandSet_WithAMissingOrUnknownName_FindsNothing(string? name)
	{
		// Arrange
		DeviceDriverRegistry registry = AllDrivers.Registry;

		// Act
		bool found = registry.TryGetFileTransferCommandSet(name, out FileTransferCommandSet? set);

		// Assert
		Assert.False(found);
		Assert.Null(set);
	}

	#endregion

	#region Registered with the driver

	/// <summary>
	/// Verifies that a plug-in registers a driver and its command set in the one <c>ConfigureDrivers</c> callback, and that the platform of the driver names the command set the registry then holds.
	/// </summary>
	[Fact]
	public void ConfigureDrivers_WithADriverAndItsCommandSet_RegistersBothInTheSharedRegistry()
	{
		// Arrange
		PlainCommandSet acme = new("acme_files");
		PlatformDescriptor descriptor = new() { Name = "acme_os", FileTransferPlatform = "acme_files" };
		ServiceCollection services = new();
		_ = services.AddNetTillerWithDefaultDrivers().ConfigureDrivers(drivers => drivers.AddDriver("acme_os", () => new DescriptorDriver(descriptor)).AddFileTransferCommandSet(acme));
		using ServiceProvider provider = services.BuildServiceProvider(new ServiceProviderOptions { ValidateScopes = true });

		// Act
		DeviceDriverRegistry registry = provider.GetRequiredService<DeviceDriverRegistry>();
		string? name = registry.Resolve("acme_os").Platform.FileTransferPlatform;
		bool found = registry.TryGetFileTransferCommandSet(name, out FileTransferCommandSet? set);

		// Assert
		Assert.Equal("acme_files", name);
		Assert.True(found);
		Assert.Same(acme, set);
		Assert.True(registry.TryGetFileTransferCommandSet("linux", out _));
		Assert.False(DeviceDriverRegistry.Default.TryGetFileTransferCommandSet("acme_files", out _));
	}

	#endregion
}
