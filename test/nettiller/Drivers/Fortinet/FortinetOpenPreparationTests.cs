// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Drivers.Fortinet;

/// <summary>
/// Tests of the edges of the FortiOS session preparation: how the virtual domain and release replies are read, which console output rows are accepted, where an
/// unanswered <c>end</c> fails the open, the post-login banner, the cleanup when a restore step gets no answer, and the default error pattern.
/// </summary>
/// <remarks>
/// The replies of the probes are replaced by the text under test, each with its echo and the prompt, so a failure is a verdict on the text and never a read timeout of
/// the harness.
/// </remarks>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed partial class FortinetOpenPreparationTests
{
	private const string PROMPT = "FGT-01 # ";

	private const string VDOM_PROBE = "get system status | grep Virtual";

	private const string VERSION_PROBE = "get system status | grep Version";

	private const string CONSOLE_CONFIG_READ = "show full-configuration system console";

	private const string REJECTED = "set bogus 1";

	private static CancellationToken Ct => TestSessions.Token;

	private static readonly TimeSpan _matchTimeout = TimeSpan.FromSeconds(1);

	private readonly ManualTimeProvider _time = new();

	/// <summary>Gets the rows of the virtual domain reply: the text of the status line and whether the open uses the global scope.</summary>
	public static TheoryData<string, bool> VirtualDomainLines => new()
	{
		{ "Virtual domain configuration: multiple", true },
		{ "Virtual domain configuration: enable", true },
		{ "Virtual domain configuration: split-task", true },
		{ "Virtual domain configuration: multiple   ", true },
		{ "   Virtual domain configuration: multiple", true },
		{ "notice Virtual domain configuration: multiple", false },
		{ "Virtual domain configuration: disable", false },
		{ "Virtual domain configuration: other", true },
		{ string.Empty, false },
		{ "virtual domain configuration: multiple", false },
		{ "Virtual domain configuration: Multiple", true },
		{ "Virtual domain configuration: Disable", true },
		{ "Virtual domain configuration : multiple", false },
		{ "Virtual domain configuration:multiple", true },
	};

	/// <summary>Gets the restore steps that can get no answer at close: whether the device has virtual domains, the write that is not answered, and the commands that are then written.</summary>
	public static TheoryData<bool, string, string[]> UnansweredRestoreSteps => new()
	{
		{ false, "config system console\n", ["config system console\n", "exit\n"] },
		{ false, "set output more\n", ["config system console\n", "set output more\n", "exit\n"] },
		{ false, "end\n", ["config system console\n", "set output more\n", "end\n", "exit\n"] },
		{ true, "config global\n", ["config global\n", "exit\n"] },
		{ true, "config system console\n", ["config global\n", "config system console\n", "exit\n"] },
		{ true, "set output more\n", ["config global\n", "config system console\n", "set output more\n", "exit\n"] },
	};

	#region Virtual domains

	/// <summary>
	/// Verifies which texts of the virtual domain reply switch the open to the global scope: the three enabled values are found anywhere in the text, and a disabled value, a missing line or a different letter case or spacing are not. The assertions read only
	/// what the driver wrote and what the device holds; the test project of the core plays the same rows and also checks the driver that the session holds, which only it can see.
	/// </summary>
	/// <param name="statusLine">The line the device prints.</param>
	/// <param name="usesTheGlobalScope">Whether the open enters the global scope.</param>
	[Theory]
	[MemberData(nameof(VirtualDomainLines))]
	public async Task OpenAsync_WithAVirtualDomainLine_UsesTheGlobalScopeOnlyForTheEnabledForms(string statusLine, bool usesTheGlobalScope)
	{
		// Arrange
		FortinetScript device = new();
		ScriptedDeviceTransport transport = device.Attach(_time);
		Answer(transport, VDOM_PROBE, statusLine);

		// Act
		await using DeviceSession session = await TestSessions.OpenAsync("fortinet", transport, _time);

		// Assert
		Assert.Equal(usesTheGlobalScope, transport.Writes.Contains("config global\n"));
		Assert.Equal("standard", device.OutputMode);
	}

	#endregion

	#region Release generation

	/// <summary>
	/// Verifies that a release line the driver cannot place ends the open before anything is read or changed: an unsupported generation, a token without the lower-case
	/// <c>v</c>, a single digit or the dot, and a reply without the release text.
	/// </summary>
	/// <param name="versionLine">The line the device prints.</param>
	[Theory]
	[InlineData("Version: FortiGate-VM64 v10.0.0,build0304,220222 (GA)")]
	[InlineData("Version: FortiGate-VM64 v9.1.0,build0304,220222 (GA)")]
	[InlineData("Version: FortiGate-VM64 v3.0.0,build0304,220222 (GA)")]
	[InlineData("Version: FortiGate-VM64 v4.0.0,build0304,220222 (GA)")]
	[InlineData("Version: FortiGate-VM64 v5.6.13,build0304,220222 (GA)")]
	[InlineData("Version: FortiGate-VM64 v6.4.9 v5.0.5")]
	[InlineData("Version: FortiGate-VM64 v2.80,build0304,220222 (GA)")]
	[InlineData("Version: FortiGate-VM64 v7,build0304,220222 (GA)")]
	[InlineData("Version: FortiGate-VM64 6.4.9,build0304,220222 (GA)")]
	[InlineData("Version: FortiGate-VM64 V7.0.5,build0304,220222 (GA)")]
	[InlineData("Hostname: FGT-01")]
	[InlineData("")]
	public async Task OpenAsync_WithAnUnplacedReleaseLine_ThrowsDeviceUnsupportedExceptionBeforeAnyChange(string versionLine)
	{
		// Arrange
		FortinetScript device = new();
		ScriptedDeviceTransport transport = device.Attach(_time);
		Answer(transport, VERSION_PROBE, versionLine);

		// Act
		Task<DeviceSession> open = TestSessions.OpenAsync("fortinet", transport, _time);

		// Assert
		DeviceUnsupportedException exception = await Assert.ThrowsAsync<DeviceUnsupportedException>(() => open);
		Assert.Equal(NetTillerFailureKind.Unsupported, exception.FailureKind);
		Assert.False(exception.IsRetriable);
		Assert.Equal(DeviceStateImpact.None, exception.DeviceStateImpact);
		Assert.Equal(2, CommandsOf(transport).Length);
		Assert.Equal("more", device.OutputMode);
	}

	/// <summary>
	/// Verifies that a release line that names releases 6, 7 or 8 only opens, and that the console mode is read from the configuration.
	/// </summary>
	/// <param name="versionLine">The line the device prints.</param>
	[Theory]
	[InlineData("Version: FortiGate-VM64 v7.10.12,build0304,220222 (GA)")]
	[InlineData("Version: FortiGate-VM64 v7.2.5-beta,build0304,220222 (GA)")]
	[InlineData("Version: v7.0.5")]
	[InlineData("Version: FortiGate-VM64 v6.4.9,build0304 v7.0.5 (GA)")]
	[InlineData("Version: FortiGate-VM64 v8.0.3,build0304 v6.4.9 (GA)")]
	[InlineData("Version: FortiGate-VM64 v6.0.0,build0304,220222 (GA)")]
	public async Task OpenAsync_WithASupportedReleaseLine_ReadsTheConsoleConfiguration(string versionLine)
	{
		// Arrange
		FortinetScript device = new();
		ScriptedDeviceTransport transport = device.Attach(_time);
		Answer(transport, VERSION_PROBE, versionLine);

		// Act
		await using DeviceSession session = await TestSessions.OpenAsync("fortinet", transport, _time);

		// Assert
		Assert.Contains(CONSOLE_CONFIG_READ + "\n", transport.Writes);
		Assert.DoesNotContain("get system console\n", transport.Writes);
		Assert.Equal("standard", device.OutputMode);
	}

	#endregion

	#region Exact sequences with virtual domains

	/// <summary>
	/// Verifies the commands of a generation 6 device with virtual domains: the configuration read and the switch each run in their own global scope.
	/// </summary>
	[Fact]
	public async Task OpenAsync_WithVirtualDomainsOnGeneration6_ReadsTheConfigurationInTheGlobalScope()
	{
		// Arrange
		FortinetScript device = new(version: "v6.4.9", virtualDomains: true);
		ScriptedDeviceTransport transport = device.Attach(_time);

		// Act
		await using DeviceSession session = await TestSessions.OpenAsync("fortinet", transport, _time);

		// Assert
		string[] commands = CommandsOf(transport);
		Assert.Equal(
			["config global\n", "show full-configuration system console\n", "end\n", "config global\n", "config system console\n", "set output standard\n", "end\n", "end\n"],
			commands[2..]);
		Assert.Equal("standard", device.OutputMode);
	}

	#endregion

	#region Cleanup

	/// <summary>
	/// Verifies that a restore step that gets no answer ends the restore, that the logout is still written and the transport disposed, and that the close stays inside its
	/// bound.
	/// </summary>
	/// <param name="virtualDomains">Whether the device has virtual domains.</param>
	/// <param name="unanswered">The write that gets no answer during the close.</param>
	/// <param name="expectedCommands">The commands the close writes.</param>
	[Theory]
	[MemberData(nameof(UnansweredRestoreSteps))]
	public async Task DisposeAsync_WhenARestoreStepGetsNoAnswer_StopsTheRestoreAndStillLogsOut(bool virtualDomains, string unanswered, string[] expectedCommands)
	{
		// Arrange
		FortinetScript device = new(virtualDomains: virtualDomains);
		ScriptedDeviceTransport transport = device.Attach(_time);
		DeviceSession session = await TestSessions.OpenAsync("fortinet", transport, _time);
		int writesAfterOpen = transport.Writes.Count;
		transport.On(unanswered, string.Empty);
		TimeSpan before = _time.Elapsed;

		// Act
		await session.DisposeAsync();

		// Assert
		Assert.Equal(expectedCommands, CommandsOf(transport.Writes.Skip(writesAfterOpen)));
		Assert.True(device.LoggedOut);
		Assert.True(transport.Disposed);
		Assert.True(_time.Elapsed - before <= TimeSpan.FromSeconds(10) + TimeSpan.FromSeconds(2), "The close was not bounded by the close timeout.");
	}

	/// <summary>
	/// Verifies that a device that ignores the logout does not hold the close: the transport is disposed after the restore and a short quiet wait.
	/// </summary>
	[Fact]
	public async Task DisposeAsync_WhenTheLogoutGetsNoAnswer_ReturnsQuicklyAndDisposesTheTransport()
	{
		// Arrange
		FortinetScript device = new();
		ScriptedDeviceTransport transport = device.Attach(_time);
		DeviceSession session = await TestSessions.OpenAsync("fortinet", transport, _time);
		transport.On("exit\n", string.Empty);
		TimeSpan before = _time.Elapsed;

		// Act
		await session.DisposeAsync();

		// Assert
		Assert.True(transport.Disposed);
		Assert.True(_time.Elapsed - before <= TimeSpan.FromSeconds(2), "The close waited for the answer to the logout.");
	}

	#endregion

	#region Restore flag

	/// <summary>
	/// Verifies that a driver that has not prepared a session does not claim to restore a device setting.
	/// </summary>
	[Fact]
	public void CleanupRestoresDeviceSettings_OnANewDriver_IsFalse()
	{
		// Arrange
		FortinetDriver driver = new();

		// Act
		bool restores = driver.CleanupRestoresDeviceSettings;

		// Assert
		Assert.False(restores);
	}

	/// <summary>
	/// Verifies that no other built-in driver reports a restore before it has prepared a session.
	/// </summary>
	[Fact]
	public void CleanupRestoresDeviceSettings_OnAnyOtherNewBuiltInDriver_IsFalse()
	{
		// Arrange
		DeviceDriverRegistry registry = AllDrivers.Registry;

		// Act & Assert
		Assert.All(registry.DeviceTypes, deviceType => Assert.False(registry.Resolve(deviceType).CleanupRestoresDeviceSettings, deviceType));
	}

	#endregion

	#region Error pattern

	/// <summary>
	/// Verifies the rejection texts at the edge of the default error pattern: the unknown-action text matches without its number, and other letter cases or texts that
	/// only look like a rejection do not.
	/// </summary>
	/// <param name="text">The reply.</param>
	/// <param name="expected">Whether the pattern matches it.</param>
	[Theory]
	[InlineData("Unknown action\r\n", true)]
	[InlineData("unknown action 0\r\n", false)]
	[InlineData("COMMAND FAIL. Return code 1\r\n", false)]
	[InlineData("object check error\r\n", false)]
	[InlineData("entry not found\r\n", false)]
	public void DefaultErrorPattern_WithTheEdgeTexts_MatchesOnlyTheRejections(string text, bool expected)
	{
		// Arrange
		FortinetDriver driver = new();
		Regex pattern = new(driver.DefaultErrorPattern, RegexOptions.Multiline, _matchTimeout);

		// Act
		bool matched = pattern.IsMatch(text);

		// Assert
		Assert.Equal(expected, matched);
	}

	#endregion

	#region Helpers

	/// <summary>Gets the commands among the writes: every write except a bare Enter. A key press such as <c>a</c> followed by a carriage return is kept.</summary>
	/// <param name="writes">The writes of the transport.</param>
	/// <returns>The commands, in order.</returns>
	private static string[] CommandsOf(IEnumerable<string> writes) => [.. writes.Where(static write => write != "\n")];

	private static string[] CommandsOf(ScriptedDeviceTransport transport) => CommandsOf(transport.Writes);

	/// <summary>Makes the device answer a command with the given lines in place of its own reply: the echo, the lines and the prompt.</summary>
	/// <param name="transport">The transport of the scripted device.</param>
	/// <param name="command">The command without its line end.</param>
	/// <param name="lines">The lines the device prints; an empty line is left out.</param>
	private static void Answer(ScriptedDeviceTransport transport, string command, params IEnumerable<string> lines)
	{
		string body = string.Concat(lines.Where(static line => line.Length > 0).Select(static line => line + "\r\n"));
		transport.On(command + "\n", command + "\r\n" + body + PROMPT);
	}

	/// <summary>Makes the device ignore the n-th <c>end</c> it is sent: the device prints nothing and does not act on it.</summary>
	/// <param name="transport">The transport of the scripted device.</param>
	/// <param name="nth">The position of the <c>end</c>, counted from one.</param>
	private static void IgnoreTheNthEnd(ScriptedDeviceTransport transport, int nth)
	{
		Func<string, IReadOnlyList<ScriptChunk>?> device = transport.Responder!;
		int ends = 0;
		transport.Responder = data => data == "end\n" && ++ends == nth ? [] : device(data);
	}

	/// <summary>Plays a device that opens with a banner question: the question replaces the first prompt, and the prompt follows the answer unless the test says otherwise.</summary>
	/// <param name="device">The scripted device.</param>
	/// <param name="firstRead">What the device prints first.</param>
	/// <param name="promptFollowsTheAnswer">Whether the device prints its prompt after the answer; when it does not, it stays silent.</param>
	/// <returns>The transport.</returns>
	private ScriptedDeviceTransport AttachWithBanner(FortinetScript device, string firstRead, bool promptFollowsTheAnswer)
	{
		ScriptedDeviceTransport transport = device.Attach(_time);
		string prompt = transport.ReadAvailable();
		Func<string, IReadOnlyList<ScriptChunk>?> scripted = transport.Responder!;
		bool answered = false;
		transport.Responder = data =>
		{
			if (!answered && data.StartsWith('a'))
			{
				answered = true;
				return promptFollowsTheAnswer ? [new ScriptChunk(prompt)] : [];
			}

			return answered && promptFollowsTheAnswer ? scripted(data) : [];
		};
		transport.Emit(firstRead);
		return transport;
	}

	private static void AssertUnrecognisedModeFailure(DeviceModeException exception)
	{
		Assert.Equal(DeviceModeKind.Unknown, exception.Kind);
		Assert.Equal(NetTillerFailureKind.ModeChangeFailed, exception.FailureKind);
		Assert.False(exception.IsRetriable);
		Assert.Equal(DeviceStateImpact.Unknown, exception.DeviceStateImpact);
		Assert.Null(exception.InnerException);
		Assert.False(string.IsNullOrWhiteSpace(exception.Message));
		Assert.DoesNotContain(PROMPT.Trim(), exception.Message, StringComparison.Ordinal);
	}

	#endregion
}
