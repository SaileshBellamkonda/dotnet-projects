// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Drivers.Vyos;

public sealed partial class VyosSessionTests
{
	#region Registration and the preparation of the session

	/// <summary>
	/// Verifies that all three keys run the VyOS driver of this package and that its platform accepts the login of the transport only: the registry of a host that added the driver resolves the driver for the name and for both aliases (also with white space and another letter case
	/// around the key), lists the three keys and no key with a protocol suffix, and refuses a key with a protocol suffix.
	/// </summary>
	[Fact]
	public void Registry_VyosKeys_ResolveTheVyosDriverOverSshOnly()
	{
		// Arrange
		DeviceDriverRegistry registry = TestRegistries.Build(static drivers => drivers.AddVyosDriver());

		// Act
		bool described = registry.TryGetPlatform("vyos", out PlatformDescriptor? platform);

		// Assert
		Assert.IsType<VyosDriver>(registry.Resolve("vyos"));
		Assert.IsType<VyosDriver>(registry.Resolve("vyatta_vyos"));
		Assert.IsType<VyosDriver>(registry.Resolve("brocade_vyos"));
		Assert.IsType<VyosDriver>(registry.Resolve("  Vyatta_VyOS "));
		Assert.True(described);
		Assert.Equal([TransportLoginStyle.TransportAuthenticated], platform!.AcceptedLogins);
		Assert.Contains("vyos", registry.DeviceTypes);
		Assert.Contains("vyatta_vyos", registry.DeviceTypes);
		Assert.Contains("brocade_vyos", registry.DeviceTypes);
		Assert.DoesNotContain("vyos_ssh", registry.DeviceTypes);
		Assert.DoesNotContain("vyos_telnet", registry.DeviceTypes);
		Assert.Throws<DeviceUnsupportedException>(() => registry.Resolve("vyos_telnet"));
		Assert.Throws<DeviceUnsupportedException>(() => registry.Resolve("vyos_ssh"));
	}

	/// <summary>
	/// Verifies that the registry of the default drivers of the test kit, which a host gets from the umbrella package, resolves the driver of this package for all three keys.
	/// </summary>
	/// <param name="key">The key that is resolved.</param>
	[Theory]
	[InlineData("vyos")]
	[InlineData("vyatta_vyos")]
	[InlineData("brocade_vyos")]
	public void Registry_OfTheDefaultDrivers_ResolvesTheVyosDriverOfThisPackage(string key)
	{
		// Arrange
		ArgumentNullException.ThrowIfNull(key);

		// Act
		DeviceDriver driver = AllDrivers.Registry.Resolve(key);

		// Assert
		Assert.IsType<VyosDriver>(driver);
		Assert.Equal("GoldBull.NetTiller.Drivers.Vyos", driver.GetType().Assembly.GetName().Name);
	}

	/// <summary>
	/// Verifies the capability flags that a driver reports: a commit model that needs a commit to persist, the candidate that is dropped when the mode is left, the configuration mode, and no enable mode.
	/// </summary>
	[Fact]
	public void Driver_Flags_AreThoseOfACandidateModelWithoutEnableMode()
	{
		// Arrange
		DeviceDriver driver = TestRegistries.Build(static drivers => drivers.AddVyosDriver()).Resolve("vyos");

		// Assert
		Assert.True(driver.SupportsCommit);
		Assert.True(driver.RequiresCommitToPersist);
		Assert.True(driver.DiscardsUncommittedOnExit);
		Assert.True(driver.SupportsConfigMode);
		Assert.False(driver.SupportsEnableMode);
	}

	/// <summary>
	/// Verifies that a host that did not add the driver cannot open a session for any of the three device types: the type is unknown there, and the transport is disposed.
	/// </summary>
	/// <param name="deviceType">The device type that is opened.</param>
	/// <returns>A task that completes when the checks are done.</returns>
	[Theory]
	[InlineData("vyos")]
	[InlineData("vyatta_vyos")]
	[InlineData("brocade_vyos")]
	public async Task OpenAsync_VyosOnAHostWithoutTheDriver_IsUnsupported(string deviceType)
	{
		// Arrange
		ArgumentNullException.ThrowIfNull(deviceType);
		DeviceDriverRegistry registry = TestRegistries.Build(static drivers => drivers.RemoveVyosDriver());
		VyosScript device = new();
		ScriptedDeviceTransport transport = device.Attach(_time);

		// Act
		Task<DeviceSession> open = TestSessions.OpenAsync(transport, TestSessions.Options(deviceType, _time, driverRegistry: registry));

		// Assert
		await Assert.ThrowsAsync<DeviceUnsupportedException>(() => open);
		Assert.True(transport.Disposed);
	}

