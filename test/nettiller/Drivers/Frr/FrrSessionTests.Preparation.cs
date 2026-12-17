// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Drivers.Frr;

public sealed partial class FrrSessionTests
{
	#region Registration

	/// <summary>
	/// Verifies that <c>frr</c> runs the FRR driver of this package, that its platform accepts the login of the transport only, and that there is no key with a protocol suffix.
	/// </summary>
	[Fact]
	public void Registry_FrrKey_ResolvesTheFrrDriverOverSshOnly()
	{
		// Arrange
		DeviceDriverRegistry registry = TestRegistries.Build(static drivers => drivers.AddFrrDriver());

		// Act
		bool described = registry.TryGetPlatform("frr", out PlatformDescriptor? platform);

		// Assert
		Assert.IsType<FrrDriver>(registry.Resolve("frr"));
		Assert.IsType<FrrDriver>(registry.Resolve("  FRR "));
		Assert.True(described);
		Assert.Equal([TransportLoginStyle.TransportAuthenticated], platform!.AcceptedLogins);
		Assert.Contains("frr", registry.DeviceTypes);
		Assert.DoesNotContain("frr_ssh", registry.DeviceTypes);
		Assert.DoesNotContain("frr_telnet", registry.DeviceTypes);
		Assert.Throws<DeviceUnsupportedException>(() => registry.Resolve("frr_telnet"));
		Assert.Throws<DeviceUnsupportedException>(() => registry.Resolve("frr_ssh"));
	}

	/// <summary>
	/// Verifies that the registry of the default drivers of the test kit, which a host gets from the umbrella package, resolves the driver of this package for <c>frr</c>.
	/// </summary>
	[Fact]
	public void Registry_OfTheDefaultDrivers_ResolvesTheFrrDriverOfThisPackage()
	{
		// Act
		DeviceDriver driver = AllDrivers.Registry.Resolve("frr");

		// Assert
		Assert.IsType<FrrDriver>(driver);
		Assert.Equal("GoldBull.NetTiller.Drivers.Frr", driver.GetType().Assembly.GetName().Name);
	}

	/// <summary>
	/// Verifies the commands and capability flags of the platform that a driver reports: paging off, no terminal width command (vtysh rejects it), <c>write memory</c> as the save command, no commit model, no enable mode, and the Cisco-style configuration mode commands.
	/// </summary>
	[Fact]
	public void Driver_Profile_MatchesTheCapturedVtysh()
	{
		// Arrange
		DeviceDriverRegistry registry = TestRegistries.Build(static drivers => drivers.AddFrrDriver());
		DeviceDriver driver = registry.Resolve("frr");
		Assert.True(registry.TryGetPlatform("frr", out PlatformDescriptor? platform));

		// Assert
		Assert.Equal(["terminal length 0"], platform.Setup.Select(static step => step.Command));
		Assert.DoesNotContain(platform.Setup, static step => step.Role == SetupStepRole.Width);
		Assert.Equal("write memory", platform.Save!.Command);
		Assert.False(driver.SupportsCommit);
		Assert.False(driver.RequiresCommitToPersist);
		Assert.False(driver.DiscardsUncommittedOnExit);
		Assert.False(driver.SupportsCandidateDiscard);
		Assert.False(driver.SupportsEnableMode);
		Assert.True(driver.SupportsConfigMode);
		Assert.Equal("configure terminal", platform.Config!.EnterCommand);
		Assert.Equal("end", platform.Config.ExitCommand);
		Assert.Equal(PlatformMode.Config, platform.Prompt.Modes.Single().Mode);
		Assert.Matches(platform.Prompt.Modes.Single().Pattern, "n1(config)# ");
		Assert.DoesNotMatch(platform.Prompt.Modes.Single().Pattern, "n1# ");
		Assert.Equal("exit", platform.Terminal.LogoutCommand);
		Assert.Equal(["#"], platform.Prompt.Terminators);
		Assert.Equal("\n", platform.Terminal.EnterSequence);
		Assert.Equal("show running-config", driver.GetConfigCommand(ConfigSource.Running));
		Assert.Null(driver.GetConfigCommand(ConfigSource.Startup));
	}

