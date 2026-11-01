// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Drivers.MikroTik;

/// <summary>
/// Tests of the question that RouterOS leaves open when a command lacks a required argument. <c>/ip address add address=1.2.3.4</c> prints <c>interface: </c> and waits on the same line: there is no command prompt,
/// and the next line that is typed is taken as the value (in the capture it ended in <c>Script Error: action cancelled</c>).
/// </summary>
/// <remarks>
/// <para>
/// The driver must therefore not treat such a reply as complete, must not write a second line while the device shows no prompt (an Enter, a probe, or the next command would be swallowed as the value), must cancel the
/// question with Ctrl-C (<c>0x03</c>), and must report the command as failed. Captured at the sized login: Ctrl-C at the question ends the command with <c>Script Error: action cancelled</c> and the command prompt follows
/// (a bare Enter at the question does the same, so the Enter that a probe would send is a cancel and not a value); Ctrl-C at the command prompt draws a new prompt. The reply that ends the command holds the
/// text <c>Script Error</c>, which is how the failure is known. Handling the question is a duty of the session engine, not of the platform description: these tests pin what the session writes and reports.
/// </para>
/// <para>
/// A reply that stops at a field name is no question: <c>name: </c> in the middle of <c>/system identity print</c> looks like <c>interface: </c>, and the rest of the line follows within the quiet window.
/// </para>
/// </remarks>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public class MikroTikArgumentPromptTests
{
	private const string DEVICE_TYPE = "mikrotik_routeros";

	private const string MISSING_ARGUMENT = "/ip address add address=1.2.3.4";

	private const string CTRL_C = "\u0003";

	private readonly ManualTimeProvider _time = new();

	private static CancellationToken Ct => TestSessions.Token;

	/// <summary>
	/// Verifies that a command with a missing argument is reported as failed, that the next write after the command is the interrupt and not a line, that the question is gone and nothing was taken as its value, and that
	/// the next command gets its own reply.
	/// </summary>
	[Fact]
	public async Task SendCommandAsync_WithAMissingArgument_CancelsTheQuestionAndFails()
	{
		// Arrange
		MikroTikScript device = new();
		ScriptedDeviceTransport transport = device.Attach(_time);
		await using DeviceSession session = await TestSessions.OpenAsync(DEVICE_TYPE, transport, _time);
		int writesAfterOpen = transport.Writes.Count;

		// Act
		Exception? failure = await Record.ExceptionAsync(() => session.SendCommandAsync(MISSING_ARGUMENT, null, Ct));
		CommandResult next = await session.SendCommandAsync("/system identity print", null, Ct);

		// Assert
		string[] written = [.. transport.Writes.Skip(writesAfterOpen).Where(static write => !string.IsNullOrWhiteSpace(write))];
		NetTillerException classified = Assert.IsAssignableFrom<NetTillerException>(failure);
		Assert.False(classified.IsRetriable);
		Assert.Equal(DeviceStateImpact.None, classified.DeviceStateImpact);
		Assert.Equal(MISSING_ARGUMENT + "\r", written[0]);
		Assert.Equal(CTRL_C, written[1]);
		Assert.Equal(1, device.Interrupts);
		Assert.Empty(device.ConsumedAsArgument);
		Assert.False(device.AwaitsArgument);
		Assert.Empty(device.Applied);
		Assert.Equal("name: CHR", next.Output.Trim('\r', '\n').Trim());
	}

	/// <summary>
	/// Verifies the same for a configuration send: the lines after the one that left the question open are never written, the question is cancelled with the interrupt as the next write, and nothing is applied.
	/// </summary>
	[Fact]
	public async Task SendConfigAsync_WithAMissingArgument_CancelsTheQuestionAndDoesNotWriteTheNextLine()
	{
		// Arrange
		MikroTikScript device = new();
		ScriptedDeviceTransport transport = device.Attach(_time);
		await using DeviceSession session = await TestSessions.OpenAsync(DEVICE_TYPE, transport, _time);
		int writesAfterOpen = transport.Writes.Count;
		string[] lines = [MISSING_ARGUMENT, "/system identity set name=never"];

		// Act
		Exception? failure = await Record.ExceptionAsync(() => session.SendConfigAsync(lines, null, Ct));

		// Assert
		string[] written = [.. transport.Writes.Skip(writesAfterOpen)];
		Assert.IsAssignableFrom<NetTillerException>(failure);
		Assert.Equal(MISSING_ARGUMENT + "\r", written[0]);
		Assert.Equal(CTRL_C, written[1]);
		Assert.DoesNotContain(written, static write => write.Contains("never", StringComparison.Ordinal));
		Assert.Empty(device.ConsumedAsArgument);
		Assert.Empty(device.Applied);
		Assert.Equal("CHR", device.Identity);
	}

	/// <summary>
	/// Verifies that a reply that stops after a field name and continues within the quiet window (<c>  name: </c> and then <c>CHR</c>) is not read as a question: no interrupt is written and the reply is the complete
	/// output.
	/// </summary>
	[Fact]
	public async Task SendCommandAsync_WhenTheReplyStopsAfterAFieldName_DoesNotCancelAQuestion()
	{
		// Arrange
		MikroTikScript device = new();
		ScriptedDeviceTransport transport = device.Attach(_time);
		await using DeviceSession session = await TestSessions.OpenAsync(DEVICE_TYPE, transport, _time);
		string capture = MikroTikCaptures.SystemIdentityPrint;
		int split = capture.IndexOf("name: ", StringComparison.Ordinal) + "name: ".Length;
		transport.On("/system identity print\r", [new ScriptChunk(capture[..split]), new ScriptChunk(capture[split..], TimeSpan.FromMilliseconds(50))]);
		int writesAfterOpen = transport.Writes.Count;

		// Act
		CommandResult result = await session.SendCommandAsync("/system identity print", null, Ct);

		// Assert
		Assert.Equal("name: CHR", result.Output.Trim('\r', '\n').Trim());
		Assert.DoesNotContain(CTRL_C, transport.Writes.Skip(writesAfterOpen));
		Assert.Equal(["/system identity print\r"], transport.Writes.Skip(writesAfterOpen).Where(static write => !string.IsNullOrWhiteSpace(write)));
	}

	/// <summary>
	/// Verifies that a listing which stops right after a field name at the start of a line (<c>Flags: </c> of <c>/ip firewall filter print</c>, a captured line) and continues within the quiet window is not read as a
	/// question either: the text of the question also fits the end of a chunk that holds the first half of such a line, so only a pause decides.
	/// </summary>
	[Fact]
	public async Task SendCommandAsync_WhenAListingStopsAfterAFieldNameAtTheStartOfALine_DoesNotCancelAQuestion()
	{
		// Arrange
		MikroTikScript device = new();
		ScriptedDeviceTransport transport = device.Attach(_time);
		await using DeviceSession session = await TestSessions.OpenAsync(DEVICE_TYPE, transport, _time);
		string capture = MikroTikCaptures.SizedIpFirewallFilterPrint;
		int split = capture.IndexOf("Flags: ", StringComparison.Ordinal) + "Flags: ".Length;
		transport.On("/ip firewall filter print\r", [new ScriptChunk(capture[..split]), new ScriptChunk(capture[split..], TimeSpan.FromMilliseconds(50))]);
		int writesAfterOpen = transport.Writes.Count;

		// Act
		CommandResult result = await session.SendCommandAsync("/ip firewall filter print", null, Ct);

		// Assert
		Assert.Contains("Flags: X - DISABLED, I - INVALID; D - DYNAMIC", result.Output, StringComparison.Ordinal);
		Assert.DoesNotContain(CTRL_C, transport.Writes.Skip(writesAfterOpen));
		Assert.Equal(0, device.Interrupts);
	}

	/// <summary>
	/// Verifies that a caller who names the end of the reply is not second-guessed: with an expect pattern that is the question itself, the command returns at the question, nothing is written to cancel it, and the
	/// question is still open for the caller to answer (here: cancelled with a raw write).
	/// </summary>
	[Fact]
	public async Task SendCommandAsync_WithAReplyEndPatternThatIsTheQuestion_ReturnsAtTheQuestionAndWritesNothingToCancelIt()
	{
		// Arrange
		MikroTikScript device = new();
		ScriptedDeviceTransport transport = device.Attach(_time);
		await using DeviceSession session = await TestSessions.OpenAsync(DEVICE_TYPE, transport, _time);
		int writesAfterOpen = transport.Writes.Count;

		// Act
		CommandResult result = await session.SendCommandAsync(MISSING_ARGUMENT, new CommandOptions { ReplyEndPattern = "interface: " }, Ct);
		bool awaitsAfterTheCommand = device.AwaitsArgument;
		string[] writtenByTheCommand = [.. transport.Writes.Skip(writesAfterOpen)];
		await session.WriteAsync(CTRL_C, Ct);

		// Assert
		Assert.True(awaitsAfterTheCommand);
		Assert.NotNull(result);
		Assert.Equal([MISSING_ARGUMENT + "\r"], writtenByTheCommand);
		Assert.Equal(1, device.Interrupts);
	}

	/// <summary>
	/// Verifies that a device which does not draw a prompt after the interrupt is a failure of the read, not of the command: the exception is a read timeout (the question was written to, the answer never came), and the
	/// state of the shell is no longer known, so the session gives up on it.
	/// </summary>
	[Fact]
	public async Task SendCommandAsync_WhenTheDeviceDrawsNoPromptAfterTheInterrupt_TimesOutAndGivesUpTheShell()
	{
		// Arrange
		MikroTikScript device = new();
		ScriptedDeviceTransport transport = device.Attach(_time);
		await using DeviceSession session = await TestSessions.OpenAsync(DEVICE_TYPE, transport, _time);
		_ = transport.On(CTRL_C, []);

		// Act
		Exception? failure = await Record.ExceptionAsync(() => session.SendCommandAsync(MISSING_ARGUMENT, null, Ct));

		// Assert
		Assert.IsType<DeviceReadTimeoutException>(failure);
		Assert.False(session.IsShellStateKnown);
	}

	/// <summary>
	/// Verifies that a line which leaves the question open is rejected even when the caller's own error pattern does not know the question: the exception names the line and the text the device waited at, the lines
	/// after it are not written, and the lines before it stay on the device.
	/// </summary>
	[Fact]
	public async Task SendConfigAsync_WithAnErrorPatternThatDoesNotKnowTheQuestion_StillRejectsTheLine()
	{
		// Arrange
		MikroTikScript device = new();
		ScriptedDeviceTransport transport = device.Attach(_time);
		await using DeviceSession session = await TestSessions.OpenAsync(DEVICE_TYPE, transport, _time);
		string[] lines = ["/interface bridge add name=br-lab", MISSING_ARGUMENT, "/system identity set name=never"];

		// Act
		DeviceConfigException failure = await Assert.ThrowsAsync<DeviceConfigException>(() => session.SendConfigAsync(lines, new ConfigOptions { ErrorPattern = "this text is never printed" }, Ct));

		// Assert
		Assert.Equal(1, failure.LineIndex);
		Assert.Equal(MISSING_ARGUMENT, failure.Command);
		Assert.Contains("interface:", failure.MatchedError, StringComparison.Ordinal);
		Assert.Equal(1, failure.RetainedLineCount);
		Assert.Equal(["/interface bridge add name=br-lab"], device.Applied);
		Assert.Equal("CHR", device.Identity);
		Assert.False(device.AwaitsArgument);
	}
}
