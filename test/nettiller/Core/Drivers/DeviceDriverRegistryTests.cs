// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Core;

/// <summary>
/// Tests of <see cref="DeviceDriverRegistry"/> and its builder: the map of platform keys and customization.
/// </summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class DeviceDriverRegistryTests
{
	#region Resolution of built-in device types

	/// <summary>
	/// Verifies that every supported base device type resolves to the expected driver.
	/// </summary>
	[Theory]
	[InlineData("generic", typeof(TerminalServerDriver))]
	[InlineData("generic_termserver", typeof(TerminalServerDriver))]
	[InlineData("terminal_server", typeof(TerminalServerDriver))]
	public void Resolve_WithSupportedDeviceType_ReturnsTheExpectedDriver(string deviceType, Type expectedDriver)
	{
		// Arrange
		DeviceDriverRegistry registry = AllDrivers.Registry;

		// Act
		DeviceDriver driver = registry.Resolve(deviceType);

		// Assert
		Assert.IsType(expectedDriver, driver);
		Assert.True(registry.IsSupported(deviceType));
	}

	/// <summary>
	/// Verifies that platform keys the registry does not hold are rejected, the keys with a protocol suffix included.
	/// </summary>
	[Theory]
	[InlineData("linux_telnet")]
	[InlineData("linux_ssh")]
	[InlineData("terminal_server_ssh")]
	[InlineData("cisco_ios_ssh")]
	[InlineData("cisco_ios_telnet")]
	[InlineData("generic_telnet")]
	[InlineData("autodetect")]
	[InlineData("cisco_ios_serial")]
	[InlineData("cisco_ios_ssh_ssh")]
	[InlineData("no_such_platform")]
	[InlineData("")]
	[InlineData("   ")]
	public void Resolve_WithUnsupportedDeviceType_ThrowsDeviceUnsupportedException(string deviceType)
	{
		// Arrange
		DeviceDriverRegistry registry = AllDrivers.Registry;

		// Act
		Exception? failure = Record.Exception(() => registry.Resolve(deviceType));

		// Assert
		Assert.NotNull(failure);
		Assert.True(failure is DeviceUnsupportedException or ArgumentException);
		Assert.False(registry.IsSupported(deviceType));
		Assert.False(registry.TryResolve(deviceType, out DeviceDriver? driver));
		Assert.Null(driver);
	}

	/// <summary>
	/// Verifies that lookups ignore case and surrounding whitespace.
	/// </summary>
	[Theory]
	[InlineData("CISCO_IOS")]
	[InlineData("  cisco_ios  ")]
	[InlineData("Cisco_Ios")]
	public void Resolve_IgnoresCaseAndWhitespace(string deviceType)
	{
		// Arrange
		DeviceDriverRegistry registry = AllDrivers.Registry;

		// Act
		DeviceDriver driver = registry.Resolve(deviceType);

		// Assert
		Assert.Equal("CiscoIosDriver", driver.GetType().Name);
	}

	/// <summary>
	/// Verifies that the supported device types are listed in ordinal order.
	/// </summary>
	[Fact]
	public void DeviceTypes_ListsEveryRegisteredKeyInOrder()
	{
		// Arrange
		DeviceDriverRegistry registry = AllDrivers.Registry;

		// Act
		IReadOnlyList<string> deviceTypes = registry.DeviceTypes;

		// Assert
		Assert.Equal(deviceTypes.Order(StringComparer.Ordinal), deviceTypes);
		Assert.Contains("cisco_ios", deviceTypes);
		Assert.Contains("cisco_xe", deviceTypes);
		Assert.DoesNotContain("cisco_ios_ssh", deviceTypes);
		Assert.DoesNotContain("linux_telnet", deviceTypes);
	}

	#endregion

	#region Builder

	/// <summary>
	/// Verifies that adding a base type registers that key only.
	/// </summary>
	[Fact]
	public void Add_RegistersTheBaseTypeOnly()
	{
		// Arrange
		DeviceDriverRegistryBuilder builder = DeviceDriverRegistry.CreateEmptyBuilder();

		// Act
		DeviceDriverRegistry registry = builder.Add("acme_os", static () => new TerminalServerDriver()).Build();

		// Assert
		Assert.Equal(["acme_os"], registry.DeviceTypes);
	}

	/// <summary>
	/// Verifies that an alias resolves like its target, and that only the alias is added, not a variant of it.
	/// </summary>
	[Fact]
	public void AddAlias_ResolvesLikeTheTarget()
	{
		// Arrange
		DeviceDriverRegistryBuilder builder = DeviceDriverRegistry.CreateBuilder();

		// Act
		DeviceDriverRegistry registry = builder.AddAlias("my_router", "generic").Build();

		// Assert
		Assert.IsType<TerminalServerDriver>(registry.Resolve("my_router"));
		Assert.False(registry.IsSupported("my_router_ssh"));
	}

	/// <summary>
	/// Verifies that a custom registration replaces the driver of an installed type without touching the registry the builder was made from. The driver that is replaced is one of a driver package, so the test names its type.
	/// </summary>
	[Fact]
	public void Add_ReplacingAnInstalledType_LeavesTheSourceRegistryUnchanged()
	{
		// Arrange
		DeviceDriverRegistryBuilder builder = AllDrivers.Registry.ToBuilder();

		// Act
		DeviceDriverRegistry custom = builder.Add("cisco_nxos", static () => new TerminalServerDriver()).Build();

		// Assert
		Assert.IsType<TerminalServerDriver>(custom.Resolve("cisco_nxos"));
		Assert.Equal("CiscoNxosDriver", AllDrivers.Registry.Resolve("cisco_nxos").GetType().Name);
	}

	/// <summary>
	/// Verifies that removing a type removes that key only.
	/// </summary>
	[Fact]
	public void Remove_DropsTheType()
	{
		// Arrange
		DeviceDriverRegistryBuilder builder = DeviceDriverRegistry.CreateBuilder();

		// Act
		DeviceDriverRegistry registry = builder.Remove("generic").Build();

		// Assert
		Assert.False(registry.IsSupported("generic"));
		Assert.True(registry.IsSupported("generic_termserver"));
		Assert.True(registry.IsSupported("terminal_server"));
	}

	/// <summary>
	/// Verifies that a registry can seed a builder and that the seed is independent of the copy.
	/// </summary>
	[Fact]
	public void ToBuilder_CopiesTheRegistrations()
	{
		// Arrange
		DeviceDriverRegistry original = DeviceDriverRegistry.CreateEmptyBuilder().Add("acme_os", static () => new TerminalServerDriver()).Build();

		// Act
		DeviceDriverRegistry extended = original.ToBuilder().Add("other_os", static () => new TerminalServerDriver()).Build();

		// Assert
		Assert.True(extended.IsSupported("acme_os"));
		Assert.True(extended.IsSupported("other_os"));
		Assert.False(original.IsSupported("other_os"));
	}

	/// <summary>
	/// Verifies that a session resolves its driver from the registry in the connection options.
	/// </summary>
	[Fact]
	public async Task DeviceSession_WithCustomRegistry_UsesTheRegisteredDriver()
	{
		// Arrange
		ManualTimeProvider time = new();
		DeviceDriverRegistry registry = DeviceDriverRegistry.CreateEmptyBuilder().Add("acme_os", static () => new TerminalServerDriver()).Build();
		ScriptedDeviceTransport transport = TestSessions.NewTransport(time, string.Empty);
		DeviceConnectionOptions options = TestSessions.Options("acme_os", time, driverRegistry: registry);

		// Act
		await using DeviceSession session = await TestSessions.OpenAsync(transport, options);

		// Assert
		Assert.IsType<TerminalServerDriver>(session.Driver);
	}

	#endregion

	#region Template platform

	/// <summary>
	/// Verifies that the parser platform is the device type itself when the description names no template platform: nothing is cut off a device type.
	/// </summary>
	[Theory]
	[InlineData("cisco_ios", "cisco_ios")]
	[InlineData("cisco_ios_ssh", "cisco_ios_ssh")]
	[InlineData("cisco_xe_telnet", "cisco_xe_telnet")]
	[InlineData("linux", "linux")]
	[InlineData("hp_procurve", "hp_procurve")]
	public void GetTemplatePlatform_ReturnsTheDeviceTypeItself(string deviceType, string expected)
	{
		// Arrange
		DeviceDriver driver = AllDrivers.Registry.Resolve("cisco_ios");

		// Act
		string platform = driver.GetTemplatePlatform(deviceType);

		// Assert
		Assert.Equal(expected, platform);
	}

	/// <summary>
	/// Verifies that aliasing an unregistered type fails.
	/// </summary>
	[Fact]
	public void AddAlias_WithUnknownTarget_ThrowsDeviceUnsupportedException()
	{
		// Arrange
		DeviceDriverRegistryBuilder builder = DeviceDriverRegistry.CreateEmptyBuilder();

		// Act
		Exception? failure = Record.Exception(() => builder.AddAlias("alias", "missing"));

		// Assert
		Assert.IsType<DeviceUnsupportedException>(failure);
	}

	/// <summary>
	/// Verifies that each resolution creates a new driver instance, so drivers can keep per-session state.
	/// </summary>
	[Fact]
	public void Resolve_CreatesANewDriverEachTime()
	{
		// Arrange
		DeviceDriverRegistry registry = AllDrivers.Registry;

		// Act
		DeviceDriver first = registry.Resolve("linux");
		DeviceDriver second = registry.Resolve("linux");

		// Assert
		Assert.NotSame(first, second);
	}

	#endregion
}
