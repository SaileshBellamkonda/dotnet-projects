// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Core;

/// <summary>
/// Tests of the way a Cisco IOS session reads the prompt when it arrives late, twice, or after a stale one: the shapes the mode check must get right.
/// </summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class CiscoIosPromptShapeTests
{
	private readonly ManualTimeProvider _time = new();

	private static CancellationToken Ct => TestSessions.Token;

	/// <summary>
	/// Verifies that a configuration prompt that is still buffered from an earlier command cannot answer the mode check. The buffer is cleared before the Enter key is written, so the router
	/// that answers the Enter key later than the settle time (400 ms against 200 ms) is read at its own prompt. Fails on a probe that does not clear the buffer first.
	/// </summary>
	[Fact]
	public async Task IsInConfigModeAsync_WhenAStaleConfigurationPromptIsBuffered_AnswersFromTheNewPrompt()
	{
		// Arrange
		CiscoIosScript device = new("router", startPrivileged: true);
		ScriptedDeviceTransport transport = device.Attach(_time);
		await using DeviceSession session = await TestSessions.OpenAsync("cisco_ios", transport, _time);
		transport.Emit("\r\nrouter(config)#");
		transport.On("\n", [new ScriptChunk("\r\nrouter#", TimeSpan.FromMilliseconds(400))]);

		// Act
		bool inConfig = await session.IsInConfigModeAsync(Ct);

		// Assert
		Assert.False(inConfig);
	}

	/// <summary>
	/// Verifies that a prompt repainted a moment after the answer is part of it. The privileged prompt, repainted 150 ms behind a stale configuration prompt, is the last one and wins.
	/// Fails on a read that ends at the first prompt.
	/// </summary>
	[Fact]
	public async Task IsInConfigModeAsync_WhenTheLastPromptArrivesAfterAShortGap_UsesTheLastOne()
	{
		// Arrange
		CiscoIosScript device = new("router", startPrivileged: true);
		ScriptedDeviceTransport transport = device.Attach(_time);
		await using DeviceSession session = await TestSessions.OpenAsync("cisco_ios", transport, _time);
		transport.On("\n", [new ScriptChunk("\r\nrouter(config)#"), new ScriptChunk("\r\nrouter#", TimeSpan.FromMilliseconds(150))]);

		// Act
		bool inConfig = await session.IsInConfigModeAsync(Ct);

		// Assert
		Assert.False(inConfig);
	}
}