	/// <summary>
	/// Verifies that the parser platform of the device type is <c>frr</c> (there are no vendored templates for it, so parsing reports no template), and that the platform has no fallback platform of templates.
	/// </summary>
	[Fact]
	public void GetTemplatePlatform_WithTheFrrDeviceType_ReturnsFrrWithoutFallback()
	{
		// Arrange
		DeviceDriver driver = TestRegistries.Build(static drivers => drivers.AddFrrDriver()).Resolve("frr");

		// Act
		string platform = driver.GetTemplatePlatform("frr");
		IReadOnlyList<string> platforms = driver.GetTemplatePlatforms("frr");

		// Assert
		Assert.Equal("frr", platform);
		Assert.Equal(["frr"], platforms);
	}

	/// <summary>
	/// Verifies that the registry of a host that did not add the driver cannot open a session for the device type <c>frr</c>: the type is unknown there, and the transport is disposed.
	/// </summary>
	/// <returns>A task that completes when the checks are done.</returns>
	[Fact]
	public async Task OpenAsync_FrrOnAHostWithoutTheDriver_IsUnsupported()
	{
		// Arrange
		DeviceDriverRegistry registry = TestRegistries.Build(static drivers => drivers.RemoveFrrDriver());
		FrrScript device = new("n1");
		ScriptedDeviceTransport transport = device.Attach(_time);

		// Act
		Task<DeviceSession> open = TestSessions.OpenAsync(transport, TestSessions.Options("frr", _time, driverRegistry: registry));

		// Assert
		await Assert.ThrowsAsync<DeviceUnsupportedException>(() => open);
		Assert.True(transport.Disposed);
	}

	/// <summary>
	/// Verifies that the FRR driver serves SSH only: a session over a protocol that logs in with a dialog in the session (Telnet) is refused as unsupported and the transport is disposed.
	/// </summary>
	/// <returns>A task that completes when the checks are done.</returns>
	[Fact]
	public async Task OpenAsync_FrrOverTelnet_IsUnsupported()
	{
		// Arrange
		FrrScript device = new("n1");
		ScriptedDeviceTransport transport = device.Attach(_time);

		// Act
		Task<DeviceSession> open = TestSessions.OpenAsync("frr", transport, _time, TransportDescriptor.ForTelnetLike());

		// Assert
		await Assert.ThrowsAsync<DeviceUnsupportedException>(() => open);
		Assert.True(transport.Disposed);
	}

	#endregion

	#region Session preparation

	/// <summary>
	/// Verifies the exact writes of session preparation: the session's Enter, paging off, then prompt detection, and that no terminal width command is sent (the device would answer it with <c>% Unknown command</c>), and that the preparation leaves the session in the
	/// privileged mode of the device.
	/// </summary>
	/// <returns>A task that completes when the checks are done.</returns>
	[Fact]
	public async Task OpenAsync_Frr_WritesPagingAndNoTerminalWidth()
	{
		// Arrange
		FrrScript device = new("n1");
		ScriptedDeviceTransport transport = device.Attach(_time);

		// Act
		await using DeviceSession session = await TestSessions.OpenAsync("frr", transport, _time);

		// Assert
		Assert.Equal(["\n", "terminal length 0\n", "\n"], transport.Writes);
		Assert.DoesNotContain(transport.Writes, static write => write.Contains("terminal width", StringComparison.Ordinal));
		Assert.True(session.IsShellStateKnown);
		Assert.False(device.InConfig);
		Assert.False(device.LoggedOut);
	}

	/// <summary>
	/// Verifies that the login noise before the first prompt, which holds a <c>&gt;</c> (<c>ssh root@&lt;node&gt;</c>), is not taken for the prompt: the prompt that the first command reports is the host name and the terminator, not a line of the banner.
	/// </summary>
	/// <returns>A task that completes when the checks are done.</returns>
	[Fact]
	public async Task OpenAsync_FrrBannerWithAnAngleBracket_ReportsTheRealPromptWithTheFirstCommand()
	{
		// Arrange
		FrrScript device = new("n1");
		device.ShowOutputs["show test"] = ["line one"];
		ScriptedDeviceTransport transport = device.Attach(_time);

		// Act
		await using DeviceSession session = await TestSessions.OpenAsync("frr", transport, _time);
		CommandResult result = await session.SendCommandAsync("show test", null, Ct);

		// Assert
		Assert.Contains("<node>", FrrScript.BANNER, StringComparison.Ordinal);
		Assert.Equal("n1#", result.Prompt);
		Assert.Equal("line one", result.Output);
	}

