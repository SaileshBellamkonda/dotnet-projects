// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Core;

/// <summary>
/// Tests of the settle after the session setup on SR Linux and FRR: the setup writes nothing more while the device is still drawing the prompt that follows its last setup command, so a key press is
/// never lost to a device that is busy and the first command of the caller gets only its own reply.
/// </summary>
/// <remarks>
/// The device is the SR Linux or FRR script. Its reply to the last setup command is a complete prompt, as the platform draws it, followed after a gap shorter than the settle time by a second drawing of
/// the prompt; the device loses every key press that arrives while it draws (a window that begins with the setup command and ends after the second drawing).
/// </remarks>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class SetupSettleTests
{
	private static readonly TimeSpan _lateGap = TimeSpan.FromMilliseconds(120);

	private static readonly TimeSpan _busy = TimeSpan.FromMilliseconds(160);

	private readonly ManualTimeProvider _time = new();

	private static CancellationToken Ct => TestSessions.Token;

	/// <summary>Makes the device draw the prompt twice after the last setup command and lose the key presses of the drawing; returns how many were lost.</summary>
	private Func<int> DrawTwice(ScriptedDeviceTransport transport, string lastSetupCommand, string prompt)
	{
		Func<string, IReadOnlyList<ScriptChunk>?>? inner = transport.Responder;
		DateTimeOffset busyUntil = DateTimeOffset.MinValue;
		int lost = 0;
		transport.Responder = data =>
		{
			if (data == lastSetupCommand + "\n")
			{
				busyUntil = _time.GetUtcNow() + _busy;
				return [.. inner?.Invoke(data) ?? [], new ScriptChunk(prompt, _lateGap)];
			}

			if (_time.GetUtcNow() < busyUntil)
			{
				lost++;
				return [];
			}

			return inner?.Invoke(data);
		};
		return () => lost;
	}

	/// <summary>
	/// Verifies on SR Linux that nothing is written while the device draws the whole prompt (the context line and the prompt line) a second time after the last setup command, and that the first command of
	/// the caller gets only its own reply.
	/// </summary>
	[Fact]
	public async Task OpenAsync_OnNokiaSrlWithASecondPromptDrawing_WritesNothingWhileTheDeviceDraws()
	{
		// Arrange
		NokiaSrlScript device = new();
		device.ShowOutputs["show test"] = ["line one", "line two"];
		ScriptedDeviceTransport transport = device.Attach(_time);
		Func<int> lost = DrawTwice(transport, "environment cli-engine type basic", "\r\n--{ + running }--[  ]--\r\nA:admin@n1# ");

		// Act
		await using DeviceSession session = await TestSessions.OpenAsync("nokia_srl", transport, _time);
		CommandResult result = await session.SendCommandAsync("show test", null, Ct);

		// Assert
		Assert.Equal(0, lost());
		Assert.Equal("line one\nline two", result.Output.ReplaceLineEndings("\n").Trim());
		Assert.Equal("A:admin@n1#", result.Prompt);
	}

	/// <summary>
	/// Verifies on FRR that nothing is written while the device draws the prompt a second time after the paging command, and that the first command of the caller gets only its own reply.
	/// </summary>
	[Fact]
	public async Task OpenAsync_OnFrrWithASecondPromptDrawing_WritesNothingWhileTheDeviceDraws()
	{
		// Arrange
		FrrScript device = new("n1");
		device.ShowOutputs["show test"] = ["line one", "line two"];
		ScriptedDeviceTransport transport = device.Attach(_time);
		Func<int> lost = DrawTwice(transport, "terminal length 0", "n1# ");

		// Act
		await using DeviceSession session = await TestSessions.OpenAsync("frr", transport, _time);
		CommandResult result = await session.SendCommandAsync("show test", null, Ct);

		// Assert
		Assert.Equal(0, lost());
		Assert.Equal("line one\nline two", result.Output.ReplaceLineEndings("\n").Trim());
		Assert.Equal("n1#", result.Prompt);
	}
}
