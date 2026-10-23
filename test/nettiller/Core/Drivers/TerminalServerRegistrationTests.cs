// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Core;

/// <summary>
/// Tests of the terminal-server device types: they are keys of the generic platform, so one description and one driver serve <c>generic</c>, <c>generic_termserver</c>, and <c>terminal_server</c>, over either protocol.
/// </summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class TerminalServerRegistrationTests
{
	private readonly ManualTimeProvider _time = new();

	/// <summary>Gets the keys the generic platform serves.</summary>
	/// <returns>The keys.</returns>
	public static TheoryData<string> TerminalServerKeys() => ["generic", "generic_termserver", "terminal_server"];

	/// <summary>
	/// Verifies that every terminal-server key resolves to the terminal-server driver, whose platform accepts both login styles, and that the keys that carry a protocol are not registered.
	/// </summary>
	/// <param name="deviceType">The key.</param>
	[Theory]
	[MemberData(nameof(TerminalServerKeys))]
	public void Resolve_WithATerminalServerKey_ReturnsTheTerminalServerDriverThatAcceptsBothLoginStyles(string deviceType)
	{
		// Arrange
		DeviceDriverRegistry registry = AllDrivers.Registry;

		// Act
		DeviceDriver driver = registry.Resolve(deviceType);

		// Assert
		Assert.IsType<TerminalServerDriver>(driver);
		Assert.Equal([TransportLoginStyle.TransportAuthenticated, TransportLoginStyle.InBandDialog], driver.Platform.AcceptedLogins);
	}

	/// <summary>
	/// Verifies that the aliases and the login styles of the generic description are what the registry holds: every alias is a key, and the description accepts a login dialog next to the login of the transport.
	/// </summary>
	[Fact]
	public void Descriptor_OfTheGenericPlatform_NamesTheKeysTheRegistryHolds()
	{
		// Arrange
		PlatformDescriptor generic = GenericPlatform.Descriptor;
		DeviceDriverRegistry registry = AllDrivers.Registry;

		// Act
		IReadOnlyList<string> deviceTypes = registry.DeviceTypes;

		// Assert
		Assert.All(generic.Aliases.Prepend(generic.Name), key => Assert.Contains(key, deviceTypes));
		Assert.Equal([TransportLoginStyle.TransportAuthenticated, TransportLoginStyle.InBandDialog], generic.AcceptedLogins);
		Assert.Empty(generic.Validate());
	}

	/// <summary>
	/// Verifies that the terminal server has no key per protocol: the keys that carry a protocol are unsupported device types.
	/// </summary>
	/// <param name="deviceType">The key with a protocol suffix.</param>
	[Theory]
	[InlineData("terminal_server_ssh")]
	[InlineData("terminal_server_telnet")]
	[InlineData("generic_ssh")]
	[InlineData("generic_telnet")]
	[InlineData("generic_termserver_ssh")]
	[InlineData("generic_termserver_telnet")]
	public void Resolve_WithAProtocolKeyOfTerminalServer_IsUnsupported(string deviceType)
	{
		// Arrange
		DeviceDriverRegistry registry = AllDrivers.Registry;

		// Act
		bool supported = registry.IsSupported(deviceType);

		// Assert
		Assert.False(supported);
	}

	/// <summary>
	/// Verifies that a session on any terminal-server key only sends the initial Enter and leaves the base prompt empty, like the generic key does.
	/// </summary>
	/// <param name="deviceType">The key.</param>
	[Theory]
	[InlineData("generic")]
	[InlineData("generic_termserver")]
	[InlineData("terminal_server")]
	public async Task OpenAsync_WithATerminalServerKey_SendsOnlyTheInitialEnter(string deviceType)
	{
		// Arrange
		CiscoIosScript device = new("router", startPrivileged: true);
		ScriptedDeviceTransport scripted = device.Attach(_time);

		// Act
		await using DeviceSession session = await TestSessions.OpenAsync(deviceType, scripted, _time);

		// Assert
		Assert.Equal(["\n"], scripted.Writes);
		Assert.Equal(string.Empty, session.BasePrompt);
		Assert.Equal(deviceType, session.DeviceType);
		Assert.IsType<TerminalServerDriver>(session.Driver);
	}
}
