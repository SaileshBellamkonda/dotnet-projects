// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Core;

/// <summary>
/// Tests of the login of FRR: the setup waits for the first <c>#</c>, however the login noise before it arrives, because the banner holds a <c>&gt;</c>.
/// </summary>
/// <remarks>
/// The device is the FRR script, whose transport is replaced by one that delivers the login text in two parts, split right after the <c>&gt;</c> of the banner and a pause longer than the settle
/// time apart. The device is not up before the second part has arrived: a key press before it is lost. Session preparation nudges the device with one Enter at once, which is lost too; it writes
/// nothing else before the first <c>#</c>.
/// </remarks>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class FrrLoginNoiseTests
{
	private static readonly TimeSpan _pause = TimeSpan.FromMilliseconds(600);

	private readonly ManualTimeProvider _time = new();

	private static CancellationToken Ct => TestSessions.Token;

	/// <summary>
	/// Verifies that a login whose banner stops after its <c>&gt;</c> for longer than the settle time is not taken for a prompt: nothing but the first Enter is written before the first <c>#</c>, the base prompt is the
	/// host name that follows the rest of the login noise, and the first command gets its own reply.
	/// </summary>
	[Fact]
	[SuppressMessage("Reliability", "CA2000:Dispose objects before losing scope", Justification = "The session takes ownership of the transport and disposes it.")]
	public async Task OpenAsync_WhenTheBannerStopsAfterItsAngleBracket_WaitsForTheFirstHash()
	{
		// Arrange
		FrrScript device = new("n1");
		device.ShowOutputs["show test"] = ["line one"];
		await using ScriptedDeviceTransport playing = device.Attach(_time);
		Func<string, IReadOnlyList<ScriptChunk>?>? inner = playing.Responder;
		DateTimeOffset up = _time.GetUtcNow() + _pause;
		List<string> lost = [];
		ScriptedDeviceTransport transport = new(_time, "n1# ")
		{
			Responder = data =>
			{
				if (_time.GetUtcNow() < up)
				{
					lost.Add(data);
					return [];
				}

				return inner?.Invoke(data);
			},
		};
		int cut = FrrScript.BANNER.IndexOf("<node>", StringComparison.Ordinal) + "<node>".Length;
		transport.Emit(FrrScript.BANNER[..cut]);
		transport.EmitAfter(_pause, FrrScript.BANNER[cut..] + device.Prompt);

		// Act
		await using DeviceSession session = await TestSessions.OpenAsync("frr", transport, _time);
		CommandResult result = await session.SendCommandAsync("show test", null, Ct);

		// Assert
		Assert.Equal(["\n"], lost);
		Assert.Equal("n1", session.BasePrompt);
		Assert.Equal("line one", result.Output.ReplaceLineEndings("\n").Trim());
		Assert.Equal("n1#", result.Prompt);
	}
}
