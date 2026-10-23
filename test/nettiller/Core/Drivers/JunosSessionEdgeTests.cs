// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Core;

/// <summary>
/// Tests of the edges of the Junos session that read the base prompt of the session through the internals of the core: a chassis context line before the CLI prompt, the login prompts that mean a shell, and the setup commands the device rejects.
/// </summary>
/// <remarks>
/// The other edges of the session are tested in the test project of the Juniper package.
/// </remarks>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class JunosSessionEdgeTests
{
	private const string CLI_PROMPT = "netops@junos1> ";

	private readonly ManualTimeProvider _time = new();

	private static CancellationToken Ct => TestSessions.Token;

	#region Chassis context

	/// <summary>
	/// Verifies that a chassis context line before the CLI prompt is not part of the base prompt, the output of a command or the prompt that the result reports.
	/// </summary>
	[Fact]
	public async Task OpenAsync_WithAChassisContextLineBeforeThePrompt_KeepsThePromptAndTheOutputClean()
	{
		// Arrange
		JunosScript device = new();
		device.ShowOutputs["show version"] = ["Hostname: junos1", "Junos: 21.4R3-S2.3"];
		ScriptedDeviceTransport transport = AttachWithContextLine(device, "{master:0}");

		// Act
		await using DeviceSession session = await TestSessions.OpenAsync("juniper_junos", transport, _time);
		CommandResult result = await session.SendCommandAsync("show version", null, Ct);

		// Assert
		Assert.Equal("netops@junos1", session.BasePrompt);
		Assert.Equal("Hostname: junos1\nJunos: 21.4R3-S2.3", result.Output);
		Assert.Equal("netops@junos1>", result.Prompt);
	}

	#endregion

	#region Login shell

	/// <summary>
	/// Verifies that a login that lands in a shell whose prompt is the bare <c>%</c> or starts with the lower-case <c>root@</c> and ends in a shell terminator is left with
	/// <c>cli</c> before the setup commands.
	/// </summary>
	/// <param name="shellPrompt">The shell prompt.</param>
	[Theory]
	[InlineData("% ")]
	[InlineData("\t% ")]
	[InlineData("root@junos1:RE:0% ")]
	[InlineData("root@junos1 % ")]
	[InlineData("root@junos1:~ # ")]
	[InlineData("root@junos1:~$ ")]
	[InlineData("root@junos1# ")]
	public async Task OpenAsync_WhenTheShellPromptIsRootOrBare_SendsCliAndOpens(string shellPrompt)
	{
		// Arrange
		JunosScript device = new(startInShell: true, shellPrompt: shellPrompt);
		ScriptedDeviceTransport transport = device.Attach(_time);

		// Act
		await using DeviceSession session = await TestSessions.OpenAsync("juniper_junos", transport, _time);

		// Assert
		string[] writes = [.. transport.Writes];
		Assert.Equal(1, writes.Count(static write => write == "cli\n"));
		Assert.True(Array.IndexOf(writes, "cli\n") < Array.IndexOf(writes, "set cli screen-width 511\n"));
		Assert.False(device.InShell);
		Assert.Equal("netops@junos1", session.BasePrompt);
	}

	/// <summary>
	/// Verifies that a login that already shows a CLI prompt, also the prompt of the root user, is not sent <c>cli</c>.
	/// </summary>
	[Fact]
	public async Task OpenAsync_WhenTheCliPromptBelongsToTheRootUser_DoesNotSendCli()
	{
		// Arrange
		JunosScript device = new(user: "root");
		ScriptedDeviceTransport transport = device.Attach(_time);

		// Act
		await using DeviceSession session = await TestSessions.OpenAsync("juniper_junos", transport, _time);

		// Assert
		Assert.DoesNotContain("cli\n", transport.Writes);
		Assert.Equal("root@junos1", session.BasePrompt);
	}

	#endregion

	#region Setup commands

	/// <summary>
	/// Verifies that a setup command that the device rejects with an error text does not stop the open.
	/// </summary>
	/// <param name="command">The setup command.</param>
	[Theory]
	[InlineData("set cli screen-length 0")]
	[InlineData("set cli complete-on-space off")]
	[InlineData("set cli screen-width 511")]
	public async Task OpenAsync_WhenASetupCommandIsRejected_StillOpens(string command)
	{
		// Arrange
		JunosScript device = new();
		ScriptedDeviceTransport transport = device.Attach(_time);
		transport.On(command + "\n", command + "\r\nsyntax error.\r\n\r\n" + CLI_PROMPT);

		// Act
		await using DeviceSession session = await TestSessions.OpenAsync("juniper_junos", transport, _time);

		// Assert
		Assert.Contains(command + "\n", transport.Writes);
		Assert.Equal("netops@junos1", session.BasePrompt);
	}

	#endregion

	#region Helpers

	/// <summary>Plays a device whose CLI prompt is preceded by a context line, as a device in a chassis cluster prints it.</summary>
	/// <param name="device">The scripted device.</param>
	/// <param name="contextLine">The context line.</param>
	/// <returns>The transport.</returns>
	private ScriptedDeviceTransport AttachWithContextLine(JunosScript device, string contextLine)
	{
		ScriptedDeviceTransport transport = device.Attach(_time);
		string first = transport.ReadAvailable();
		Func<string, IReadOnlyList<ScriptChunk>?> scripted = transport.Responder!;
		transport.Responder = data => scripted(data)?.Select(chunk => chunk with { Text = WithContextLine(chunk.Text, contextLine) }).ToList();
		transport.Emit(WithContextLine(first, contextLine));
		return transport;
	}

	private static string WithContextLine(string text, string contextLine) => text.Replace(CLI_PROMPT, contextLine + "\r\n" + CLI_PROMPT, StringComparison.Ordinal);

	#endregion
}
