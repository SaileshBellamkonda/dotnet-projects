// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using GoldBull.NetTiller.TestKit.Fixtures;

namespace GoldBull.NetTiller.Protocol.Ssh;

public sealed partial class ChaosScenarioTests
{
	/// <summary>
	/// Verifies the close of the client against a server that closes the channel at the same time. Documented ("The client is closed first, and the close is bounded"): the library takes two locks in opposite orders when a shell stream is disposed and when the server closes the
	/// channel at the same moment, so a teardown disposes the SSH client first; the close runs on a thread of its own and a close that does not end in time is abandoned, counted, and reported. The device answers <c>exit</c> with a farewell and closes the channel as soon as it can
	/// (after no delay, and after a few milliseconds), the client disposes the transport a few microseconds after it wrote the line, each connection at another distance from the close of the server (0 to 2.4 ms in steps of 0.1 ms). Every close ends within its bound, none is abandoned, the reader thread
	/// and the closer thread of each connection end, no thread of the carrier is left in the process, and the server has no connection open. The probability of the deadlock this guards against is about one close in a thousand when the stream is disposed first: the 300-cycle loop of
	/// the teardown tests is the guard that has the volume, this scenario is the same race against the scripted server.
	/// </summary>
	/// <param name="closeDelayMilliseconds">How long the server waits between the farewell and the close of the channel.</param>
	[Theory(Timeout = HANG_GUARD)]
	[InlineData(0)]
	[InlineData(5)]
	public async Task Close_RacingTheCloseOfTheServer_AtEveryDistanceInTheWindow_EndsEveryConnectionWithNoAbandonedCloseAndNoThreadLeft(int closeDelayMilliseconds)
	{
		CancellationToken cancellationToken = TestContext.Current.CancellationToken;

		// Arrange
		const int cycles = 25;
		using ScriptedSshServer server = new(static () => RawDevices.Create(static line => ExitOrDump(line, string.Empty)), new ScriptedServerOptions { CloseDelay = TimeSpan.FromMilliseconds(closeDelayMilliseconds) });
		int threadsBefore = ThreadCensus.IsSupported ? ThreadCensus.CountNamed(THREAD_PREFIX) : 0;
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
				// A step above that failed leaves a live connection and its reader thread: the abort never blocks and does nothing after a close that ended.
				transport.Abort();
			}

			readersLeft += transport.ReaderThread.Join(TimeSpan.FromSeconds(10)) ? 0 : 1;
			closersLeft += transport.Connection.CloseThread is { } closer && !closer.Join(TimeSpan.FromSeconds(10)) ? 1 : 0;
		}

		bool idle = await server.WaitUntilIdleAsync(_idleBound, cancellationToken);
		int threadsLeft = 0;
		if (ThreadCensus.IsSupported)
		{
			_ = await StreamReading.PollAsync(() => ThreadCensus.CountNamed(THREAD_PREFIX) <= threadsBefore, TimeSpan.FromSeconds(10), cancellationToken);
			threadsLeft = Math.Max(0, ThreadCensus.CountNamed(THREAD_PREFIX) - threadsBefore);
		}

		// Assert
		Assert.Equal(0, Volatile.Read(ref abandoned));
		Assert.Equal((0, 0, 0), (readersLeft, closersLeft, threadsLeft));
		Assert.Equal(cycles, server.AcceptedSessions);
		Assert.True(idle, "A connection of the server was still open after every close had ended.");
	}

	/// <summary>
	/// Verifies the close of the client against a server that answers nothing: the device swallows every line, the logout included, so it never closes its channel and never answers the close of the client. Documented ("The client is closed first, and the close is bounded"): the
	/// client is disposed first and does not wait for the server, because disposing the client can block without limit and the close is bounded by <c>SessionCloseTimeout</c>. The close ends, none is abandoned, the connection of the server ends, and the reader and the closer thread
	/// end.
	/// </summary>
	[Fact(Timeout = HANG_GUARD)]
	public async Task Close_OfAConnectionWhoseServerAnswersNothing_EndsWithNoAbandonedCloseAndNoThreadLeft()
	{
		CancellationToken cancellationToken = TestContext.Current.CancellationToken;

		// Arrange
		int abandoned = 0;
		using ScriptedSshServer server = new(static () => RawDevices.Create(static _ => null), new ScriptedServerOptions { Stall = static _ => true, EchoStalledLines = false });
		int threadsBefore = ThreadCensus.IsSupported ? ThreadCensus.CountNamed(THREAD_PREFIX) : 0;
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
			readerEnded = transport.ReaderThread.Join(TimeSpan.FromSeconds(10));
			closerEnded = transport.Connection.CloseThread is not { } closer || closer.Join(TimeSpan.FromSeconds(10));
		}
		finally
		{
			// A step above that failed leaves a live connection and its reader thread: the abort never blocks and does nothing after a close that ended.
			transport.Abort();
		}

		bool idle = await server.WaitUntilIdleAsync(_idleBound, cancellationToken);

		// Assert
		Assert.Equal([EXIT], server.StalledLines);
		Assert.Equal(0, Volatile.Read(ref abandoned));
		Assert.True(readerEnded, "The reader thread did not end.");
		Assert.True(closerEnded, "The closer thread did not end.");
		Assert.True(idle, "The connection of the server was still open after the close ended.");
		if (ThreadCensus.IsSupported)
		{
			Assert.True(await StreamReading.PollAsync(() => ThreadCensus.CountNamed(THREAD_PREFIX) <= threadsBefore, TimeSpan.FromSeconds(10), cancellationToken), "A thread of the carrier was left after the close.");
		}
	}
}
