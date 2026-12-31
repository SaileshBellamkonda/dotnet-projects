// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using GoldBull.NetTiller.TestKit.Fixtures;

namespace GoldBull.NetTiller.Protocol.Ssh;

public sealed partial class ChaosScenarioTests
{
	/// <summary>
	/// Verifies the output of a device that prints its last text and closes the channel while the reader thread of the client is still behind the stream. Documented ("Output sent before a close is still read"): the library raises the close event while the reader thread may
	/// still hold the last chunk it took or may not yet have taken it, and an inbox that was completed drops every later piece of text, so the close event only marks the transport closed and the reader completes the inbox after its last read. The instant is fixed: the
	/// decoder of the connection holds the reader inside its first decode (the prompt) until the close event of the stream has been handled by the transport, so the whole answer, several packets of it, sits in the stream when the close is seen. The text read is the prompt, the echo
	/// and every row of the answer, in order, and then the end.
	/// </summary>
	[Fact(Timeout = HANG_GUARD)]
	public async Task Output_SentBeforeTheClose_WhileTheReaderIsBehindTheStream_IsReadWholeAndInOrder()
	{
		CancellationToken cancellationToken = TestContext.Current.CancellationToken;

		// Arrange
		string dump = Rows(2_000);
		await using ScriptedSshServer server = await ScriptedSshServer.StartAsync(() => RawDevices.Create(line => ExitOrDump(line, dump)), new ScriptedServerOptions { CloseDelay = TimeSpan.Zero }, cancellationToken: cancellationToken);
		StallingEncoding encoding = new();
		try
		{
			await using SshShellTransport transport = await ScriptedConnections.ConnectAsync(server, cancellationToken, request: ScriptedConnections.Request(server, encoding: encoding));
			_ = transport.Connection.Shell!.Channel.Closed.ContinueWith(_ => encoding.Release(), CancellationToken.None, TaskContinuationOptions.ExecuteSynchronously, TaskScheduler.Default);
			Assert.True(encoding.WaitUntilStalled(TimeSpan.FromSeconds(20), cancellationToken), "The reader never took the prompt from the stream.");

			// Act
			await transport.WriteAsync(DUMP + "\n", cancellationToken);
			string received = await ScriptedConnections.ReadToEndAsync(transport, TimeSpan.FromSeconds(20), cancellationToken);

			// Assert
			Assert.Equal(RawDevices.PROMPT + DUMP + "\r\n" + dump, received);
			Assert.False(transport.IsAlive);
			Assert.False(await transport.WaitForDataAsync(TimeSpan.FromSeconds(10), cancellationToken));
		}
		finally
		{
			encoding.Release();
		}
	}

	/// <summary>
	/// Verifies a device that floods a session nobody reads. Documented ("Unread output is bounded"): the carrier reads continuously into a bounded inbox and never lets the receiving thread block; when a device floods a session nobody reads, the backlog and every later byte
	/// are dropped, the connection is torn down, and the next read fails with a DeviceOutputLimitExceededException that names the limit and none of the output (OutputLimitExceeded, not retriable, impact Unknown). The flood is about 840 KB of rows that repeat a marker, against a
	/// limit of 4,000 characters; the server then has no connection open and the reader thread ended.
	/// </summary>
	[Fact(Timeout = HANG_GUARD)]
	public async Task Output_NobodyReads_IsBoundedAtTheLimit_TheConnectionEnds_AndTheNextReadNamesOnlyTheLimit()
	{
		CancellationToken cancellationToken = TestContext.Current.CancellationToken;

		// Arrange
		const int limit = 4_000;
		string flood = Rows(20_000, " " + MARKER);
		await using ScriptedSshServer server = await ScriptedSshServer.StartAsync(() => RawDevices.Create(line => string.Equals(line, "flood", StringComparison.Ordinal) ? new RawDevices.Answer(flood) : null), cancellationToken: cancellationToken);
		await using SshShellTransport transport = await ScriptedConnections.ConnectAsync(server, cancellationToken, request: ScriptedConnections.Request(server, maxBufferedOutputLength: limit));
		_ = await SshHarness.ReadUntilAsync(transport, RawDevices.PROMPT, TimeSpan.FromSeconds(20), cancellationToken);

		// Act
		await transport.WriteAsync("flood\n", cancellationToken);
		bool ended = await StreamReading.PollAsync(() => !transport.IsAlive, TimeSpan.FromSeconds(20), cancellationToken);
		DeviceOutputLimitExceededException exceeded = Assert.Throws<DeviceOutputLimitExceededException>(transport.ReadAvailable);
		bool idle = await server.WaitUntilIdleAsync(_idleBound, cancellationToken);

		// Assert
		Assert.True(ended, "The connection was not torn down after the flood.");
		Assert.Equal((NetTillerFailureKind.OutputLimitExceeded, false, DeviceStateImpact.Unknown, limit), (exceeded.FailureKind, exceeded.IsRetriable, exceeded.DeviceStateImpact, exceeded.Limit));
		Assert.DoesNotContain(MARKER, exceeded.ToString(), StringComparison.Ordinal);
		Assert.True(await SshHarness.EndsWithinAsync(transport.ReaderTask, TimeSpan.FromSeconds(10), cancellationToken), "The reader did not end after the flood.");
		Assert.True(idle, "The connection of the server was still open after the flood.");
	}
}
