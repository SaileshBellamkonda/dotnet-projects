// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Core;

/// <summary>
/// Tests of a command that moves the session into another context of the device (<see cref="PromptSpec.ContextSwitchPattern"/>): the reply ends at any prompt, the base prompt is found again,
/// and a command that only mentions the word is an ordinary command.
/// </summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class ContextSwitchCommandTests
{
	private const string SWITCH_PATTERN = @"^[ \t]*changeto[ \t]";

	private readonly ManualTimeProvider _time = new();

	private static CancellationToken Ct => TestSessions.Token;

	/// <summary>
	/// Verifies that a context command that shrinks the name of the prompt still ends: <c>changeto system</c> from a context prints a prompt that does not start with the base prompt the session had.
	/// </summary>
	[Fact]
	public async Task SendCommandAsync_WhenTheNewPromptDoesNotStartWithTheOldBasePrompt_StillEndsAndRebases()
	{
		// Arrange
		(DeviceSession session, _, AsaScript device) = await OpenAsync(SWITCH_PATTERN);
		await using DeviceSession scope = session;
		await session.SendCommandAsync("changeto context ctx1", null, Ct);

		// Act
		CommandResult result = await session.SendCommandAsync("changeto system", null, Ct);

		// Assert
		Assert.Null(device.Context);
		Assert.Equal("ciscoasa", session.BasePrompt);
		Assert.Equal("ciscoasa#", result.Prompt);
	}

	/// <summary>
	/// Verifies that the name of the configuration mode is cut from the base prompt after a context command sent from that mode, so the base prompt is the same in every mode of the context.
	/// </summary>
	[Fact]
	public async Task SendCommandAsync_WithAContextCommandInConfigMode_StripsTheModeFromTheBasePrompt()
	{
		// Arrange
		(DeviceSession session, _, AsaScript device) = await OpenAsync(SWITCH_PATTERN);
		await using DeviceSession scope = session;
		await session.EnterConfigModeAsync(null, Ct);

		// Act
		await session.SendCommandAsync("changeto context ctx1", null, Ct);

		// Assert
		Assert.Equal("ciscoasa/ctx1(config)#", device.Prompt);
		Assert.Equal("ciscoasa/ctx1", session.BasePrompt);
	}

	/// <summary>
	/// Verifies that a pattern the caller names ends the read instead of the prompt of the platform, and that the base prompt is found again all the same.
	/// </summary>
	[Fact]
	public async Task SendCommandAsync_WithAContextCommandAndAReplyEndPattern_UsesTheCallersPattern()
	{
		// Arrange
		(DeviceSession session, ScriptedDeviceTransport transport, _) = await OpenAsync(SWITCH_PATTERN);
		await using DeviceSession scope = session;
		int writesAfterOpen = transport.Writes.Count;

		// Act
		CommandResult result = await session.SendCommandAsync("changeto context ctx2", new CommandOptions { ReplyEndPattern = "ctx2#", StripPrompt = false }, Ct);

		// Assert
		Assert.EndsWith("ctx2#", result.Output, StringComparison.Ordinal);
		Assert.Null(result.Prompt);
		Assert.Equal(["changeto context ctx2\n", "\n"], transport.Writes.Skip(writesAfterOpen));
		Assert.Equal("ciscoasa/ctx2", session.BasePrompt);
	}

	/// <summary>
	/// Verifies that a context command read by the quiet period also finds the base prompt again.
	/// </summary>
	[Fact]
	public async Task SendCommandAsync_WithAContextCommandAndTiming_FindsTheBasePromptAgain()
	{
		// Arrange
		(DeviceSession session, ScriptedDeviceTransport transport, _) = await OpenAsync(SWITCH_PATTERN);
		await using DeviceSession scope = session;
		int writesAfterOpen = transport.Writes.Count;

		// Act
		await session.SendCommandAsync("changeto context ctx1", new CommandOptions { ReadUntilQuiet = true }, Ct);

		// Assert
		Assert.Equal(["changeto context ctx1\n", "\n"], transport.Writes.Skip(writesAfterOpen));
		Assert.Equal("ciscoasa/ctx1", session.BasePrompt);
	}

	/// <summary>
	/// Verifies that a context command sent as a configuration line ends at the prompt of the new context, the base prompt is found again, and the line after it is written.
	/// </summary>
	/// <returns>A task that completes when the send was asserted.</returns>
	[Fact]
	public async Task SendConfigAsync_WithAContextCommand_RebasesAndWritesTheNextLine()
	{
		// Arrange
		(DeviceSession session, _, AsaScript device) = await OpenAsync(SWITCH_PATTERN);
		await using DeviceSession scope = session;

		// Act
		await session.SendConfigAsync(["changeto context ctx1", "hostname edge1"], null, Ct);

		// Assert
		Assert.Equal("ctx1", device.Context);
		Assert.Contains("hostname edge1", device.AppliedConfig);
		Assert.Equal("ciscoasa/ctx1", session.BasePrompt);
	}

	/// <summary>
	/// Verifies that a context command sent as a configuration line whose new prompt does not start with the old base prompt still ends (<c>changeto system</c> from a context), and that the line after
	/// it is written to the new context.
	/// </summary>
	/// <returns>A task that completes when the send was asserted.</returns>
	[Fact]
	public async Task SendConfigAsync_WhenTheNewPromptDoesNotStartWithTheOldBasePrompt_StillEndsAndRebases()
	{
		// Arrange
		(DeviceSession session, _, AsaScript device) = await OpenAsync(SWITCH_PATTERN);
		await using DeviceSession scope = session;
		await session.SendCommandAsync("changeto context ctx1", null, Ct);

		// Act
		await session.SendConfigAsync(["changeto system", "hostname edge2"], null, Ct);

		// Assert
		Assert.Null(device.Context);
		Assert.Contains("hostname edge2", device.AppliedConfig);
		Assert.Equal("ciscoasa", session.BasePrompt);
	}

	/// <summary>
	/// Verifies that a command that only mentions the word is an ordinary command: the Enter comes first, and the base prompt stays.
	/// </summary>
	[Fact]
	public async Task SendCommandAsync_WithACommandThatOnlyMentionsTheWord_IsAnOrdinaryCommand()
	{
		// Arrange
		(DeviceSession session, ScriptedDeviceTransport transport, AsaScript device) = await OpenAsync(SWITCH_PATTERN);
		await using DeviceSession scope = session;
		device.ShowOutputs["show running-config | include changeto"] = ["changeto context ctx1"];
		int writesAfterOpen = transport.Writes.Count;

		// Act
		CommandResult result = await session.SendCommandAsync("show running-config | include changeto", null, Ct);

		// Assert
		Assert.Equal(["\n", "show running-config | include changeto\n"], transport.Writes.Skip(writesAfterOpen));
		Assert.Equal("ciscoasa", session.BasePrompt);
		Assert.Equal("changeto context ctx1", result.Output);
	}

	/// <summary>
	/// Verifies why the rule exists: a platform without it sends the Enter first and waits for the old prompt, which the new context never prints.
	/// </summary>
	[Fact]
	public async Task SendCommandAsync_OnAPlatformWithoutAContextCommand_WaitsForThePromptOfTheOldContext()
	{
		// Arrange
		(DeviceSession session, ScriptedDeviceTransport transport, _) = await OpenAsync(contextSwitchPattern: null);
		await using DeviceSession scope = session;
		int writesAfterOpen = transport.Writes.Count;

		// Act
		Task<CommandResult> send = session.SendCommandAsync("changeto context ctx1", null, Ct);

		// Assert
		await Assert.ThrowsAsync<DeviceReadTimeoutException>(() => send);
		Assert.Equal(["\n", "changeto context ctx1\n"], transport.Writes.Skip(writesAfterOpen));
	}

	private async Task<(DeviceSession Session, ScriptedDeviceTransport Transport, AsaScript Device)> OpenAsync(string? contextSwitchPattern)
	{
		PlatformDescriptor descriptor = CiscoDescriptors.Common with
		{
			Name = "context_test",
			Setup = [],
			Save = null,
			ErrorPatterns = [CiscoDescriptors.Rejection],
			Prompt = CiscoDescriptors.Prompt with
			{
				BasePromptAfterSetup = false,
				BasePromptStrip = @"\(conf.*",
				ContextSwitchPattern = contextSwitchPattern,
			},
		};
		DeviceDriverRegistry registry = AllDrivers.Registry.ToBuilder().Add("context_test", () => new ContextDriver(descriptor)).Build();
		AsaScript device = new("ciscoasa", startPrivileged: true);
		ScriptedDeviceTransport transport = device.Attach(_time);
		DeviceSession session = await TestSessions.OpenAsync(transport, TestSessions.Options("context_test", _time, driverRegistry: registry));
		return (session, transport, device);
	}

	private sealed class ContextDriver(PlatformDescriptor descriptor) : DeviceDriver(descriptor);
}
