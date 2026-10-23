// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Core;

/// <summary>
/// Tests of the Cisco ASA description that need the internals of the core: the save judged from its own reply, the enable that asks for no secret, the context switch inside another command, a rejected line inside a context, and the lone carriage return of the line-feed normalization.
/// </summary>
/// <remarks>
/// The tests of the description that read nothing of the internals of the core are in the test project of the Cisco package.
/// </remarks>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class CiscoAsaPlatformTests
{
	private const string HOST = "ciscoasa";

	private readonly ManualTimeProvider _time = new();

	private static CancellationToken Ct => TestSessions.Token;

	/// <summary>
	/// Verifies that a save the firewall rejects with <c>ERROR:</c> is reported as a failure that carries the matched text and names neither the text nor the output in its message, and that the
	/// session stays usable.
	/// </summary>
	[Fact]
	public async Task SaveConfigAsync_WhenTheFirewallRejectsTheSave_ThrowsWithTheMatchedError()
	{
		// Arrange
		AsaScript device = new(HOST, startPrivileged: true);
		ScriptedDeviceTransport transport = device.Attach(_time);
		await using DeviceSession session = await TestSessions.OpenAsync("cisco_asa", transport, _time);
		transport.On("write mem\n", "write mem\r\nERROR: % Invalid input detected at '^' marker.\r\n" + HOST + "#");

		// Act
		DeviceConfigException failure = await Assert.ThrowsAsync<DeviceConfigException>(() => session.SaveConfigAsync(cancellationToken: Ct));

		// Assert
		Assert.Equal("write mem", failure.Command);
		Assert.Equal("ERROR:", failure.MatchedError);
		Assert.DoesNotContain("Invalid input", failure.Message, StringComparison.Ordinal);
		Assert.True(session.IsShellStateKnown);
		Assert.True(await session.IsEnabledAsync(Ct));
	}

	/// <summary>
	/// Verifies that the save is judged from its own reply: a configuration line rejected earlier in the session leaves nothing that the save reads, so the save that follows is a success.
	/// </summary>
	[Fact]
	public async Task SaveConfigAsync_AfterARejectedLine_IsJudgedFromItsOwnReply()
	{
		// Arrange
		AsaScript device = new(HOST, startPrivileged: true);
		device.RejectedConfig.Add("bogus command");
		ScriptedDeviceTransport transport = device.Attach(_time);
		await using DeviceSession session = await TestSessions.OpenAsync("cisco_asa", transport, _time);
		_ = await Assert.ThrowsAsync<DeviceConfigException>(() => session.SendConfigAsync(["bogus command"], cancellationToken: Ct));

		// Act
		string output = await session.SaveConfigAsync(cancellationToken: Ct);

		// Assert
		Assert.Contains("[OK]", output, StringComparison.Ordinal);
		Assert.Equal(1, device.SaveCount);
	}

	/// <summary>
	/// Verifies that a firewall that reaches the privileged mode without asking for the secret is not given one: the flow ends at the privileged prompt.
	/// </summary>
	[Fact]
	public async Task OpenAsync_WhenEnableAsksForNoSecret_TypesNone()
	{
		// Arrange
		AsaScript device = new(HOST);
		ScriptedDeviceTransport transport = device.Attach(_time);
		Func<string, IReadOnlyList<ScriptChunk>?> script = transport.Responder!;
		transport.Responder = data =>
		{
			if (data != "enable\n")
			{
				return script(data);
			}

			// The firewall takes the command and grants the mode at once.
			_ = script(data);
			_ = script(TestSessions.SECRET + "\n");
			return [new ScriptChunk("enable\r\n" + device.Prompt)];
		};

		// Act
		await using DeviceSession session = await TestSessions.OpenAsync("cisco_asa", transport, _time);

		// Assert
		Assert.DoesNotContain(TestSessions.SECRET + "\n", transport.Writes);
		Assert.True(device.Privileged);
		Assert.Equal(HOST, session.BasePrompt);
	}

	/// <summary>
	/// Verifies for the contexts that a command that only holds the word <c>changeto</c> is sent like any other command, with one Enter key before it and none after it, and it leaves the base prompt
	/// alone.
	/// </summary>
	[Fact]
	public async Task SendCommandAsync_WithChangetoInsideAnotherCommand_IsNotAContextSwitch()
	{
		// Arrange
		const string COMMAND = "show running-config | include changeto context";
		AsaScript device = new(HOST, startPrivileged: true);
		device.ShowOutputs[COMMAND] = ["changeto context ctx1"];
		ScriptedDeviceTransport transport = device.Attach(_time);
		await using DeviceSession session = await TestSessions.OpenAsync("cisco_asa", transport, _time);
		int writesAfterOpen = transport.Writes.Count;

		// Act
		CommandResult result = await session.SendCommandAsync(COMMAND, null, Ct);

		// Assert
		Assert.Equal(["\n", COMMAND + "\n"], transport.Writes.Skip(writesAfterOpen));
		Assert.Contains("changeto context ctx1", result.Output, StringComparison.Ordinal);
		Assert.Equal(HOST, session.BasePrompt);
	}

	/// <summary>
	/// Verifies that a configuration line rejected in a context leaves the configuration mode of that context, and that the session stays in the context with its base prompt, ready for the next command.
	/// </summary>
	[Fact]
	public async Task SendConfigAsync_InAContext_AfterARejectedLine_StaysInTheContext()
	{
		// Arrange
		AsaScript device = new(HOST, startPrivileged: true);
		device.RejectedConfig.Add("bogus command");
		device.ShowOutputs["show clock"] = ["12:00:00.000 UTC"];
		ScriptedDeviceTransport transport = device.Attach(_time);
		await using DeviceSession session = await TestSessions.OpenAsync("cisco_asa", transport, _time);
		_ = await session.SendCommandAsync("changeto context ctx1", null, Ct);

		// Act
		DeviceConfigException failure = await Assert.ThrowsAsync<DeviceConfigException>(() => session.SendConfigAsync(["bogus command"], cancellationToken: Ct));
		CommandResult next = await session.SendCommandAsync("show clock", null, Ct);

		// Assert
		Assert.Equal("bogus command", failure.Command);
		Assert.Equal("ctx1", device.Context);
		Assert.False(device.InConfig);
		Assert.Equal(HOST + "/ctx1", session.BasePrompt);
		Assert.Contains("12:00:00.000 UTC", next.Output, StringComparison.Ordinal);
	}

	/// <summary>
	/// Verifies that a lone carriage return, which no line-end sequence of the platform takes, becomes a line feed: the terminal description has no field that drops a character.
	/// </summary>
	[Fact]
	public async Task ReplaceLineEnds_WithALoneCarriageReturn_TurnsItIntoALineFeed()
	{
		// Arrange
		AsaScript device = new(HOST, startPrivileged: true);
		ScriptedDeviceTransport transport = device.Attach(_time);
		await using DeviceSession session = await TestSessions.OpenAsync("cisco_asa", transport, _time);

		// Act
		string normalized = session.ReplaceLineEnds("a\rb");

		// Assert
		Assert.Equal("a\nb", normalized);
	}
}
