// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Integration.NetTiller.Standalone;

/// <summary>
/// T1: a device that floods the session with more output than <see cref="NetTillerOptions.MaxBufferedOutputLength"/> allows, over real SSH. The limit is enforced at two points, the
/// transport (text that arrived and is not yet read) and the read loops of the session (text collected for one command); these tests prove that a flood ends the call with a
/// <see cref="DeviceOutputLimitExceededException"/> that names the limit and never the output, that the connection is closed and the device slot released, and that a limit that is
/// lower than the one of a command is still enforced by the transport (the wiring of the option into the SSH transport, which the transcript tests cannot reach because they have no
/// SSH transport).
/// </summary>
/// <remarks>
/// The scripted server writes an answer as one block, the SSH library cuts it into packets far longer than every limit used here, and the transport queues the text of one packet in one piece, so the
/// transport overflows on the first packet of the flood whether or not the reader keeps up. That is why the tests need no pause to leave the output unread.
/// </remarks>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class ScriptedOutputLimitTests
{
	private const string DEVICE_TYPE = "linux";

	private const string FLOOD_COMMAND = "flood";

	// A word that appears nowhere but in the flood, so that any copy of the output in a message shows.
	private const string MARKER = "FLOOD-MARKER-7f3a91";

	private const int FLOOD_LINES = 400;

	private const int TIMEOUT_MILLISECONDS = 120_000;

	private static readonly string[] _flood =
	[
		.. Enumerable.Range(0, FLOOD_LINES).Select(static _ => MARKER + " " + new string('x', 60)),
	];

	private static Task<ScriptedRig> StartRigAsync(int limit, CancellationToken cancellationToken = default) => ScriptedRig.StartAsync(
		DEVICE_TYPE,
		configure: options => options.MaxBufferedOutputLength = limit,
		withSecret: false,
		customizeDevice: device => device.Outputs[FLOOD_COMMAND] = _flood,
		cancellationToken: cancellationToken);

	private static void AssertNamesTheLimitOnly(DeviceOutputLimitExceededException failure, int limit)
	{
		Assert.Equal(limit, failure.Limit);
		Assert.DoesNotContain(MARKER, failure.Message, StringComparison.Ordinal);
		Assert.DoesNotContain(MARKER, failure.ToString(), StringComparison.Ordinal);
	}

	#region The command path

	/// <summary>
	/// Verifies that a command whose output is far above the limit fails with a <see cref="DeviceOutputLimitExceededException"/> that carries the limit and none of the output, promptly, and
	/// that the connection is closed and the per-device slot released: the next command on the same device runs. A normal command passes at the same limit first, so a limit that is too
	/// small for the login itself fails loudly here instead of looking like the behaviour under test. Either enforcement point may end the call; the test asserts the limit, not the point.
	/// </summary>
	/// <param name="limit">The value of <c>MaxBufferedOutputLength</c>.</param>
	[Theory(Timeout = TIMEOUT_MILLISECONDS)]
	[InlineData(2_048)]
	[InlineData(8_192)]
	public async Task SendCommandAsync_WhenTheOutputExceedsTheLimit_FailsWithTheLimitAndReleasesTheDeviceSlot(int limit)
	{
		// Arrange
		await using ScriptedRig rig = await StartRigAsync(limit, TestContext.Current.CancellationToken);
		using CancellationTokenSource bound = TestTime.Bound(TestContext.Current.CancellationToken);
		CommandResult normal = await rig.Client.SendCommandAsync(rig.Target, rig.Scenario.ShowCommand, cancellationToken: bound.Token);
		Stopwatch stopwatch = Stopwatch.StartNew();

		// Act
		DeviceOutputLimitExceededException failure = await Assert.ThrowsAsync<DeviceOutputLimitExceededException>(() => rig.Client.SendCommandAsync(rig.Target, FLOOD_COMMAND, cancellationToken: bound.Token));
		TimeSpan failedAfter = stopwatch.Elapsed;
		bool idle = await rig.Server.WaitUntilIdleAsync(TestTime.Soon, bound.Token);
		CommandResult next = await rig.Client.SendCommandAsync(rig.Target, rig.Scenario.ShowCommand, cancellationToken: bound.Token);

		// Assert
		Assert.Contains(rig.Scenario.ShowExpected, normal.Output, StringComparison.Ordinal);
		AssertNamesTheLimitOnly(failure, limit);
		Assert.True(failedAfter < TestTime.Soon, $"The flood ended the call after {failedAfter}.");
		Assert.True(idle, $"{rig.Server.ActiveSessions} server connections were still open after the flood.");
		Assert.Contains(rig.Scenario.ShowExpected, next.Output, StringComparison.Ordinal);
		Assert.Equal(3, rig.Server.AcceptedSessions);
	}

	/// <summary>
	/// Verifies that the transport enforces the limit of the connection even when a command carries a limit of its own that the flood does not exceed: the option says that text which
	/// piles up in the transport beyond <c>NetTillerOptions.MaxBufferedOutputLength</c> fails whatever the command allows. The command limit (1 000 000) is far above the flood (about
	/// 30 KB), so only the transport, with the limit of the connection (1 000), can end the call; a transport that lost the wiring of the option would let the command succeed.
	/// </summary>
	[Fact(Timeout = TIMEOUT_MILLISECONDS)]
	public async Task SendCommandAsync_WhenTheFloodIsWithinTheLimitOfTheCommandButNotOfTheConnection_TheTransportStillEnforcesTheConnectionLimit()
	{
		// Arrange
		const int CONNECTION_LIMIT = 1_000;
		await using ScriptedRig rig = await StartRigAsync(CONNECTION_LIMIT, TestContext.Current.CancellationToken);
		using CancellationTokenSource bound = TestTime.Bound(TestContext.Current.CancellationToken);
		CommandResult normal = await rig.Client.SendCommandAsync(rig.Target, rig.Scenario.ShowCommand, cancellationToken: bound.Token);

		// Act
		DeviceOutputLimitExceededException failure = await Assert.ThrowsAsync<DeviceOutputLimitExceededException>(() => rig.Client.SendCommandAsync(
			rig.Target,
			FLOOD_COMMAND,
			new CommandOptions { MaxBufferedOutputLength = 1_000_000 },
			bound.Token));
		bool idle = await rig.Server.WaitUntilIdleAsync(TestTime.Soon, bound.Token);

		// Assert
		Assert.Contains(rig.Scenario.ShowExpected, normal.Output, StringComparison.Ordinal);
		AssertNamesTheLimitOnly(failure, CONNECTION_LIMIT);
		Assert.Contains("session can buffer", failure.Message, StringComparison.Ordinal);
		Assert.True(idle, $"{rig.Server.ActiveSessions} server connections were still open after the flood.");
	}

	/// <summary>
	/// Verifies the other enforcement point over real SSH: a limit that only the command carries (2 000; the limit of the connection is the default 16 Mi characters) is enforced by the
	/// read loop of the session, which fails with the limit of the command and its own message, closes the connection and releases the slot. Together with the test above this shows
	/// that each of the two limits is wired to its own point: neither test passes when the option or the command limit is ignored.
	/// </summary>
	[Fact(Timeout = TIMEOUT_MILLISECONDS)]
	public async Task SendCommandAsync_WhenTheFloodExceedsTheLimitOfTheCommandButNotOfTheConnection_TheReadLoopEnforcesTheCommandLimit()
	{
		// Arrange
		const int COMMAND_LIMIT = 2_000;
		await using ScriptedRig rig = await StartRigAsync(16 * 1024 * 1024, TestContext.Current.CancellationToken);
		using CancellationTokenSource bound = TestTime.Bound(TestContext.Current.CancellationToken);

		// Act
		DeviceOutputLimitExceededException failure = await Assert.ThrowsAsync<DeviceOutputLimitExceededException>(() => rig.Client.SendCommandAsync(
			rig.Target,
			FLOOD_COMMAND,
			new CommandOptions { MaxBufferedOutputLength = COMMAND_LIMIT },
			bound.Token));
		bool idle = await rig.Server.WaitUntilIdleAsync(TestTime.Soon, bound.Token);
		CommandResult next = await rig.Client.SendCommandAsync(rig.Target, rig.Scenario.ShowCommand, cancellationToken: bound.Token);

		// Assert
		AssertNamesTheLimitOnly(failure, COMMAND_LIMIT);
		Assert.Contains("before the end of the read was detected", failure.Message, StringComparison.Ordinal);
		Assert.True(idle, $"{rig.Server.ActiveSessions} server connections were still open after the flood.");
		Assert.Contains(rig.Scenario.ShowExpected, next.Output, StringComparison.Ordinal);
	}

	#endregion

	#region The transport path

	/// <summary>
	/// Verifies the limit at the transport alone: a multi-step operation writes the command and only reads the channel (no command read loop runs), and the read that first sees the
	/// flood fails with the message of the transport, which names the limit and never the output. The read is polled until the flood has arrived, bounded by <c>TestTime.Soon</c>.
	/// </summary>
	/// <param name="limit">The value of <c>MaxBufferedOutputLength</c>.</param>
	[Theory(Timeout = TIMEOUT_MILLISECONDS)]
	[InlineData(2_048)]
	[InlineData(8_192)]
	public async Task ExecuteAsync_WhenTheDeviceFloodsTheChannel_TheTransportFailsTheReadWithTheLimit(int limit)
	{
		// Arrange
		await using ScriptedRig rig = await StartRigAsync(limit, TestContext.Current.CancellationToken);
		using CancellationTokenSource bound = TestTime.Bound(TestContext.Current.CancellationToken, TestTime.Soon);

		// Act
		DeviceOutputLimitExceededException failure = await Assert.ThrowsAsync<DeviceOutputLimitExceededException>(() => rig.Client.ExecuteAsync<string>(
			rig.Target,
			async (session, token) =>
			{
				await session.WriteAsync(session.AsTypedLine(FLOOD_COMMAND), token);
				while (true)
				{
					// The echo of the command may be read first; the flood is what ends the loop.
					if ((await session.ReadAsync(token)).Length == 0)
					{
						await Task.Delay(TimeSpan.FromMilliseconds(25), token);
					}
				}
			},
			bound.Token));
		bool idle = await rig.Server.WaitUntilIdleAsync(TestTime.Soon, TestContext.Current.CancellationToken);

		// Assert
		AssertNamesTheLimitOnly(failure, limit);
		Assert.Contains("session can buffer", failure.Message, StringComparison.Ordinal);
		Assert.True(idle, $"{rig.Server.ActiveSessions} server connections were still open after the flood.");
	}

	#endregion
}
