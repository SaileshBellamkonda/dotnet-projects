// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Core;

/// <summary>
/// Scripted-transcript tests of the <c>nokia_srl</c> driver, written against a real SR Linux, and its commit model.
/// </summary>
/// <remarks>
/// <para>
/// The device is <see cref="NokiaSrlScript"/>, whose replies are the captures in <see cref="NokiaSrlCaptures"/> (image <c>ghcr.io/nokia/srlinux:26.7.2</c>, 2026-10-09).
/// Tests that pin text handling replay the captures themselves, byte for byte, through the driver.
/// </para>
/// <para>
/// The behaviour that matters most is the one the device does not provide: a private candidate <b>survives the SSH session</b>, so the driver discards
/// uncommitted lines when it leaves the candidate and when it enters it from running mode. The tests below pin both directions (a stale candidate is never committed; staged lines of
/// the same session are).
/// </para>
/// </remarks>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed partial class NokiaSrlDriverTests
{
	private const string BASE_PROMPT = "A:admin@n1";

	private const string STALE_LINE = "set / system information location \"stale\"";

	private const string LINE_ONE = "set / interface ethernet-1/1 admin-state disable";

	private const string LINE_TWO = "set / system information location \"nt-it\"";

	private readonly ManualTimeProvider _time = new();

	private static CancellationToken Ct => TestSessions.Token;

	#region Session preparation

	/// <summary>
	/// Verifies the exact writes of SR Linux session preparation: Enter, the two environment commands, then the Enter key of prompt detection. There is no paging command.
	/// </summary>
	[Fact]
	public async Task OpenAsync_NokiaSrl_WritesThePreparationSequence()
	{
		// Arrange
		NokiaSrlScript device = new();
		ScriptedDeviceTransport transport = device.Attach(_time);

		// Act
		await using DeviceSession session = await TestSessions.OpenAsync("nokia_srl", transport, _time);

		// Assert
		Assert.Equal("NokiaSrlDriver", session.Driver.GetType().Name);
		Assert.Equal(["\n", "environment complete-on-space false\n", "environment cli-engine type basic\n", "\n"], transport.Writes);
		Assert.Equal(BASE_PROMPT, session.BasePrompt);
	}

	/// <summary>
	/// Verifies that both device types of the family run the SR Linux driver and that there is no Telnet variant.
	/// </summary>
	[Theory]
	[InlineData("nokia_srl")]
	public async Task OpenAsync_NokiaSrlDeviceTypes_UseTheNokiaSrlDriver(string deviceType)
	{
		// Arrange
		NokiaSrlScript device = new();
		ScriptedDeviceTransport transport = device.Attach(_time);

		// Act
		await using DeviceSession session = await TestSessions.OpenAsync(deviceType, transport, _time);

		// Assert
		Assert.Equal("NokiaSrlDriver", session.Driver.GetType().Name);
		Assert.Equal(BASE_PROMPT, session.BasePrompt);
		Assert.Throws<DeviceUnsupportedException>(() => AllDrivers.Registry.Resolve("nokia_srl_telnet"));
	}

	/// <summary>
	/// Verifies that the base prompt is the second line of the prompt without its terminator, whatever the user and host name.
	/// </summary>
	[Fact]
	public async Task OpenAsync_WithOtherUserAndHostname_SetsTheSecondPromptLineAsTheBasePrompt()
	{
		// Arrange
		NokiaSrlScript device = new("leaf-01", "netops");
		ScriptedDeviceTransport transport = device.Attach(_time);

		// Act
		await using DeviceSession session = await TestSessions.OpenAsync("nokia_srl", transport, _time);

		// Assert
		Assert.Equal("A:netops@leaf-01", session.BasePrompt);
	}

	/// <summary>
	/// Verifies, with the login banner and both preparation replies exactly as the device sent them (escape characters included), that the redraw phase is stripped and
	/// waited out, and that a command sent afterwards gets a clean reply.
	/// </summary>
	[Fact]
	public async Task OpenAsync_WithTheVerbatimCapturedLogin_PreparesTheSessionAndReadsCleanReplies()
	{
		// Arrange
		bool plainEngine = false;
		ScriptedDeviceTransport transport = TestSessions.NewTransport(_time, "A:admin@n1# ");
		transport.Responder = data =>
		{
			string line = data.TrimEnd('\r', '\n');
			switch (line)
			{
				case "environment complete-on-space false":
					return [new ScriptChunk(NokiaSrlCaptures.CompleteOnSpaceReply)];
				case "environment cli-engine type basic":
					plainEngine = true;
					return [new ScriptChunk(NokiaSrlCaptures.BasicEngineReply)];
				default:
					return [new ScriptChunk(plainEngine ? "\r\n\r\n--{ running }--[  ]--\r\nA:admin@n1# " : "\r\r\n\u001b[0m--{ running }--[  ]--\u001b[0m\r\r\n\u001b[0mA:admin@n1#\u001b[11D\u001b[12C\u001b[?7h\u001b[0m\u001b[?12l\u001b[?25h")];
			}
		};
		transport.Emit(NokiaSrlCaptures.Initial);
		transport.On("show version\n", NokiaSrlCaptures.ShowVersion);

		// Act
		await using DeviceSession session = await TestSessions.OpenAsync("nokia_srl", transport, _time);
		CommandResult result = await session.SendCommandAsync("show version", null, Ct);

		// Assert
		Assert.Equal(BASE_PROMPT, session.BasePrompt);
		Assert.Equal(NokiaSrlCaptures.Body(NokiaSrlCaptures.ShowVersion), result.Output);
		Assert.DoesNotContain('\u001b', result.Output);
	}

	#endregion

	#region Commands and prompt stripping

	/// <summary>
	/// Verifies that command output comes back without the command echo, the blank line, the context line, and the prompt line.
	/// </summary>
	[Fact]
	public async Task SendCommandAsync_ShowCommand_ReturnsOutputWithoutContextLineAndPrompt()
	{
		// Arrange
		NokiaSrlScript device = new();
		ScriptedDeviceTransport transport = device.Attach(_time);
		await using DeviceSession session = await TestSessions.OpenAsync("nokia_srl", transport, _time);
		transport.On("show version\n", NokiaSrlCaptures.ShowVersion);
		int writesAfterOpen = transport.Writes.Count;

		// Act
		CommandResult result = await session.SendCommandAsync("show version", null, Ct);

		// Assert
		Assert.Equal(["\n", "show version\n"], transport.Writes.Skip(writesAfterOpen));
		Assert.Equal(NokiaSrlCaptures.Body(NokiaSrlCaptures.ShowVersion), result.Output);
		Assert.Contains("Software Version     : v26.7.2", result.Output, StringComparison.Ordinal);
		Assert.Equal("A:admin@n1#", result.Prompt);
	}

	/// <summary>
	/// Verifies that the output of each captured command is reduced to the lines the device printed for it, from the captures themselves.
	/// </summary>
	/// <param name="command">The command.</param>
	/// <param name="capture">The name of the capture in <see cref="NokiaSrlCaptures"/>.</param>
	[Theory]
	[InlineData("show interface ethernet-1/1", nameof(NokiaSrlCaptures.ShowInterfaceUp))]
	[InlineData("show interface ethernet-1/9", nameof(NokiaSrlCaptures.ShowInterfaceAdminDown))]
	[InlineData("show interface mgmt0", nameof(NokiaSrlCaptures.ShowInterfaceMgmt0))]
	[InlineData("show interface ethernet-1/99", nameof(NokiaSrlCaptures.ShowInterfaceMissing))]
	[InlineData("show interface ethernet-1/1.0", nameof(NokiaSrlCaptures.ShowInterfaceSubinterfaceName))]
	[InlineData("show system lldp neighbor", nameof(NokiaSrlCaptures.LldpNeighborEmpty))]
	[InlineData("set / interface ethernet-1/1 admin-state disable", nameof(NokiaSrlCaptures.SetOk))]
	[InlineData("set / bogus-path foo", nameof(NokiaSrlCaptures.SetParsingError))]
	[InlineData("frobnicate", nameof(NokiaSrlCaptures.Frobnicate))]
	[InlineData("save startup", nameof(NokiaSrlCaptures.SaveStartup))]
	[InlineData("info from running / system information", nameof(NokiaSrlCaptures.InfoRunningSystemInformation))]
	public async Task SendCommandAsync_CapturedCommand_ReturnsTheCapturedBodyOnly(string command, string capture)
	{
		// Arrange
		string transcript = (string)typeof(NokiaSrlCaptures).GetProperty(capture)!.GetValue(null)!;
		NokiaSrlScript device = new();
		ScriptedDeviceTransport transport = device.Attach(_time);
		await using DeviceSession session = await TestSessions.OpenAsync("nokia_srl", transport, _time);
		transport.On(command + "\n", transcript);

		// Act
		CommandResult result = await session.SendCommandAsync(command, null, Ct);

		// Assert
		Assert.Equal(NokiaSrlCaptures.Body(transcript), result.Output);
	}

	/// <summary>
	/// Verifies that the sanitized reply of a port that does not exist is exactly two rule lines: this is the text the port-down classifier recognizes as "not found".
	/// </summary>
	[Fact]
	public async Task SendCommandAsync_ShowInterfaceOfAMissingPort_ReturnsTwoRuleLinesOnly()
	{
		// Arrange
		NokiaSrlScript device = new();
		ScriptedDeviceTransport transport = device.Attach(_time);
		await using DeviceSession session = await TestSessions.OpenAsync("nokia_srl", transport, _time);
		transport.On("show interface ethernet-1/99\n", NokiaSrlCaptures.ShowInterfaceMissing);

		// Act
		CommandResult result = await session.SendCommandAsync("show interface ethernet-1/99", null, Ct);

		// Assert
		Assert.Equal(new string('=', 511) + "\n" + new string('=', 511), result.Output);
	}

	/// <summary>
	/// Verifies that a parse error whose options list contains <c>'#'</c> does not end a prompt read early, so the next mode check reads its own reply.
	/// </summary>
	[Fact]
	public async Task SendConfigAsync_WithAParseErrorThatListsAHash_KeepsTheModeChecksInSync()
	{
		// Arrange
		NokiaSrlScript device = new();
		device.RejectedConfig.Add("set / bogus-path foo");
		ScriptedDeviceTransport transport = device.Attach(_time);
		await using DeviceSession session = await TestSessions.OpenAsync("nokia_srl", transport, _time);

		// Act
		ConfigResult result = await session.SendConfigAsync(["set / bogus-path foo"], new ConfigOptions { ErrorPattern = string.Empty }, Ct);
		bool inConfig = await session.IsInConfigModeAsync(Ct);

		// Assert
		Assert.Contains("Parsing error: Unknown token 'bogus-path'", result.Output, StringComparison.Ordinal);
		Assert.True(inConfig);
		Assert.Empty(device.Candidate);
	}

	#endregion

	#region Enable mode (none)

	/// <summary>
	/// Verifies that SR Linux has no enable mode: the session is always privileged and enable never touches the device.
	/// </summary>
	[Fact]
	public async Task EnableModeMethods_OnNokiaSrl_NeverTouchTheDevice()
	{
		// Arrange
		NokiaSrlScript device = new();
		ScriptedDeviceTransport transport = device.Attach(_time);
		await using DeviceSession session = await TestSessions.OpenAsync("nokia_srl", transport, _time);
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
	/// Verifies that SR Linux has no paging step: <c>terminal length 0</c> is a parse error on it, so the platform declares none and the session never sends it.
	/// </summary>
	[Fact]
	public async Task TurnPagingOffAsync_OnNokiaSrl_NeverTouchesTheDevice()
	{
		// Arrange
		NokiaSrlScript device = new();
		ScriptedDeviceTransport transport = device.Attach(_time);
		await using DeviceSession session = await TestSessions.OpenAsync("nokia_srl", transport, _time);

		// Act
		IEnumerable<SetupStep> paging = session.Driver.Platform.Setup.Where(static step => step.Role == SetupStepRole.Paging);

		// Assert
		Assert.Empty(paging);
		Assert.DoesNotContain(transport.Writes, static write => write.StartsWith("terminal ", StringComparison.Ordinal));
	}

	#endregion
}