	/// <summary>
	/// Verifies that the prompt keeps a long host name whole: <c>vtysh</c> does not abbreviate its prompt, so (unlike IOS) there is nothing to cut, and the prompt that a command reports is the host name and the terminator.
	/// </summary>
	/// <returns>A task that completes when the checks are done.</returns>
	[Fact]
	public async Task OpenAsync_FrrWithLongHostname_ReportsTheFullPrompt()
	{
		// Arrange
		FrrScript device = new("spine-frankfurt-rack-12-leaf-03");
		ScriptedDeviceTransport transport = device.Attach(_time);
		await using DeviceSession session = await TestSessions.OpenAsync("frr", transport, _time);

		// Act
		CommandResult result = await session.SendCommandAsync("show nothing", null, Ct);

		// Assert
		Assert.Equal("spine-frankfurt-rack-12-leaf-03#", result.Prompt);
	}

	/// <summary>
	/// Verifies that a login whose banner stops after its <c>&gt;</c> for longer than the settle time is not taken for a prompt: nothing but the first Enter is written before the first <c>#</c>, the first command gets its own reply, and the prompt it reports is the host name that
	/// follows the rest of the login noise.
	/// </summary>
	/// <remarks>
	/// The device is the FRR script, whose transport is replaced by one that delivers the login text in two parts, split right after the <c>&gt;</c> of the banner and a pause longer than the settle time apart. The device is not up before the second part has arrived: a key press before it is
	/// lost. Session preparation nudges the device with one Enter at once, which is lost too; it writes nothing else before the first <c>#</c>.
	/// </remarks>
	/// <returns>A task that completes when the checks are done.</returns>
	[Fact]
	[SuppressMessage("Reliability", "CA2000:Dispose objects before losing scope", Justification = "The session takes ownership of the transport and disposes it.")]
	public async Task OpenAsync_WhenTheBannerStopsAfterItsAngleBracket_WaitsForTheFirstHash()
	{
		// Arrange
		FrrScript device = new("n1");
		device.ShowOutputs["show test"] = ["line one"];
		await using ScriptedDeviceTransport playing = device.Attach(_time);
		Func<string, IReadOnlyList<ScriptChunk>?>? inner = playing.Responder;
		DateTimeOffset up = _time.GetUtcNow() + _pause;
		List<string> lost = [];
		ScriptedDeviceTransport transport = new(_time, "n1# ")
		{
			Responder = data =>
			{
				if (_time.GetUtcNow() < up)
				{
					lost.Add(data);
					return [];
				}

				return inner?.Invoke(data);
			},
		};
		int cut = FrrScript.BANNER.IndexOf("<node>", StringComparison.Ordinal) + "<node>".Length;
		transport.Emit(FrrScript.BANNER[..cut]);
		transport.EmitAfter(_pause, FrrScript.BANNER[cut..] + device.Prompt);

		// Act
		await using DeviceSession session = await TestSessions.OpenAsync("frr", transport, _time);
		CommandResult result = await session.SendCommandAsync("show test", null, Ct);

		// Assert
		Assert.Equal(["\n"], lost);
		Assert.Equal("line one", result.Output.ReplaceLineEndings("\n").Trim());
		Assert.Equal("n1#", result.Prompt);
	}

	/// <summary>
	/// Verifies that the device is privileged from the first prompt: the session reports enable mode without writing anything.
	/// </summary>
	/// <returns>A task that completes when the checks are done.</returns>
	[Fact]
	public async Task IsEnabledAsync_OnFrr_IsTrueAndSendsNothing()
	{
		// Arrange
		FrrScript device = new("n1");
		ScriptedDeviceTransport transport = device.Attach(_time);
		await using DeviceSession session = await TestSessions.OpenAsync("frr", transport, _time);
		int writesAfterOpen = transport.Writes.Count;

		// Act
		bool enabled = await session.IsEnabledAsync(Ct);

		// Assert
		Assert.True(enabled);
		Assert.Equal(writesAfterOpen, transport.Writes.Count);
	}

	#endregion
}
