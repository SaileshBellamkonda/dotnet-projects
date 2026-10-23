// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Core;

/// <summary>
/// Tests of the two public clean-up helpers of <see cref="DeviceSession"/>, <see cref="DeviceSessionRawExtensions.RemoveEscapeSequences"/> and <see cref="DeviceSessionRawExtensions.ReplaceLineEnds"/>: they apply the settings of the
/// platform and of the connection.
/// </summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class DeviceSessionTerminalTextTests
{
	private const string ESC = "\u001b";

	private readonly ManualTimeProvider _time = new();

	private async Task<DeviceSession> OpenIosAsync(int? limit = null)
	{
		CiscoIosScript device = new("router", startPrivileged: true);
		ScriptedDeviceTransport transport = device.Attach(_time);
		if (limit is null)
		{
			return await TestSessions.OpenAsync("cisco_ios", transport, _time);
		}

		DeviceConnectionOptions options = new()
		{
			Host = "device.example.com",
			DriverRegistry = AllDrivers.Registry,
			Port = 22,
			DeviceType = "cisco_ios",
			Transport = TransportDescriptor.ForSshLike(),
			Username = "netops",
			Password = TestSessions.PASSWORD,
			PrivilegedModeSecret = TestSessions.SECRET,
			TimeProvider = _time,
			MaxBufferedOutputLength = limit.Value,
		};
		return await TestSessions.OpenAsync(transport, options);
	}

	/// <summary>
	/// Verifies that the helper removes escape sequences on a session whose own setting for reads leaves them in place.
	/// </summary>
	[Fact]
	public async Task RemoveEscapeSequences_OnASessionThatKeepsEscapesInReads_StillRemovesThem()
	{
		// Arrange
		await using DeviceSession session = await OpenIosAsync();

		// Act
		string result = session.RemoveEscapeSequences("a" + ESC + "[31mred" + ESC + "[0m");

		// Assert
		Assert.False(session.StripEscapeSequences);
		Assert.Equal("ared", result);
	}

	/// <summary>
	/// Verifies that the platform decides what goes before the escape sequences: a platform with a pattern of its own removes its matches, the IOS session keeps them.
	/// </summary>
	/// <param name="deviceType">The device type.</param>
	/// <param name="expected">The cleaned text.</param>
	[Theory]
	[InlineData("lab", "ab")]
	[InlineData("cisco_ios", "a#b")]
	public async Task RemoveEscapeSequences_WithAPatternToRemoveFirst_FollowsThePlatform(string deviceType, string expected)
	{
		// Arrange
		PlatformDescriptor lab = CiscoDescriptors.Common with
		{
			Name = "lab",
			Terminal = CiscoDescriptors.Common.Terminal with { RemovesEscapeSequences = true, PreStripPattern = @"#(?=\x1B\[K)" },
		};
		ScriptedDeviceTransport transport = new CiscoIosScript("router", startPrivileged: true).Attach(_time);
		DeviceDriverRegistry registry = DeviceDriverRegistry.CreateBuilder().Add("lab", () => new DescriptorDriver(lab)).Build();
		await using DeviceSession session = string.Equals(deviceType, "lab", StringComparison.Ordinal)
			? await TestSessions.OpenAsync(transport, TestSessions.Options("lab", _time, driverRegistry: registry))
			: await TestSessions.OpenAsync(deviceType, transport, _time);

		// Act
		string result = session.RemoveEscapeSequences("a#" + ESC + "[Kb");

		// Assert
		Assert.Equal(expected, result);
	}

	/// <summary>
	/// Verifies that the helper refuses no text.
	/// </summary>
	[Fact]
	public async Task CleanUpHelpers_WithoutText_ThrowArgumentNullException()
	{
		// Arrange
		await using DeviceSession session = await OpenIosAsync();

		// Act
		ArgumentNullException strip = Assert.Throws<ArgumentNullException>(() => session.RemoveEscapeSequences(null!));
		ArgumentNullException normalize = Assert.Throws<ArgumentNullException>(() => session.ReplaceLineEnds(null!));

		// Assert
		Assert.Equal("text", strip.ParamName);
		Assert.Equal("text", normalize.ParamName);
	}

	/// <summary>
	/// Verifies that the helper measures an insert-line sequence against the limit of the connection.
	/// </summary>
	[Fact]
	public async Task RemoveEscapeSequences_WithAnExpansionBeyondTheConnectionLimit_Throws()
	{
		// Arrange
		await using DeviceSession session = await OpenIosAsync(200);

		// Act
		DeviceOutputLimitExceededException exception = Assert.Throws<DeviceOutputLimitExceededException>(() => session.RemoveEscapeSequences(ESC + "[500L"));

		// Assert
		Assert.Equal(200, exception.Limit);
	}

	/// <summary>
	/// Verifies that the platform that names its own line ends has the helper use them: the long form is one line end, a lone carriage return and a line feed before a carriage return are not.
	/// </summary>
	[Fact]
	public async Task ReplaceLineEnds_WithAPlatformThatNamesItsLineEnds_AppliesThem()
	{
		// Arrange
		NxosScript device = new("switch", startPrivileged: true);
		ScriptedDeviceTransport transport = device.Attach(_time);
		await using DeviceSession session = await TestSessions.OpenAsync("cisco_nxos", transport, _time);

		// Act
		string result = session.ReplaceLineEnds("a\r\r\n\rb\rc\n\rd");

		// Assert
		Assert.Equal("a\nb\nc\n\nd", result);
	}
}
