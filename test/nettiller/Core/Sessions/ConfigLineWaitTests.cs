// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Core;

/// <summary>
/// Tests of the two waits of a configuration line: the one for its echo and the one for the reply that follows. Each is the configured wait of a line.
/// </summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class ConfigLineWaitTests
{
	private const string LINE = "hostname edge01";

	private const string PROMPT = "router(config)#";

	private const string WRITTEN = LINE + "\n";

	private const string ECHO = LINE + "\r\n";

	private static readonly TimeSpan _oneSecond = TimeSpan.FromSeconds(1);

	private readonly ManualTimeProvider _time = new();

	private static CancellationToken Ct => TestSessions.Token;

	/// <summary>
	/// Verifies that the reply has a wait of its own: an echo and a reply that each come late, but within the wait, succeed although together they take longer than one wait.
	/// </summary>
	/// <param name="perCallSeconds">The timeout of the call in seconds, or zero for the default of the connection, fifteen seconds.</param>
	/// <param name="lateness">How late the echo comes, and how long after it the reply, in seconds.</param>
	[Theory]
	[InlineData(0, 12)]
	[InlineData(40, 30)]
	public async Task SendConfigAsync_WithALateEchoAndALateReply_AwaitsEachWithinTheWaitOfALine(int perCallSeconds, int lateness)
	{
		// Arrange
		(DeviceSession session, ScriptedDeviceTransport transport) = await OpenAsync();
		await using DeviceSession scope = session;
		_ = transport.On(WRITTEN, [new ScriptChunk(ECHO, TimeSpan.FromSeconds(lateness)), new ScriptChunk(PROMPT, TimeSpan.FromSeconds(lateness * 2))]);
		TimeSpan before = _time.Elapsed;

		// Act
		ConfigResult result = await session.SendConfigAsync([LINE], Options(perCallSeconds), Ct);

		// Assert
		Assert.Contains(LINE, result.Output, StringComparison.Ordinal);
		Assert.InRange(_time.Elapsed - before, TimeSpan.FromSeconds(lateness * 2), TimeSpan.FromSeconds(lateness * 2) + _oneSecond);
	}

	/// <summary>
	/// Verifies that a missing echo ends the send after the wait of a line, with a message that names the settings of the echo check and does not quote the line.
	/// </summary>
	/// <param name="perCallSeconds">The timeout of the call in seconds, or zero for the default of the connection, fifteen seconds.</param>
	/// <param name="expectedSeconds">The wait that applies, in seconds.</param>
	[Theory]
	[InlineData(0, 15)]
	[InlineData(7, 7)]
	public async Task SendConfigAsync_WithoutAnEcho_FailsAfterTheWaitOfALine(int perCallSeconds, int expectedSeconds)
	{
		// Arrange
		(DeviceSession session, ScriptedDeviceTransport transport) = await OpenAsync();
		await using DeviceSession scope = session;
		_ = transport.On(WRITTEN, string.Empty);
		TimeSpan before = _time.Elapsed;

		// Act
		DeviceReadTimeoutException failure = await Assert.ThrowsAsync<DeviceReadTimeoutException>(() => session.SendConfigAsync([LINE], Options(perCallSeconds), Ct));

		// Assert
		Assert.Contains("VerifyCommandEcho", failure.Message, StringComparison.Ordinal);
		Assert.Contains("VerifyCommandEchoOverride", failure.Message, StringComparison.Ordinal);
		Assert.DoesNotContain("edge01", failure.Message, StringComparison.Ordinal);
		Assert.InRange(_time.Elapsed - before, TimeSpan.FromSeconds(expectedSeconds), TimeSpan.FromSeconds(expectedSeconds) + _oneSecond);
	}

	/// <summary>
	/// Verifies that a reply that never ends fails after the wait of a line, counted from the echo, with what did arrive as the partial output.
	/// </summary>
	/// <param name="perCallSeconds">The timeout of the call in seconds, or zero for the default of the connection, fifteen seconds.</param>
	/// <param name="expectedSeconds">The wait that applies, in seconds.</param>
	[Theory]
	[InlineData(0, 15)]
	[InlineData(7, 7)]
	public async Task SendConfigAsync_WithAnEchoAndNoEndOfTheReply_FailsAfterTheWaitOfALine(int perCallSeconds, int expectedSeconds)
	{
		// Arrange
		(DeviceSession session, ScriptedDeviceTransport transport) = await OpenAsync();
		await using DeviceSession scope = session;
		_ = transport.On(WRITTEN, ECHO + "working");
		TimeSpan before = _time.Elapsed;

		// Act
		DeviceReadTimeoutException failure = await Assert.ThrowsAsync<DeviceReadTimeoutException>(() => session.SendConfigAsync([LINE], Options(perCallSeconds), Ct));

		// Assert
		Assert.Contains("working", failure.PartialOutput, StringComparison.Ordinal);
		Assert.InRange(_time.Elapsed - before, TimeSpan.FromSeconds(expectedSeconds), TimeSpan.FromSeconds(expectedSeconds) + _oneSecond);
	}

	private static ConfigOptions Options(int perCallSeconds) => new() { ReadTimeout = perCallSeconds == 0 ? null : TimeSpan.FromSeconds(perCallSeconds) };

	private async Task<(DeviceSession Session, ScriptedDeviceTransport Transport)> OpenAsync()
	{
		ScriptedDeviceTransport transport = new CiscoIosScript("router", startPrivileged: true).Attach(_time);
		return (await TestSessions.OpenAsync("cisco_ios", transport, _time), transport);
	}
}
