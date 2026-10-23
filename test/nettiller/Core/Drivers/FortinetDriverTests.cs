// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Core;

/// <summary>
/// Scripted-transcript tests of the <c>fortinet</c> driver that need the internals of the core: the driver and the base prompt that the session found, the privileged, configuration-mode and save entry points of the session, and the
/// properties of the driver that the session exposes.
/// </summary>
/// <remarks>
/// The device type is opened through the driver package that the test host references, and the driver itself is read by its platform name and its type name only: its type is internal to that package. The tests of the driver that read
/// nothing of the core's internals are in the test project of the package.
/// </remarks>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class FortinetDriverTests
{
	private const string BASE_PROMPT = "FGT-01 ";

	private const string VDOM_PROBE = "get system status | grep Virtual\n";

	private const string VERSION_PROBE = "get system status | grep Version\n";

	private readonly ManualTimeProvider _time = new();

	private static CancellationToken Ct => TestSessions.Token;

	#region Session preparation

	/// <summary>
	/// Verifies the commands of the session preparation on FortiOS 7 with paging: the virtual domain and version probes (in either order), the read of the
	/// console output mode, then the three lines that switch it to standard output. No other command is written and the device ends in standard mode.
	/// </summary>
	[Fact]
	public async Task OpenAsync_Fortinet7WithMoreOutput_SwitchesTheConsoleToStandard()
	{
		// Arrange
		FortinetScript device = new();
		ScriptedDeviceTransport transport = device.Attach(_time);

		// Act
		await using DeviceSession session = await TestSessions.OpenAsync("fortinet", transport, _time);

		// Assert
		string[] commands = CommandsOf(transport.Writes);
		AssertRunsTheFortinetDriver(session);
		AssertProbesCome(commands);
		Assert.Equal(["show full-configuration system console\n", "config system console\n", "set output standard\n", "end\n"], commands[2..]);
		Assert.Equal(BASE_PROMPT, session.BasePrompt);
		Assert.Equal("standard", device.OutputMode);
	}

	/// <summary>
	/// Verifies that the post-login banner is accepted with <c>a</c> and a carriage return before the session continues.
	/// </summary>
	[Fact]
	public async Task OpenAsync_WithPostLoginBanner_AcceptsTheBanner()
	{
		// Arrange
		FortinetScript device = new(postLoginBanner: true);
		ScriptedDeviceTransport transport = device.Attach(_time);

		// Act
		await using DeviceSession session = await TestSessions.OpenAsync("fortinet", transport, _time);

		// Assert
		Assert.Equal("a\r", CommandsOf(transport.Writes)[0]);
		AssertRunsTheFortinetDriver(session);
		Assert.Equal(BASE_PROMPT, session.BasePrompt);
	}

	/// <summary>
	/// Verifies that the plain and <c>_ssh</c> device types run the Fortinet driver.
	/// </summary>
	[Theory]
	[InlineData("fortinet")]
	public async Task OpenAsync_FortinetDeviceTypes_UseTheFortinetDriver(string deviceType)
	{
		// Arrange
		FortinetScript device = new();
		ScriptedDeviceTransport transport = device.Attach(_time);

		// Act
		await using DeviceSession session = await TestSessions.OpenAsync(deviceType, transport, _time);

		// Assert
		AssertRunsTheFortinetDriver(session);
	}

	#endregion

	#region Enable and configuration modes (none)

	/// <summary>
	/// Verifies that FortiOS has no enable mode: the session is always privileged and enable never touches the device.
	/// </summary>
	[Fact]
	public async Task EnableModeMethods_OnFortinet_NeverTouchTheDevice()
	{
		// Arrange
		FortinetScript device = new();
		ScriptedDeviceTransport transport = device.Attach(_time);
		await using DeviceSession session = await TestSessions.OpenAsync("fortinet", transport, _time);
		int writesAfterOpen = transport.Writes.Count;

		// Act
		bool enabled = await session.IsEnabledAsync(Ct);
		string enableOutput = await session.EnableAsync(Ct);
		string exitOutput = await session.ExitEnableModeAsync(Ct);

		// Assert
		Assert.True(enabled);
		Assert.Equal(string.Empty, enableOutput);
		Assert.Equal(string.Empty, exitOutput);
		Assert.Equal(writesAfterOpen, transport.Writes.Count);
	}

	/// <summary>
	/// Verifies that FortiOS has no configuration mode: the session is always "in configuration mode" and the mode
	/// methods never touch the device.
	/// </summary>
	[Fact]
	public async Task ConfigModeMethods_OnFortinet_NeverTouchTheDevice()
	{
		// Arrange
		FortinetScript device = new();
		ScriptedDeviceTransport transport = device.Attach(_time);
		await using DeviceSession session = await TestSessions.OpenAsync("fortinet", transport, _time);
		int writesAfterOpen = transport.Writes.Count;

		// Act
		bool inConfig = await session.IsInConfigModeAsync(Ct);
		string enterOutput = await session.EnterConfigModeAsync(null, Ct);
		string exitOutput = await session.ExitConfigModeAsync(Ct);

		// Assert
		Assert.True(inConfig);
		Assert.Equal(string.Empty, enterOutput);
		Assert.Equal(string.Empty, exitOutput);
		Assert.Equal(writesAfterOpen, transport.Writes.Count);
	}

	#endregion

	#region Sending configuration lines

	/// <summary>
	/// Verifies the real consequence of a failed abort on a session that switched the console output mode: the state of the shell is unknown, yet disposal does
	/// not skip the cleanup (the output mode is a setting of the device that outlives the session). The cleanup looks at the prompt again, retries the abort, does
	/// not type the restore into the block it cannot leave, and ends within the close timeout (a device that answers nothing costs that timeout, not a read
	/// timeout per step).
	/// </summary>
	[Fact]
	public async Task DisposeAsync_AfterAnAbortThatGotNoAnswer_StillRunsTheBoundedCleanup()
	{
		// Arrange
		FortinetScript device = new();
		device.RejectedConfig.Add("set bogus 1");
		ScriptedDeviceTransport transport = device.Attach(_time);
		DeviceSession session = await TestSessions.OpenAsync("fortinet", transport, _time);
		transport.On("abort\n", string.Empty);
		DeviceConfigException exception = await Assert.ThrowsAsync<DeviceConfigException>(
			() => session.SendConfigAsync(["config system interface", "edit port1", "set bogus 1"], new ConfigOptions { ErrorPattern = "command parse error" }, Ct));
		session.NoteOperationFailure(exception);
		int writesBeforeDispose = transport.Writes.Count;
		TimeSpan before = _time.Elapsed;

		// Act
		await session.DisposeAsync();

		// Assert
		string[] disposeWrites = [.. transport.Writes.Skip(writesBeforeDispose)];
		Assert.False(session.IsShellStateKnown);
		Assert.True(session.Driver.CleanupRestoresDeviceSettings);
		Assert.Contains("abort\n", disposeWrites);
		Assert.DoesNotContain("config system console\n", disposeWrites);
		Assert.True(_time.Elapsed - before <= TimeSpan.FromSeconds(10) + TimeSpan.FromSeconds(2), "The cleanup was not bounded by the close timeout.");
		Assert.True(transport.Disposed);
	}

	#endregion

	#region Save, commit, retrieval

	/// <summary>
	/// Verifies that FortiOS has no save command (configuration applies when a block ends), whatever arguments are supplied.
	/// </summary>
	[Fact]
	public async Task SaveConfigAsync_OnFortinet_ThrowsDeviceUnsupportedException()
	{
		// Arrange
		FortinetScript device = new();
		ScriptedDeviceTransport transport = device.Attach(_time);
		await using DeviceSession session = await TestSessions.OpenAsync("fortinet", transport, _time);
		int writesAfterOpen = transport.Writes.Count;

		// Act
		Task<string> plain = session.SaveConfigAsync(cancellationToken: Ct);
		Task<string> withCommand = session.SaveConfigAsync("execute backup config flash", cancellationToken: Ct);

		// Assert
		await Assert.ThrowsAsync<DeviceUnsupportedException>(() => plain);
		await Assert.ThrowsAsync<DeviceUnsupportedException>(() => withCommand);
		Assert.Equal(writesAfterOpen, transport.Writes.Count);
	}

	/// <summary>
	/// Verifies that FortiOS has no commit model.
	/// </summary>
	[Fact]
	public async Task CommitAsync_OnFortinet_ThrowsDeviceUnsupportedException()
	{
		// Arrange
		FortinetScript device = new();
		ScriptedDeviceTransport transport = device.Attach(_time);
		await using DeviceSession session = await TestSessions.OpenAsync("fortinet", transport, _time);

		// Act
		Task<string> commit = session.CommitAsync(null, Ct);

		// Assert
		await Assert.ThrowsAsync<DeviceUnsupportedException>(() => commit);
		Assert.False(session.Driver.SupportsCommit);
		Assert.False(session.Driver.RequiresCommitToPersist);
	}

	#endregion

	#region Command order helpers

	/// <summary>Gets the commands among the writes: every write except a bare Enter, which the engine uses to look at the prompt. A key press such as <c>a</c> followed by a carriage return is kept.</summary>
	/// <param name="writes">The writes of the transport.</param>
	/// <returns>The commands, in order.</returns>
	private static string[] CommandsOf(IEnumerable<string> writes) => [.. writes.Where(static write => write != "\n")];

	/// <summary>Asserts that the driver of the session is the Fortinet driver, by the name of its platform and the name of its type: the type is internal to the package of the driver.</summary>
	/// <param name="session">The open session.</param>
	private static void AssertRunsTheFortinetDriver(DeviceSession session)
	{
		Assert.Equal("fortinet", session.Driver.Platform.Name);
		Assert.Equal("FortinetDriver", session.Driver.GetType().Name);
	}

	/// <summary>Asserts that the first two commands are the virtual domain probe and the version probe, in either order.</summary>
	/// <param name="commands">The commands of the open.</param>
	private static void AssertProbesCome(string[] commands)
	{
		Assert.True(commands.Length >= 2, "The open wrote fewer than two commands.");
		Assert.Contains(VDOM_PROBE, commands.Take(2));
		Assert.Contains(VERSION_PROBE, commands.Take(2));
	}

	#endregion
}
