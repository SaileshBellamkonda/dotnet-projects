// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Core;

/// <summary>
/// Tests of the edges of the FortiOS session preparation that need the internals of the core: the driver and the base prompt that the session found, and the property of the driver that tells whether its cleanup restores a setting of the device.
/// </summary>
/// <remarks>
/// The replies of the probes are replaced by the text under test, each with its echo and the prompt, so a failure is a verdict on the text and never a read timeout of the harness. The driver is read by its platform name and its type name only: its type is
/// internal to the driver package. The other edge tests of the preparation are in the test project of the package.
/// </remarks>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class FortinetPreparationEdgeTests
{
	private const string PROMPT = "FGT-01 # ";

	private const string VDOM_PROBE = "get system status | grep Virtual";

	private const string CONSOLE_READ = "show full-configuration system console";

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

	#region Virtual domains

	/// <summary>
	/// Verifies which texts of the virtual domain reply switch the open to the global scope: the three enabled values are found anywhere in the text, and a disabled
	/// value, a missing line or a different letter case or spacing are not.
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
		AssertRunsTheFortinetDriver(session);
		Assert.Equal(usesTheGlobalScope, transport.Writes.Contains("config global\n"));
		Assert.Equal("standard", device.OutputMode);
	}

	#endregion

	#region Console output mode

	/// <summary>
	/// Verifies the rows of the console configuration that name the mode: the row is indented by blanks or a tab, it may be padded before the value and followed by
	/// blanks, and the mode decides whether the open changes the device.
	/// </summary>
	/// <param name="modeRow">The row the device prints.</param>
	/// <param name="mode">The mode the row names.</param>
	[Theory]
	[InlineData("    set output standard", "standard")]
	[InlineData("  set output more", "more")]
	[InlineData("\tset output standard", "standard")]
	[InlineData("    set output standard   ", "standard")]
	[InlineData("\t\tset output \tmore", "more")]
	public async Task OpenAsync_WithAnAcceptedConsoleModeRow_ChangesTheDeviceOnlyForMore(string modeRow, string mode)
	{
		// Arrange
		FortinetScript device = new();
		ScriptedDeviceTransport transport = device.Attach(_time);
		Answer(transport, CONSOLE_READ, "config system console", modeRow, "end");

		// Act
		await using DeviceSession session = await TestSessions.OpenAsync("fortinet", transport, _time);

		// Assert
		Assert.Equal(mode == "more", transport.Writes.Contains("config system console\n"));
		Assert.Equal(mode == "more", session.Driver.CleanupRestoresDeviceSettings);
	}

	#endregion

	#region Exact sequences with virtual domains

	/// <summary>
	/// Verifies that a device with virtual domains that already uses standard output is only read: the global scope is entered for the read and left again.
	/// </summary>
	[Fact]
	public async Task OpenAsync_WithVirtualDomainsAndStandardOutput_WritesOnlyTheRead()
	{
		// Arrange
		FortinetScript device = new(virtualDomains: true, outputMode: "standard");
		ScriptedDeviceTransport transport = device.Attach(_time);

		// Act
		await using DeviceSession session = await TestSessions.OpenAsync("fortinet", transport, _time);

		// Assert
		string[] commands = CommandsOf(transport);
		Assert.Equal(["config global\n", "show full-configuration system console\n", "end\n"], commands[2..]);
		Assert.False(session.Driver.CleanupRestoresDeviceSettings);
	}

	#endregion

	#region Post-login banner

	/// <summary>
	/// Verifies that the banner question is answered with the letter and a carriage return, once.
	/// </summary>
	[Fact]
	public async Task OpenAsync_WithTheAcceptQuestion_AnswersOnce()
	{
		// Arrange
		FortinetScript device = new();
		ScriptedDeviceTransport transport = AttachWithBanner(device, "\r\n(Press 'a' to accept):", promptFollowsTheAnswer: true);

		// Act
		await using DeviceSession session = await TestSessions.OpenAsync("fortinet", transport, _time);

		// Assert
		Assert.Equal(1, transport.Writes.Count(static write => write == "a\r"));
		AssertRunsTheFortinetDriver(session);
		Assert.Equal("FGT-01 ", session.BasePrompt);
	}

	#endregion

	#region Restore flag

	/// <summary>
	/// Verifies that the driver reports the restore only after this session switched the console from paging to standard output.
	/// </summary>
	[Fact]
	public async Task CleanupRestoresDeviceSettings_AfterSwitchingMoreToStandard_IsTrue()
	{
		// Arrange
		FortinetScript device = new();
		ScriptedDeviceTransport transport = device.Attach(_time);

		// Act
		await using DeviceSession session = await TestSessions.OpenAsync("fortinet", transport, _time);

		// Assert
		Assert.True(session.Driver.CleanupRestoresDeviceSettings);
	}

	/// <summary>
	/// Verifies that a device that already used standard output leaves nothing to restore.
	/// </summary>
	[Fact]
	public async Task CleanupRestoresDeviceSettings_WhenTheModeWasAlreadyStandard_IsFalse()
	{
		// Arrange
		FortinetScript device = new(outputMode: "standard");
		ScriptedDeviceTransport transport = device.Attach(_time);

		// Act
		await using DeviceSession session = await TestSessions.OpenAsync("fortinet", transport, _time);

		// Assert
		Assert.False(session.Driver.CleanupRestoresDeviceSettings);
	}

	#endregion

	#region Helpers

	/// <summary>Gets the commands among the writes: every write except a bare Enter. A key press such as <c>a</c> followed by a carriage return is kept.</summary>
	/// <param name="writes">The writes of the transport.</param>
	/// <returns>The commands, in order.</returns>
	private static string[] CommandsOf(IEnumerable<string> writes) => [.. writes.Where(static write => write != "\n")];

	private static string[] CommandsOf(ScriptedDeviceTransport transport) => CommandsOf(transport.Writes);

	/// <summary>Asserts that the driver of the session is the Fortinet driver, by the name of its platform and the name of its type: the type is internal to the package of the driver.</summary>
	/// <param name="session">The open session.</param>
	private static void AssertRunsTheFortinetDriver(DeviceSession session)
	{
		Assert.Equal("fortinet", session.Driver.Platform.Name);
		Assert.Equal("FortinetDriver", session.Driver.GetType().Name);
	}

	/// <summary>Makes the device answer a command with the given lines in place of its own reply: the echo, the lines and the prompt.</summary>
	/// <param name="transport">The transport of the scripted device.</param>
	/// <param name="command">The command without its line end.</param>
	/// <param name="lines">The lines the device prints; an empty line is left out.</param>
	private static void Answer(ScriptedDeviceTransport transport, string command, params IEnumerable<string> lines)
	{
		string body = string.Concat(lines.Where(static line => line.Length > 0).Select(static line => line + "\r\n"));
		transport.On(command + "\n", command + "\r\n" + body + PROMPT);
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

	#endregion
}
