// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Drivers.Cisco;

/// <summary>
/// Tests of how the NX-OS driver reads a line end that arrives in more than one piece, through the public entry points of the session.
/// </summary>
/// <remarks>
/// No vendor document describes the long line ends; a recording of a virtual NX-OS 7.3(0)D1(1) shows them. The table of sequences, which reads the line-feed normalization of the session, is in the test project of the core.
/// </remarks>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class CiscoNxosLineEndReadTests
{
	private readonly ManualTimeProvider _time = new();

	private static CancellationToken Ct => TestSessions.Token;

	/// <summary>Gets the rows of the split test: the pieces in which the device sends the text between the echo and the prompt, and the output the session returns.</summary>
	/// <returns>The pieces and the expected output.</returns>
	public static TheoryData<string[], string> SplitRows() => new()
	{
		{ ["l1\r\r\n\rl2"], "l1\nl2" },
		{ ["l1\r\r\n", "\rl2"], "l1\nl2" },
		{ ["l", "1", "\r", "\r", "\n", "\r", "l", "2"], "l1\nl2" },
		{ ["l1\r\n\rl2"], "l1\nl2" },
		{ ["l1\r\n", "\rl2"], "l1\nl2" },
		{ ["l1\r\n\r\nl2"], "l1\n\nl2" },
		{ ["l1\r\n\r", "\nl2"], "l1\n\nl2" },
	};

	/// <summary>
	/// Verifies that a line end which is cut between two or more pieces counts once: the output holds the same single line feed as when the text arrives in one piece.
	/// </summary>
	/// <param name="pieces">The pieces of the output, each sent a tenth of a second after the one before.</param>
	/// <param name="expected">The output the session returns.</param>
	[Theory]
	[MemberData(nameof(SplitRows))]
	public async Task SendCommandAsync_WhenALineEndArrivesInPieces_ReadsItAsOneLineEnd(string[] pieces, string expected)
	{
		// Arrange
		ArgumentNullException.ThrowIfNull(pieces);
		NxosScript device = new("switch", startPrivileged: true);
		ScriptedDeviceTransport transport = device.Attach(_time);
		await using DeviceSession session = await TestSessions.OpenAsync("cisco_nxos", transport, _time);
		List<ScriptChunk> chunks = [new ScriptChunk("show test\r\r\n\r")];
		for (int index = 0; index < pieces.Length; index++)
		{
			chunks.Add(new ScriptChunk(pieces[index], TimeSpan.FromMilliseconds(100 * (index + 1))));
		}

		chunks.Add(new ScriptChunk("\r\r\n\rswitch#", TimeSpan.FromMilliseconds(100 * (pieces.Length + 1))));
		transport.On("show test\n", chunks);

		// Act
		CommandResult result = await session.SendCommandAsync("show test", null, Ct);

		// Assert
		Assert.Equal(expected, result.Output);
	}

	/// <summary>
	/// Verifies that the carriage return a recorded switch can print behind a line end, also in front of its prompt, adds nothing to the output.
	/// </summary>
	[Fact]
	public async Task SendCommandAsync_WithACarriageReturnBehindTheLineEnds_ReadsTheSameOutput()
	{
		// Arrange
		NxosScript device = new("switch", startPrivileged: true);
		ScriptedDeviceTransport transport = device.Attach(_time);
		await using DeviceSession session = await TestSessions.OpenAsync("cisco_nxos", transport, _time);
		transport.On("show test\n", "show test\r\r\n\rl1\r\n\rl2\r\n\rswitch# ");

		// Act
		CommandResult result = await session.SendCommandAsync("show test", null, Ct);

		// Assert
		Assert.Equal("l1\nl2", result.Output);
	}
}
