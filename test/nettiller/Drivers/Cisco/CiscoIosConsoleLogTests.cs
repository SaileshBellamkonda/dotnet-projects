// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Drivers.Cisco;

/// <summary>
/// Scripted tests of the <c>cisco_ios</c> driver on a console session, where the device prints its log messages into the exchange: after the prompt it just drew, and inside the echo of a command.
/// </summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class CiscoIosConsoleLogTests
{
	private const string CONFIGURED = "%SYS-5-CONFIG_I: Configured from console by console";

	private const string UPDOWN = "%LINEPROTO-5-UPDOWN: Line protocol on Interface Loopback0, changed state to up";

	private const string STAMP = "*Jan  1 00:00:01.000: ";

	// A clock that is set has no asterisk, so the message can begin with a letter.
	private const string SYNCED_STAMP = "Jan  1 2026 00:00:01.000 UTC: ";

	private readonly ManualTimeProvider _time = new();

	private static CancellationToken Ct => TestSessions.Token;

	/// <summary>Gets the ways a message follows the prompt that the device drew after it left the configuration mode.</summary>
	public static TheoryData<string> AfterPrompt =>
	[
		"\r\n" + STAMP + CONFIGURED + "\r\n",
		STAMP + CONFIGURED + "\r\n",
		SYNCED_STAMP + CONFIGURED + "\r\n",
		CONFIGURED + "\r\n",
		"\r\n000123: " + STAMP + CONFIGURED + "\r\n\r\n000124: " + STAMP + UPDOWN + "\r\n",
	];

	/// <summary>Gets the echoes of <c>write memory</c> with a message inside them.</summary>
	public static TheoryData<string> InsideEcho =>
	[
		"write mem" + STAMP + UPDOWN + "\r\nory\r\n",
		"write mem" + SYNCED_STAMP + CONFIGURED + "\r\nory\r\n",
		"w\r\n" + STAMP + CONFIGURED + "\r\nrite memory\r\n",
		"write " + CONFIGURED + "\r\n\r\n" + STAMP + UPDOWN + "\r\nmemory\r\n",
		"write memory" + STAMP + UPDOWN + "\r\n",
		"write memory" + SYNCED_STAMP + UPDOWN + "\r\n",
		"\r\n" + STAMP + UPDOWN + "\r\nwrite memory\r\n",
	];

	/// <summary>
	/// Verifies that a message after the prompt that follows <c>end</c> neither ends the send in a read timeout nor keeps the save from being sent.
	/// </summary>
	/// <param name="message">What the device prints after that prompt.</param>
	[Theory]
	[MemberData(nameof(AfterPrompt))]
	public async Task SendConfigAsync_WithAMessageAfterThePromptOfEnd_Saves(string message)
	{
		// Arrange
		CiscoIosScript device = new("router", startPrivileged: true);
		ScriptedDeviceTransport transport = Noisy(device, (data, reply) => data == "end\n" ? reply + message : reply);
		await using DeviceSession session = await TestSessions.OpenAsync("cisco_ios", transport, _time);

		// Act
		ConfigResult result = await session.SendConfigAsync(["hostname router"], new ConfigOptions { SaveAfter = true }, Ct);

		// Assert
		Assert.True(result.Saved);
		Assert.Equal(1, device.SaveCount);
		Assert.False(device.InConfig);
		Assert.True(session.IsShellStateKnown);
	}

	/// <summary>
	/// Verifies that the message can arrive on its own, after the prompt was read.
	/// </summary>
	[Fact]
	public async Task SendConfigAsync_WithAMessageThatArrivesLate_Saves()
	{
		// Arrange
		CiscoIosScript device = new("router", startPrivileged: true);
		ScriptedDeviceTransport? transport = null;
		transport = Noisy(device, (data, reply) =>
		{
			if (data == "end\n")
			{
				transport!.EmitAfter(TimeSpan.FromMilliseconds(5), "\r\n" + STAMP + CONFIGURED + "\r\n");
			}

			return reply;
		});
		await using DeviceSession session = await TestSessions.OpenAsync("cisco_ios", transport, _time);

		// Act
		ConfigResult result = await session.SendConfigAsync(["hostname router"], new ConfigOptions { SaveAfter = true }, Ct);

		// Assert
		Assert.True(result.Saved);
		Assert.Equal(1, device.SaveCount);
	}

	/// <summary>
	/// Verifies that a message inside the echo of the save, or around it, leaves the save sent and confirmed.
	/// </summary>
	/// <param name="echo">The echo as the device draws it.</param>
	[Theory]
	[MemberData(nameof(InsideEcho))]
	public async Task SendConfigAsync_WithAMessageInsideTheEchoOfTheSave_Saves(string echo)
	{
		// Arrange
		CiscoIosScript device = new("router", startPrivileged: true);
		ScriptedDeviceTransport transport = Noisy(device, (data, reply) => data == "write memory\n" ? reply.Replace("write memory\r\n", echo, StringComparison.Ordinal) : reply);
		await using DeviceSession session = await TestSessions.OpenAsync("cisco_ios", transport, _time);

		// Act
		ConfigResult result = await session.SendConfigAsync(["hostname router"], new ConfigOptions { SaveAfter = true }, Ct);

		// Assert
		Assert.True(result.Saved);
		Assert.Equal(1, device.SaveCount);
	}

	/// <summary>
	/// Verifies that a command whose echo holds a message returns the output of the command without its echo.
	/// </summary>
	/// <param name="echo">The echo as the device draws it.</param>
	[Theory]
	[MemberData(nameof(InsideEcho))]
	public async Task SendCommandAsync_WithAMessageInsideTheEcho_ReturnsTheOutput(string echo)
	{
		// Arrange
		CiscoIosScript device = new("router", startPrivileged: true);
		ScriptedDeviceTransport transport = Noisy(device, (data, reply) => data == "write memory\n" ? reply.Replace("write memory\r\n", echo, StringComparison.Ordinal) : reply);
		await using DeviceSession session = await TestSessions.OpenAsync("cisco_ios", transport, _time);

		// Act
		CommandResult result = await session.SendCommandAsync("write memory", cancellationToken: Ct);

		// Assert
		Assert.Equal("Building configuration...\n[OK]", result.Output);
		Assert.Equal("router#", result.Prompt);
	}

	/// <summary>
	/// Verifies that a message after the prompt that ends a reply leaves the output, the prompt and the next command as they are.
	/// </summary>
	/// <param name="message">What the device prints after the prompt.</param>
	[Theory]
	[MemberData(nameof(AfterPrompt))]
	public async Task SendCommandAsync_WithAMessageAfterThePrompt_ReturnsTheOutput(string message)
	{
		// Arrange
		CiscoIosScript device = new("router", startPrivileged: true);
		device.ShowOutputs["show clock"] = ["12:00:00 UTC"];
		ScriptedDeviceTransport transport = Noisy(device, (data, reply) => data == "show clock\n" || data == "\n" ? reply + message : reply);
		await using DeviceSession session = await TestSessions.OpenAsync("cisco_ios", transport, _time);

		// Act
		CommandResult first = await session.SendCommandAsync("show clock", cancellationToken: Ct);
		CommandResult second = await session.SendCommandAsync("show clock", cancellationToken: Ct);

		// Assert
		Assert.Equal("12:00:00 UTC", first.Output);
		Assert.Equal("12:00:00 UTC", second.Output);
		Assert.Equal("router#", second.Prompt);
		Assert.True(await session.IsEnabledAsync(Ct));
	}

	/// <summary>
	/// Verifies that the messages a command lists are its output: nothing is taken out of a reply.
	/// </summary>
	[Fact]
	public async Task SendCommandAsync_ShowLogging_KeepsTheMessages()
	{
		// Arrange
		CiscoIosScript device = new("router", startPrivileged: true);
		device.ShowOutputs["show logging"] = [STAMP + CONFIGURED, STAMP + UPDOWN];
		ScriptedDeviceTransport transport = device.Attach(_time);
		await using DeviceSession session = await TestSessions.OpenAsync("cisco_ios", transport, _time);

		// Act
		CommandResult result = await session.SendCommandAsync("show logging", cancellationToken: Ct);

		// Assert
		Assert.Equal(STAMP + CONFIGURED + "\n" + STAMP + UPDOWN, result.Output);
	}

	/// <summary>
	/// Verifies that a rejected line is still a rejected line when messages surround it: a reply that holds a percent sign is judged as before.
	/// </summary>
	[Fact]
	public async Task SendConfigAsync_WithARejectedLineAmongMessages_ThrowsDeviceConfigException()
	{
		// Arrange
		CiscoIosScript device = new("router", startPrivileged: true);
		device.RejectedConfig.Add("bogus");
		ScriptedDeviceTransport transport = Noisy(device, (data, reply) => data == "bogus\n" ? reply + STAMP + UPDOWN + "\r\n" : reply);
		await using DeviceSession session = await TestSessions.OpenAsync("cisco_ios", transport, _time);

		// Act
		Task<ConfigResult> send = session.SendConfigAsync(["bogus"], new ConfigOptions { SaveAfter = true }, Ct);

		// Assert
		DeviceConfigException exception = await Assert.ThrowsAsync<DeviceConfigException>(() => send);
		Assert.Contains("% Invalid input", exception.MatchedError, StringComparison.Ordinal);
		Assert.Equal(0, device.SaveCount);
		Assert.False(device.InConfig);
	}

	/// <summary>
	/// Verifies that messages inside the echoes of the preparation and of a configuration line do not fail the session.
	/// </summary>
	[Fact]
	public async Task SendConfigAsync_WithAMessageInsideTheEchoOfALine_SendsTheLines()
	{
		// Arrange
		CiscoIosScript device = new("router", startPrivileged: true);
		ScriptedDeviceTransport transport = Noisy(device, static (data, reply) => data switch
		{
			"terminal length 0\n" => reply.Replace("terminal length 0", "terminal len" + STAMP + UPDOWN + "\r\ngth 0", StringComparison.Ordinal),
			"hostname router\n" => reply.Replace("hostname router", "hostname r" + SYNCED_STAMP + UPDOWN + "\r\nouter", StringComparison.Ordinal),
			_ => reply,
		});
		await using DeviceSession session = await TestSessions.OpenAsync("cisco_ios", transport, _time);

		// Act
		ConfigResult result = await session.SendConfigAsync(["hostname router"], cancellationToken: Ct);

		// Assert
		Assert.Contains("hostname router", result.Output, StringComparison.Ordinal);
		Assert.Equal(["hostname router"], device.AppliedConfig);
	}

	// The script, with what the device prints into the exchange added to the reply it gives to a write.
	private ScriptedDeviceTransport Noisy(CiscoIosScript device, Func<string, string, string> noise)
	{
		ScriptedDeviceTransport transport = device.Attach(_time);
		Func<string, IReadOnlyList<ScriptChunk>?> script = transport.Responder!;
		transport.Responder = data => script(data) is { } chunks ? [.. chunks.Select(chunk => chunk with { Text = noise(data, chunk.Text) })] : null;
		return transport;
	}
}