	/// <summary>
	/// Verifies that the VyOS driver serves SSH only: a session over a protocol that logs in with a dialog in the session (Telnet) is refused as unsupported and the transport is disposed.
	/// </summary>
	/// <returns>A task that completes when the checks are done.</returns>
	[Fact]
	public async Task OpenAsync_VyosOverTelnet_IsUnsupported()
	{
		// Arrange
		VyosScript device = new();
		ScriptedDeviceTransport transport = device.Attach(_time);

		// Act
		Task<DeviceSession> open = TestSessions.OpenAsync("vyos", transport, _time, TransportDescriptor.ForTelnetLike());

		// Assert
		await Assert.ThrowsAsync<DeviceUnsupportedException>(() => open);
		Assert.True(transport.Disposed);
	}

	/// <summary>
	/// Verifies the exact writes of session preparation for every device type of the platform (Enter, prompt detection, terminal width, then terminal length), and that the prompt that the first command reports is the user, the host and the working directory of the device, whichever
	/// name the session was opened under.
	/// </summary>
	/// <param name="deviceType">The device type that is opened.</param>
	/// <returns>A task that completes when the checks are done.</returns>
	[Theory]
	[InlineData("vyos")]
	[InlineData("vyatta_vyos")]
	[InlineData("brocade_vyos")]
	public async Task OpenAsync_VyosDeviceTypes_WriteThePreparationSequenceAndReportTheOperationalPrompt(string deviceType)
	{
		// Arrange
		ArgumentNullException.ThrowIfNull(deviceType);
		VyosScript device = new();
		ScriptedDeviceTransport transport = device.Attach(_time);

		// Act
		await using DeviceSession session = await TestSessions.OpenAsync(deviceType, transport, _time);
		CommandResult result = await session.SendCommandAsync("show nothing", null, Ct);

		// Assert
		Assert.Equal(["\n", "\n", "set terminal width 512\n", "set terminal length 0\n"], transport.Writes.Take(4));
		Assert.Equal("vyos@vyos:~$", result.Prompt);
		Assert.False(device.InConfig);
		Assert.False(device.LoggedOut);
	}

	/// <summary>
	/// Verifies that the prompt keeps the user and a long host name whole: the prompt that a command reports is <c>user@host:~$</c>.
	/// </summary>
	/// <returns>A task that completes when the checks are done.</returns>
	[Fact]
	public async Task OpenAsync_WithOtherUserAndHostname_ReportsUserAtHostnameInThePrompt()
	{
		// Arrange
		VyosScript device = new("edge-router-01", "admin");
		ScriptedDeviceTransport transport = device.Attach(_time);
		await using DeviceSession session = await TestSessions.OpenAsync("vyos", transport, _time);

		// Act
		CommandResult result = await session.SendCommandAsync("show nothing", null, Ct);

		// Assert
		Assert.Equal("admin@edge-router-01:~$", result.Prompt);
	}

	/// <summary>
	/// Verifies that VyOS has no enable mode: the session is privileged from the first prompt, so the question whether it is writes nothing to the device.
	/// </summary>
	/// <returns>A task that completes when the checks are done.</returns>
	[Fact]
	public async Task IsEnabledAsync_OnVyos_IsTrueAndWritesNothing()
	{
		// Arrange
		VyosScript device = new();
		ScriptedDeviceTransport transport = device.Attach(_time);
		await using DeviceSession session = await TestSessions.OpenAsync("vyos", transport, _time);
		int writesAfterOpen = transport.Writes.Count;

		// Act
		bool enabled = await session.IsEnabledAsync(Ct);

		// Assert
		Assert.True(enabled);
		Assert.Equal(writesAfterOpen, transport.Writes.Count);
	}

	#endregion
}
