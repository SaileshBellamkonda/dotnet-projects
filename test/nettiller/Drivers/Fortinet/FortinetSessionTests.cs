// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Drivers.Fortinet;

/// <summary>
/// Scripted-transcript tests of the <c>fortinet</c> driver: virtual domain handling, the console output mode, and the absence of
/// enable and configuration modes.
/// </summary>
/// <remarks>
/// The expected write sequences are those of the session preparation (the banner, the base prompt, the virtual domain and version probes,
/// the output mode, <c>config global</c> and the switch to standard output), of the cleanup, and of a configuration send on a platform that has
/// neither an enable mode nor a configuration mode.
/// </remarks>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public partial class FortinetSessionTests
{
	private const string BASE_PROMPT = "FGT-01 ";

	private const string CONSOLE_AT_MORE = "show full-configuration system console\r\nconfig system console\r\n    set output more\r\nend\r\nFGT-01 # ";

	private const string VDOM_PROBE = "get system status | grep Virtual\n";

	private const string VERSION_PROBE = "get system status | grep Version\n";

	private readonly ManualTimeProvider _time = new();

	private static CancellationToken Ct => TestSessions.Token;

	#region Sending configuration lines

	#endregion

	#region Save, commit, retrieval

	/// <summary>
	/// Verifies that only the running configuration can be retrieved.
	/// </summary>
	[Fact]
	public async Task GetConfigAsync_WithRunningAndStartup_SupportsOnlyRunning()
	{
		// Arrange
		FortinetScript device = new();
		device.ShowOutputs["show full-configuration"] = ["#config-version=FGVM64-7.0.5", "config system global", "    set hostname \"FGT-01\"", "end"];
		ScriptedDeviceTransport transport = device.Attach(_time);
		await using DeviceSession session = await TestSessions.OpenAsync("fortinet", transport, _time);

		// Act
		string running = await session.GetConfigAsync(ConfigSource.Running, Ct);
		Task<string> startup = session.GetConfigAsync(ConfigSource.Startup, Ct);

		// Assert
		Assert.Equal("#config-version=FGVM64-7.0.5\nconfig system global\n    set hostname \"FGT-01\"\nend", running);
		await Assert.ThrowsAsync<DeviceUnsupportedException>(() => startup);
	}

	#endregion

	#region Cleanup

	/// <summary>
	/// Verifies that disposing restores the original <c>more</c> output mode and then logs out with <c>exit</c>.
	/// </summary>
	[Fact]
	public async Task DisposeAsync_WhenTheOriginalOutputModeWasMore_RestoresItThenLogsOut()
	{
		// Arrange
		FortinetScript device = new();
		ScriptedDeviceTransport transport = device.Attach(_time);
		DeviceSession session = await TestSessions.OpenAsync("fortinet", transport, _time);
		int writesAfterOpen = transport.Writes.Count;

		// Act
		await session.DisposeAsync();

		// Assert
		Assert.Equal(["config system console\n", "set output more\n", "end\n", "exit\n"], CommandsOf(transport.Writes.Skip(writesAfterOpen)));
		Assert.Equal("more", device.OutputMode);
		Assert.True(device.LoggedOut);
		Assert.True(transport.Disposed);
	}

	/// <summary>
	/// Verifies that with virtual domains the original output mode is restored inside <c>config global</c>.
	/// </summary>
	[Fact]
	public async Task DisposeAsync_WithVirtualDomains_RestoresTheOutputModeInsideConfigGlobal()
	{
		// Arrange
		FortinetScript device = new(virtualDomains: true);
		ScriptedDeviceTransport transport = device.Attach(_time);
		DeviceSession session = await TestSessions.OpenAsync("fortinet", transport, _time);
		int writesAfterOpen = transport.Writes.Count;

		// Act
		await session.DisposeAsync();

		// Assert
		Assert.Equal(["config global\n", "config system console\n", "set output more\n", "end\n", "end\n", "exit\n"], CommandsOf(transport.Writes.Skip(writesAfterOpen)));
		Assert.Equal("more", device.OutputMode);
	}

	/// <summary>
	/// Verifies that a device whose output mode was already standard is only logged out.
	/// </summary>
	[Fact]
	public async Task DisposeAsync_WhenTheOriginalOutputModeWasStandard_OnlyLogsOut()
	{
		// Arrange
		FortinetScript device = new(outputMode: "standard");
		ScriptedDeviceTransport transport = device.Attach(_time);
		DeviceSession session = await TestSessions.OpenAsync("fortinet", transport, _time);
		int writesAfterOpen = transport.Writes.Count;

		// Act
		await session.DisposeAsync();

		// Assert
		Assert.Equal(["exit\n"], transport.Writes.Skip(writesAfterOpen));
		Assert.True(device.LoggedOut);
	}

	/// <summary>
	/// Verifies that a failure to restore the output mode does not prevent the logout.
	/// </summary>
	[Fact]
	public async Task DisposeAsync_WhenRestoringTheOutputModeFails_StillLogsOut()
	{
		// Arrange
		FortinetScript device = new();
		ScriptedDeviceTransport transport = device.Attach(_time);
		DeviceSession session = await TestSessions.OpenAsync("fortinet", transport, _time);
		transport.On("set output more\n", string.Empty);

		// Act
		await session.DisposeAsync();

		// Assert
		Assert.Equal("exit\n", transport.Writes[^1]);
		Assert.True(device.LoggedOut);
		Assert.True(transport.Disposed);
	}

	#endregion

	#region Template platform

	/// <summary>
	/// Verifies that the parser platform of every Fortinet device type is <c>fortinet</c>.
	/// </summary>
	[Theory]
	[InlineData("fortinet")]
	public void GetTemplatePlatform_WithFortinetDeviceType_ReturnsFortinet(string deviceType)
	{
		// Arrange
		DeviceDriver driver = AllDrivers.Registry.Resolve(deviceType);

		// Act
		string platform = driver.GetTemplatePlatform(deviceType);

		// Assert
		Assert.Equal("fortinet", platform);
	}

	#endregion

	#region Command order helpers

	/// <summary>Gets the commands among the writes: every write except a bare Enter, which the engine uses to look at the prompt. A key press such as <c>a</c> followed by a carriage return is kept.</summary>
	/// <param name="writes">The writes of the transport.</param>
	/// <returns>The commands, in order.</returns>
	private static string[] CommandsOf(IEnumerable<string> writes) => [.. writes.Where(static write => write != "\n")];

	/// <summary>Asserts that the first two commands are the virtual domain probe and the version probe, in either order.</summary>
	/// <param name="commands">The commands of the open.</param>
	private static void AssertProbesCome(string[] commands)
	{
		Assert.True(commands.Length >= 2, "The open wrote fewer than two commands.");
		Assert.Contains(VDOM_PROBE, commands.Take(2));
		Assert.Contains(VERSION_PROBE, commands.Take(2));
	}

	/// <summary>Asserts that the expected commands occur in the given order among the commands, not necessarily next to each other.</summary>
	/// <param name="commands">The commands that were written.</param>
	/// <param name="expected">The commands that must occur, in order.</param>
	private static void AssertInOrder(string[] commands, params IEnumerable<string> expected)
	{
		int position = 0;
		foreach (string command in expected)
		{
			int found = Array.IndexOf(commands, command, position);
			Assert.True(found >= 0, $"The command {command.TrimEnd('\n')} was not written after position {position}.");
			position = found + 1;
		}
	}

	/// <summary>Asserts that every console command lies in a <c>config global</c> scope and that every scope and block that was opened is closed with <c>end</c>.</summary>
	/// <param name="commands">The commands after the probes.</param>
	private static void AssertConsoleCommandsAreInsideTheGlobalScope(string[] commands)
	{
		Stack<string> open = new();
		foreach (string command in commands)
		{
			switch (command)
			{
				case "config global\n":
					open.Push("global");
					break;

				case "config system console\n":
					Assert.Contains("global", open);
					open.Push("console");
					break;

				case "show full-configuration system console\n" or "set output standard\n":
					Assert.Contains("global", open);
					break;

				case "end\n":
					Assert.NotEmpty(open);
					open.Pop();
					break;
			}
		}

		Assert.Empty(open);
	}

	#endregion
}
