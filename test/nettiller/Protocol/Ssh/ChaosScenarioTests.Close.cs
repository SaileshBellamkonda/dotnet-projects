// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using GoldBull.NetTiller.TestKit.Fixtures;

namespace GoldBull.NetTiller.Protocol.Ssh;

public sealed partial class ChaosScenarioTests
{
	/// <summary>
	/// Verifies the close of the client against a server that closes the channel at the same time. Documented ("The close is bounded"): the close runs apart from the caller, and a close that does not end in time is abandoned, counted, and reported. The device answers <c>exit</c> with a farewell and closes the channel as soon as it can
	/// (after no delay, and after a few milliseconds), the client disposes the transport a few microseconds after it wrote the line, each connection at another distance from the close of the server (0 to 2.4 ms in steps of 0.1 ms). Every close ends within its bound, none is abandoned, the reader
	/// and the teardown of each connection end, and the server has no connection open. The 300-cycle loop of the teardown tests is the guard that has the volume, this scenario is the same race against
	/// the scripted server.
	/// </summary>
	/// <param name="closeDelayMilliseconds">How long the server waits between the farewell and the close of the channel.</param>
	[Theory(Timeout = HANG_GUARD)]
	[InlineData(0)]
	[InlineData(5)]
	public async Task Close_RacingTheCloseOfTheServer_AtEveryDistanceInTheWindow_EndsEveryConnectionWithNoAbandonedCloseAndNothingLeftRunning(int closeDelayMilliseconds)
	{
		CancellationToken cancellationToken = TestContext.Current.CancellationToken;

		// Arrange
		const int cycles = 25;
		await using ScriptedSshServer server = await ScriptedSshServer.StartAsync(static () => RawDevices.Create(static line => ExitOrDump(line, string.Empty)), new ScriptedServerOptions { CloseDelay = TimeSpan.FromMilliseconds(closeDelayMilliseconds) }, cancellationToken: cancellationToken);
		int abandoned = 0;
		int readersLeft = 0;
		int closersLeft = 0;
		SshTransportFactory factory = SshHarness.Factory(ScriptedConnections.Pinned(server));

		// Act
		for (int cycle = 0; cycle < cycles; cycle++)
		{
			SshShellTransport transport = (SshShellTransport)await factory.CreateAsync(ScriptedConnections.Request(server, onAbandoned: _ => Interlocked.Increment(ref abandoned), closeTimeout: TimeSpan.FromSeconds(10)), cancellationToken);
			try
			{
				_ = await SshHarness.ReadUntilAsync(transport, RawDevices.PROMPT, TimeSpan.FromSeconds(20), cancellationToken);
				await transport.WriteAsync(EXIT + "\n", cancellationToken);
				SpinFor(cycle * 100);

				await transport.DisposeAsync().AsTask().WaitAsync(_boundForAClose, cancellationToken);
			}
			finally
			{
				// A step above that failed leaves a live connection and its reader: the abort never blocks and does nothing after a close that ended.
				transport.Abort();
			}

			readersLeft += await SshHarness.EndsWithinAsync(transport.ReaderTask, TimeSpan.FromSeconds(10), cancellationToken) ? 0 : 1;
			closersLeft += transport.Connection.CloseTask is { } closer && !await SshHarness.EndsWithinAsync(closer, TimeSpan.FromSeconds(10), cancellationToken) ? 1 : 0;
		}

		bool idle = await server.WaitUntilIdleAsync(_idleBound, cancellationToken);
		// Assert
		Assert.Equal(0, Volatile.Read(ref abandoned));
		Assert.Equal((0, 0), (readersLeft, closersLeft));
		Assert.Equal(cycles, server.AcceptedSessions);
		Assert.True(idle, "A connection of the server was still open after every close had ended.");
	}

	/// <summary>
	/// Verifies the close of the client against a server that answers nothing: the device swallows every line, the logout included, so it never closes its channel and never answers the close of the client. Documented ("The close is bounded"): the close
	/// does not wait for the server and is bounded by <c>SessionCloseTimeout</c>. The close ends, none is abandoned, the connection of the server ends, and the reader and the teardown end.
	/// </summary>
	[Fact(Timeout = HANG_GUARD)]
	public async Task Close_OfAConnectionWhoseServerAnswersNothing_EndsWithNoAbandonedCloseAndNothingLeftRunning()
	{
		CancellationToken cancellationToken = TestContext.Current.CancellationToken;

		// Arrange
		int abandoned = 0;
		await using ScriptedSshServer server = await ScriptedSshServer.StartAsync(static () => RawDevices.Create(static _ => null), new ScriptedServerOptions { Stall = static _ => true, EchoStalledLines = false }, cancellationToken: cancellationToken);
		SshShellTransport transport = await ScriptedConnections.ConnectAsync(server, cancellationToken, request: ScriptedConnections.Request(server, onAbandoned: _ => Interlocked.Increment(ref abandoned), closeTimeout: TimeSpan.FromSeconds(10)));
		bool readerEnded;
		bool closerEnded;
		try
		{
			_ = await SshHarness.ReadUntilAsync(transport, RawDevices.PROMPT, TimeSpan.FromSeconds(20), cancellationToken);
			await transport.WriteAsync(EXIT + "\n", cancellationToken);
			Assert.True(await StreamReading.PollAsync(() => server.StalledLines.Count == 1, TimeSpan.FromSeconds(10), cancellationToken), "The server never received the logout.");

			// Act
			await transport.DisposeAsync().AsTask().WaitAsync(_boundForAClose, cancellationToken);
			readerEnded = await SshHarness.EndsWithinAsync(transport.ReaderTask, TimeSpan.FromSeconds(10), cancellationToken);
			closerEnded = transport.Connection.CloseTask is not { } closer || await SshHarness.EndsWithinAsync(closer, TimeSpan.FromSeconds(10), cancellationToken);
		}
		finally
		{
			// A step above that failed leaves a live connection and its reader: the abort never blocks and does nothing after a close that ended.
			transport.Abort();
		}

		bool idle = await server.WaitUntilIdleAsync(_idleBound, cancellationToken);

		// Assert
		Assert.Equal([EXIT], server.StalledLines);
		Assert.Equal(0, Volatile.Read(ref abandoned));
		Assert.True(readerEnded, "The reader did not end.");
		Assert.True(closerEnded, "The teardown did not end.");
		Assert.True(idle, "The connection of the server was still open after the close ended.");
	}
}
