// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using GoldBull.NetTiller.Core.Contracts;

namespace GoldBull.NetTiller.Core;

/// <summary>
/// Tests the argument checks of the public test doubles of the test kit that tests of every project can reach (<see cref="WallClockTransport"/>, <see cref="LatencyDevice"/>, <see cref="SetupLatencyDevices"/>) and the loud check of
/// <see cref="DescriptorDriver.RegistryOf"/>. Each name of a parameter is written as a literal, so a check that names the wrong parameter fails.
/// </summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class TestDoublesArgumentTests
{
	private readonly ManualTimeProvider _time = new();

	// A factory method keeps the disposal analysis quiet: a constructor that throws leaves nothing to dispose.
	private static WallClockTransport CreateWallClockTransport(ScriptedDeviceTransport? inner, ManualTimeProvider? script) => new(inner!, script!, sleep: false);

	/// <summary>
	/// Verifies that a wall-clock transport refuses a scripted device that is <see langword="null"/>.
	/// </summary>
	[Fact]
	public void WallClockTransport_WithANullScriptedDevice_ThrowsNamingTheParameter()
	{
		// Arrange
		ManualTimeProvider script = _time;

		// Act
		ArgumentNullException exception = Assert.Throws<ArgumentNullException>(() => CreateWallClockTransport(inner: null, script));

		// Assert
		Assert.Equal("inner", exception.ParamName);
	}

	/// <summary>
	/// Verifies that a wall-clock transport refuses a fake clock that is <see langword="null"/>.
	/// </summary>
	[Fact]
	public async Task WallClockTransport_WithANullFakeClock_ThrowsNamingTheParameter()
	{
		// Arrange
		await using ScriptedDeviceTransport inner = TestSessions.NewTransport(_time);

		// Act
		ArgumentNullException exception = Assert.Throws<ArgumentNullException>(() => CreateWallClockTransport(inner, script: null));

		// Assert
		Assert.Equal("script", exception.ParamName);
	}

	/// <summary>
	/// Verifies that a latency device refuses to play on a fake clock that is <see langword="null"/>.
	/// </summary>
	[Fact]
	public void LatencyDevicePlay_WithANullFakeClock_ThrowsNamingTheParameter()
	{
		// Arrange
		LatencyDevice device = SetupLatencyDevices.All[0];

		// Act
		ArgumentNullException exception = Assert.Throws<ArgumentNullException>(() => device.Play(script: null!, sleep: false));

		// Assert
		Assert.Equal("script", exception.ParamName);
	}

	/// <summary>
	/// Verifies that the options of a scripted device refuse a name that is <see langword="null"/>.
	/// </summary>
	[Fact]
	public void SetupLatencyDevicesOptions_WithANullName_ThrowsNamingTheParameter()
	{
		// Arrange
		ManualTimeProvider clock = _time;

		// Act
		ArgumentNullException exception = Assert.Throws<ArgumentNullException>(() => SetupLatencyDevices.Options(id: null!, clock));

		// Assert
		Assert.Equal("id", exception.ParamName);
	}

	/// <summary>
	/// Verifies that the options of a scripted device refuse a name that is blank.
	/// </summary>
	[Fact]
	public void SetupLatencyDevicesOptions_WithABlankName_ThrowsNamingTheParameter()
	{
		// Arrange
		ManualTimeProvider clock = _time;

		// Act
		ArgumentException exception = Assert.Throws<ArgumentException>(() => SetupLatencyDevices.Options(" ", clock));

		// Assert
		Assert.Equal("id", exception.ParamName);
	}

	/// <summary>
	/// Verifies that the options of a scripted device refuse a clock that is <see langword="null"/>.
	/// </summary>
	[Fact]
	public void SetupLatencyDevicesOptions_WithANullClock_ThrowsNamingTheParameter()
	{
		// Arrange
		string id = "linux";

		// Act
		ArgumentNullException exception = Assert.Throws<ArgumentNullException>(() => SetupLatencyDevices.Options(id, clock: null!));

		// Assert
		Assert.Equal("clock", exception.ParamName);
	}

	/// <summary>
	/// Verifies that the registry of a descriptor refuses a name that no driver of the test can serve, and says which name.
	/// </summary>
	/// <param name="name">The name of the descriptor.</param>
	[Theory]
	[InlineData("cisco_xe")]
	[InlineData("generic")]
	public void DescriptorDriverRegistryOf_WithANameThatCannotBeServed_Throws(string name)
	{
		// Arrange
		PlatformDescriptor descriptor = VendorDescriptors.Linux() with { Name = name };

		// Act
		InvalidOperationException exception = Assert.Throws<InvalidOperationException>(() => DescriptorDriver.RegistryOf(descriptor));

		// Assert
		Assert.Contains($"'{name}'", exception.Message, StringComparison.Ordinal);
		Assert.Contains("driver of the test", exception.Message, StringComparison.Ordinal);
	}
}
