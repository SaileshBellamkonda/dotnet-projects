// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using GoldBull.NetTiller.Core.Contracts;
using GoldBull.NetTiller.Core.Engine;

namespace GoldBull.NetTiller.Core.Sessions;

/// <summary>
/// Tests of whose text each write of a session carries: the text a caller hands to the session (a raw write, a command, a configuration line, an explicit configuration retrieval command) against the text the engine
/// writes by itself (the Enter that finds the prompt, the lines of a driver hook, the answer to a pager, the probes of detection, the commands of a file transfer, the default retrieval command).
/// </summary>
/// <remarks>
/// The observer on the context (<see cref="SessionContext.OriginProbe"/>) is set after the session is open, so the writes of the open are not seen. The origin of every write is decided where the text enters the session,
/// and the observer sees each write before it reaches the transport, so a test can tell the origin of a write that the wire cannot show.
/// </remarks>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class DeviceSessionWriteOriginTests
{
	private readonly ManualTimeProvider _time = new();

	private static CancellationToken Ct => TestSessions.Token;

	/// <summary>A write as the observer of the context saw it.</summary>
	/// <param name="Origin">Whose text the write carried.</param>
	/// <param name="Text">The text, as it went to the transport.</param>
	private readonly record struct ObservedWrite(WriteOrigin Origin, string Text);

	private async Task<(DeviceSession Session, ScriptedDeviceTransport Transport, CiscoIosScript Device, List<ObservedWrite> Writes)> OpenIosAsync()
	{
		CiscoIosScript device = new("router", startPrivileged: true);
		ScriptedDeviceTransport transport = device.Attach(_time);
		DeviceSession session = await TestSessions.OpenAsync("cisco_ios", transport, _time);
		List<ObservedWrite> writes = [];
		session.Context.OriginProbe = (origin, text) => writes.Add(new ObservedWrite(origin, text));
		return (session, transport, device, writes);
	}

	// The observer must have seen exactly what reached the transport since it was set: otherwise a write path could bypass the origin without a test noticing.
	private static void AssertSawEveryWrite(ScriptedDeviceTransport transport, int writesBefore, List<ObservedWrite> writes) =>
		Assert.Equal(transport.Writes.Skip(writesBefore), writes.Select(static write => write.Text));

	#region Caller text

	/// <summary>
	/// Verifies that the raw text of <see cref="DeviceSession.WriteAsync"/> is the caller's, exactly as it was passed.
	/// </summary>
	[Fact]
	public async Task WriteAsync_WithRawText_ReportsItAsCallerOrigin()
	{
		// Arrange
		(DeviceSession session, ScriptedDeviceTransport transport, _, List<ObservedWrite> writes) = await OpenIosAsync();
		await using DeviceSession scope = session;
		int writesBefore = transport.Writes.Count;

		// Act
		await session.WriteAsync("show clock\n", Ct);

		// Assert
		Assert.Equal([new ObservedWrite(WriteOrigin.Caller, "show clock\n")], writes);
		AssertSawEveryWrite(transport, writesBefore, writes);
	}

	/// <summary>
	/// Verifies that a command is the caller's while the Enter that finds the prompt before it is the engine's.
	/// </summary>
	[Fact]
	public async Task SendCommandAsync_WithACommand_ReportsTheCommandAsCallerAndTheEnterAsEngine()
	{
		// Arrange
		(DeviceSession session, ScriptedDeviceTransport transport, CiscoIosScript device, List<ObservedWrite> writes) = await OpenIosAsync();
		await using DeviceSession scope = session;
		device.ShowOutputs["show version"] = ["Cisco IOS Software"];
		int writesBefore = transport.Writes.Count;

		// Act
		await session.SendCommandAsync("show version", null, Ct);

		// Assert
		Assert.Equal([new ObservedWrite(WriteOrigin.Engine, session.Context.EnterSequence), new ObservedWrite(WriteOrigin.Caller, session.AsTypedLine("show version"))], writes);
		AssertSawEveryWrite(transport, writesBefore, writes);
	}

	/// <summary>
	/// Verifies that the command of the quiet-period variant (<see cref="CommandOptions.ReadUntilQuiet"/>) is the caller's too, and that it is the only write.
	/// </summary>
	[Fact]
	public async Task SendCommandAsync_WithTiming_ReportsTheCommandAsCallerOrigin()
	{
		// Arrange
		(DeviceSession session, ScriptedDeviceTransport transport, CiscoIosScript device, List<ObservedWrite> writes) = await OpenIosAsync();
		await using DeviceSession scope = session;
		device.ShowOutputs["show clock"] = ["12:00:00 UTC"];
		int writesBefore = transport.Writes.Count;

		// Act
		await session.SendCommandAsync("show clock", new CommandOptions { ReadUntilQuiet = true }, Ct);

		// Assert
		Assert.Equal([new ObservedWrite(WriteOrigin.Caller, session.AsTypedLine("show clock"))], writes);
		AssertSawEveryWrite(transport, writesBefore, writes);
	}

	/// <summary>
	/// Verifies that every configuration line the caller passes is written as the caller's text, in order, and that nothing else is: the lines that enter and leave configuration mode are the engine's.
	/// </summary>
	[Fact]
	public async Task SendConfigAsync_WithLines_ReportsEveryLineAsCallerOrigin()
	{
		// Arrange
		(DeviceSession session, ScriptedDeviceTransport transport, CiscoIosScript device, List<ObservedWrite> writes) = await OpenIosAsync();
		await using DeviceSession scope = session;
		string[] lines = ["hostname lab1", "interface GigabitEthernet0/1", "description uplink"];
		int writesBefore = transport.Writes.Count;

		// Act
		await session.SendConfigAsync(lines, null, Ct);

		// Assert
		Assert.Equal([.. lines.Select(session.AsTypedLine)], writes.Where(static write => write.Origin == WriteOrigin.Caller).Select(static write => write.Text));
		Assert.Equal(lines, device.AppliedConfig);
		Assert.Contains(writes, static write => write.Origin == WriteOrigin.Engine && write.Text.StartsWith("configure terminal", StringComparison.Ordinal));
		AssertSawEveryWrite(transport, writesBefore, writes);
	}

	/// <summary>
	/// Verifies that a retrieval whose command the caller names sends that command as the caller's text.
	/// </summary>
	[Fact]
	public async Task GetConfigAsync_WithAnExplicitCommand_ReportsTheCommandAsCallerOrigin()
	{
		// Arrange
		(DeviceSession session, ScriptedDeviceTransport transport, CiscoIosScript device, List<ObservedWrite> writes) = await OpenIosAsync();
		await using DeviceSession scope = session;
		device.ShowOutputs["show running-config all"] = ["hostname lab1"];
		int writesBefore = transport.Writes.Count;

		// Act
		await session.GetConfigAsync(ConfigSource.Running, new ConfigRetrievalOptions { Command = "show running-config all" }, Ct);

		// Assert
		Assert.Equal([session.AsTypedLine("show running-config all")], writes.Where(static write => write.Origin == WriteOrigin.Caller).Select(static write => write.Text));
		Assert.DoesNotContain(writes, static write => write.Origin == WriteOrigin.Engine && write.Text.Contains("running-config", StringComparison.Ordinal));
		AssertSawEveryWrite(transport, writesBefore, writes);
	}

	#endregion

	#region Engine text

	/// <summary>
	/// Verifies that a retrieval with the command of the platform writes engine text only: the caller handed over no text.
	/// </summary>
	[Fact]
	public async Task GetConfigAsync_WithTheDefaultCommand_ReportsEveryWriteAsEngineOrigin()
	{
		// Arrange
		(DeviceSession session, ScriptedDeviceTransport transport, CiscoIosScript device, List<ObservedWrite> writes) = await OpenIosAsync();
		await using DeviceSession scope = session;
		device.ShowOutputs["show running-config"] = ["hostname lab1"];
		int writesBefore = transport.Writes.Count;

		// Act
		string configuration = await session.GetConfigAsync(ConfigSource.Running, Ct);

		// Assert
		Assert.Contains("hostname lab1", configuration, StringComparison.Ordinal);
		Assert.Contains(new ObservedWrite(WriteOrigin.Engine, session.AsTypedLine("show running-config")), writes);
		Assert.All(writes, static write => Assert.Equal(WriteOrigin.Engine, write.Origin));
		AssertSawEveryWrite(transport, writesBefore, writes);
	}

	/// <summary>
	/// Verifies that options which name no command (only a read timeout) leave the command the platform's, so the write is still the engine's.
	/// </summary>
	[Fact]
	public async Task GetConfigAsync_WithOptionsThatNameNoCommand_ReportsEveryWriteAsEngineOrigin()
	{
		// Arrange
		(DeviceSession session, ScriptedDeviceTransport transport, CiscoIosScript device, List<ObservedWrite> writes) = await OpenIosAsync();
		await using DeviceSession scope = session;
		device.ShowOutputs["show running-config"] = ["hostname lab1"];
		int writesBefore = transport.Writes.Count;

		// Act
		await session.GetConfigAsync(ConfigSource.Running, new ConfigRetrievalOptions { ReadTimeout = TimeSpan.FromSeconds(30) }, Ct);

		// Assert
		Assert.NotEmpty(writes);
		Assert.All(writes, static write => Assert.Equal(WriteOrigin.Engine, write.Origin));
		AssertSawEveryWrite(transport, writesBefore, writes);
	}

	/// <summary>
	/// Verifies that the command a file transfer command set runs is the engine's text, whatever command set sends it: the caller of a transfer names a path, never a command.
	/// </summary>
	[Fact]
	public async Task RunAsync_OfAFileTransferCommandSet_ReportsTheCommandAsEngineOrigin()
	{
		// Arrange
		(DeviceSession session, ScriptedDeviceTransport transport, CiscoIosScript device, List<ObservedWrite> writes) = await OpenIosAsync();
		await using DeviceSession scope = session;
		device.ShowOutputs["dir flash:"] = ["Directory of flash:/"];
		int writesBefore = transport.Writes.Count;

		// Act
		string output = await PlainCommandSet.Run(session, "dir flash:", null, Ct);

		// Assert
		Assert.Contains("Directory of flash:/", output, StringComparison.Ordinal);
		Assert.Contains(new ObservedWrite(WriteOrigin.Engine, session.AsTypedLine("dir flash:")), writes);
		Assert.All(writes, static write => Assert.Equal(WriteOrigin.Engine, write.Origin));
		AssertSawEveryWrite(transport, writesBefore, writes);
	}

	/// <summary>
	/// Verifies that the lines of a probe of device type detection are the engine's.
	/// </summary>
	[Fact]
	public async Task RunProbesAsync_WithProbeLines_ReportsThemAsEngineOrigin()
	{
		// Arrange
		(DeviceSession session, ScriptedDeviceTransport transport, _, List<ObservedWrite> writes) = await OpenIosAsync();
		await using DeviceSession scope = session;
		int writesBefore = transport.Writes.Count;

		// Act
		await session.RunProbesAsync<int>(
			async (channel, token) =>
			{
				await channel.WriteLineAsync("show version", token);
				await channel.WriteAsync("?", token);
				return 0;
			},
			Ct);

		// Assert
		Assert.Equal([new ObservedWrite(WriteOrigin.Engine, session.AsTypedLine("show version")), new ObservedWrite(WriteOrigin.Engine, "?")], writes);
		AssertSawEveryWrite(transport, writesBefore, writes);
	}

	/// <summary>
	/// Verifies that the quit key the session writes to leave the pager of a device is the engine's, while the command that led to the pager is the caller's.
	/// </summary>
	[Fact]
	public async Task SendCommandAsync_WhenAPagerPromptShows_ReportsTheQuitKeyAsEngineOrigin()
	{
		// Arrange
		MikroTikScript device = new(terminal: MikroTikScript.TerminalStyle.Default);
		ScriptedDeviceTransport transport = device.Attach(_time);
		await using DeviceSession session = await TestSessions.OpenAsync("mikrotik_routeros", transport, _time);
		List<ObservedWrite> writes = [];
		session.Context.OriginProbe = (origin, text) => writes.Add(new ObservedWrite(origin, text));

		// Act
		await Assert.ThrowsAsync<DeviceReadException>(() => session.SendCommandAsync("/ip route print detail", null, Ct));

		// Assert
		Assert.Equal([new ObservedWrite(WriteOrigin.Caller, session.AsTypedLine("/ip route print detail")), new ObservedWrite(WriteOrigin.Engine, "q")], writes.Where(static write => !string.IsNullOrWhiteSpace(write.Text)));
	}

	/// <summary>
	/// Verifies where the text a caller chose for configuration mode is judged: the driver hook that enters the mode writes it, and a hook writes engine text, so the context reports it as the engine's. The member that
	/// receives the text from the caller is the place to judge it.
	/// </summary>
	[Fact]
	public async Task EnterConfigModeAsync_WithACommand_ReportsTheCommandAsEngineOriginBecauseTheHookWritesIt()
	{
		// Arrange
		(DeviceSession session, ScriptedDeviceTransport transport, CiscoIosScript device, List<ObservedWrite> writes) = await OpenIosAsync();
		await using DeviceSession scope = session;
		int writesBefore = transport.Writes.Count;

		// Act
		await session.EnterConfigModeAsync("configure terminal", Ct);

		// Assert
		Assert.True(device.InConfig);
		Assert.Contains(writes, static write => write.Text.StartsWith("configure terminal", StringComparison.Ordinal));
		Assert.All(writes, static write => Assert.Equal(WriteOrigin.Engine, write.Origin));
		AssertSawEveryWrite(transport, writesBefore, writes);
	}

	#endregion

	#region The context

	/// <summary>
	/// Verifies that the lines and the raw text a driver hook writes through the context are the engine's, and that the secret a hook types is reported by its terminator only, never by its text.
	/// </summary>
	[Fact]
	public async Task DriverSurface_OfTheContext_ReportsEngineOriginAndNeverTheSecret()
	{
		// Arrange
		await using ScriptedDeviceTransport transport = new(_time);
		SessionContext context = new(transport, TestSessions.Options("cisco_ios", _time), VendorDescriptors.CiscoIos(), new SecretSet(TestSessions.PASSWORD, TestSessions.SECRET), new PatternCache());
		List<ObservedWrite> writes = [];
		context.OriginProbe = (origin, text) => writes.Add(new ObservedWrite(origin, text));

		// Act
		await context.WriteLineAsync("show version", Ct);
		await context.WriteAsync("y", Ct);
		await context.WriteSecretAsync(DriverSecret.PrivilegedModeSecret, Ct);

		// Assert
		Assert.Equal([new ObservedWrite(WriteOrigin.Engine, "show version\n"), new ObservedWrite(WriteOrigin.Engine, "y"), new ObservedWrite(WriteOrigin.Engine, "\n")], writes);
		Assert.DoesNotContain(writes, static write => write.Text.Contains(TestSessions.SECRET, StringComparison.Ordinal));
		Assert.Equal(["show version\n", "y", TestSessions.SECRET + "\n"], transport.Writes);
	}

	/// <summary>
	/// Verifies that the context writes a text with the origin it is given and reports that origin, for both origins.
	/// </summary>
	/// <param name="fromCaller"><see langword="true"/> to name the origin of the caller, <see langword="false"/> to name the engine.</param>
	[Theory]
	[InlineData(true)]
	[InlineData(false)]
	public async Task WriteRawAsync_WithAnOrigin_ReportsThatOrigin(bool fromCaller)
	{
		// Arrange
		WriteOrigin origin = fromCaller ? WriteOrigin.Caller : WriteOrigin.Engine;
		await using ScriptedDeviceTransport transport = new(_time);
		SessionContext context = new(transport, TestSessions.Options("cisco_ios", _time), VendorDescriptors.CiscoIos(), new SecretSet(TestSessions.PASSWORD, TestSessions.SECRET), new PatternCache());
		List<ObservedWrite> writes = [];
		context.OriginProbe = (reported, text) => writes.Add(new ObservedWrite(reported, text));

		// Act
		await context.WriteRawAsync("show clock\n", origin, Ct);

		// Assert
		Assert.Equal([new ObservedWrite(origin, "show clock\n")], writes);
		Assert.Equal(["show clock\n"], transport.Writes);
	}

	#endregion
}
