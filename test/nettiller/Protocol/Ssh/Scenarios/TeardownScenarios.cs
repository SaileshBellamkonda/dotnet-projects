// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using Renci.SshNet;

namespace GoldBull.NetTiller.Protocol.Ssh;

/// <summary>
/// What a measured run of the client-first close left: how long each close took, and whether any close was abandoned or any thread left behind.
/// </summary>
/// <param name="Cycles">The number of connect-and-close cycles that were started.</param>
/// <param name="Completed">The number of closes that finished within the bound.</param>
/// <param name="DurationsMilliseconds">The time each completed close took, in cycle order.</param>
/// <param name="AbandonedCloses">The number of closes the transport reported as abandoned.</param>
/// <param name="ReadersStillAlive">The number of reader threads that were alive two seconds after their close.</param>
/// <param name="ClosersStillAlive">The number of teardown threads that were alive two seconds after their close.</param>
/// <param name="LeakedThreads">The number of threads named after this library that were alive at the end and not at the start; <see langword="null"/> where threads cannot be listed by name.</param>
internal sealed record CloseLoopResult(int Cycles, int Completed, IReadOnlyList<double> DurationsMilliseconds, int AbandonedCloses, int ReadersStillAlive, int ClosersStillAlive, int? LeakedThreads)
{
	/// <summary>Gets a percentile of the close durations.</summary>
	/// <param name="percentile">The percentile, from 0 to 100.</param>
	/// <returns>The duration in milliseconds, or zero when no close completed.</returns>
	internal double Percentile(double percentile)
	{
		if (DurationsMilliseconds.Count == 0)
		{
			return 0;
		}

		double[] sorted = [.. DurationsMilliseconds.Order()];
		int index = (int)Math.Ceiling(percentile / 100.0 * sorted.Length) - 1;
		return sorted[Math.Clamp(index, 0, sorted.Length - 1)];
	}

	/// <inheritdoc/>
	public override string ToString() =>
		string.Create(
			CultureInfo.InvariantCulture,
			$"cycles={Cycles} completed={Completed} p50={Percentile(50):0.0}ms p99={Percentile(99):0.0}ms max={Percentile(100):0.0}ms abandoned={AbandonedCloses} readersAlive={ReadersStillAlive} closersAlive={ClosersStillAlive} leakedThreads={LeakedThreads?.ToString(CultureInfo.InvariantCulture) ?? "n/a"}");
}

/// <summary>
/// Teardown: the client-first close never deadlocks against a device that closes at the same instant, an abort can come from any thread, a dropped connection wakes the reader, and no
/// thread is left behind.
/// </summary>
internal static class TeardownScenarios
{
	private const string THREAD_PREFIX = "nt-ssh-";

	/// <summary>
	/// Connects and closes many times with the client's dispose racing the device's own close. The device closes at the instant it receives the exit line, and the client disposes after a
	/// pause of 0 to <paramref name="maxJitterMicroseconds"/> microseconds, so the two closes cross at every phase of the race.
	/// </summary>
	[SuppressMessage("Security", "CA5394:Do not use insecure randomness", Justification = "The pause only spreads the moment of the client close over the race window; it is seeded so a run can be repeated, and nothing depends on it being unpredictable.")]
	internal static async Task<CloseLoopResult> CloseLoopAsync(CarrierServer server, int cycles, TimeSpan closeBound, int maxJitterMicroseconds, CancellationToken cancellationToken)
	{
		int threadsBefore = ThreadCensus.IsSupported ? ThreadCensus.CountNamed(THREAD_PREFIX) : 0;
		int abandoned = 0;
		int completed = 0;
		int readersAlive = 0;
		int closersAlive = 0;
		List<double> durations = new(cycles);
		Random jitter = new(20261016);
		SshTransportFactory factory = SshHarness.Factory(SshHarness.Pinned(server));

		for (int cycle = 0; cycle < cycles; cycle++)
		{
			IDeviceTransport created = await factory.CreateAsync(SshHarness.Request(server, onAbandoned: _ => Interlocked.Increment(ref abandoned)), cancellationToken);
			SshShellTransport transport = (SshShellTransport)created;
			_ = await SshHarness.ReadUntilAsync(transport, "lab$ ", TimeSpan.FromSeconds(20), cancellationToken);
			await transport.WriteAsync("exit\n", cancellationToken);
			SpinFor(jitter.Next(0, maxJitterMicroseconds + 1));

			Stopwatch watch = Stopwatch.StartNew();
			Task close = transport.DisposeAsync().AsTask();
			if (await Task.WhenAny(close, Task.Delay(closeBound, cancellationToken)) == close)
			{
				watch.Stop();
				completed++;
				durations.Add(watch.Elapsed.TotalMilliseconds);
			}

			if (!transport.ReaderThread.Join(TimeSpan.FromSeconds(2)))
			{
				readersAlive++;
			}

			if (transport.Connection.CloseThread is { } closer && !closer.Join(TimeSpan.FromSeconds(2)))
			{
				closersAlive++;
			}
		}

		int? leaked = null;
		if (ThreadCensus.IsSupported)
		{
			_ = await StreamReading.PollAsync(() => ThreadCensus.CountNamed(THREAD_PREFIX) <= threadsBefore, TimeSpan.FromSeconds(10), cancellationToken);
			leaked = Math.Max(0, ThreadCensus.CountNamed(THREAD_PREFIX) - threadsBefore);
		}

		return new CloseLoopResult(cycles, completed, durations, Volatile.Read(ref abandoned), readersAlive, closersAlive, leaked);
	}

	/// <summary>An abort from many threads at once is harmless: the transport is closed at once, a pending wait completes, writes fail, and the dispose that follows finishes.</summary>
	internal static async Task AbortFromManyThreadsIsIdempotentAsync(CarrierServer server, CancellationToken cancellationToken)
	{
		await using SshShellTransport transport = await SshHarness.ConnectAsync(server, cancellationToken);
		_ = await SshHarness.ReadUntilAsync(transport, "lab$ ", TimeSpan.FromSeconds(20), cancellationToken);
		Task<bool> pending = transport.WaitForDataAsync(TimeSpan.FromMinutes(5), cancellationToken).AsTask();

		Parallel.For(0, 16, _ => transport.Abort());

		Assert.False(transport.IsAlive);
		Assert.False(await pending.WaitAsync(TimeSpan.FromSeconds(5), cancellationToken));
		_ = await Assert.ThrowsAsync<DeviceConnectionException>(async () => await transport.WriteAsync("echo late\n", cancellationToken));
		Assert.True(await server.WaitForNoSessionsAsync(TimeSpan.FromSeconds(15), cancellationToken), "The server still had a session after the abort.");
		Assert.True(transport.ReaderThread.Join(TimeSpan.FromSeconds(10)), "The reader thread did not stop after the abort.");
	}

	/// <summary>A connection the server drops wakes a reader that waits, which sees the end rather than a hang.</summary>
	internal static async Task DroppedConnectionWakesTheReaderAsync(CarrierServer server, CancellationToken cancellationToken)
	{
		await using SshShellTransport transport = await SshHarness.ConnectAsync(server, cancellationToken);
		_ = await SshHarness.ReadUntilAsync(transport, "lab$ ", TimeSpan.FromSeconds(20), cancellationToken);
		Task<bool> pending = transport.WaitForDataAsync(TimeSpan.FromMinutes(5), cancellationToken).AsTask();

		Assert.Equal(1, server.DisconnectAll());

		Assert.False(await pending.WaitAsync(TimeSpan.FromSeconds(10), cancellationToken));
		Assert.True(await StreamReading.PollAsync(() => !transport.IsAlive, TimeSpan.FromSeconds(10), cancellationToken));
		Assert.True(transport.ReaderThread.Join(TimeSpan.FromSeconds(10)), "The reader thread did not stop after the server dropped the connection.");
	}

	/// <summary>Output that arrived before the device closed is still readable after the close.</summary>
	internal static async Task OutputBeforeARemoteCloseIsStillReadableAsync(CarrierServer server, CancellationToken cancellationToken)
	{
		await using SshShellTransport transport = await SshHarness.ConnectAsync(server, cancellationToken);
		_ = await SshHarness.ReadUntilAsync(transport, "lab$ ", TimeSpan.FromSeconds(20), cancellationToken);

		await transport.WriteAsync("farewell text\n", cancellationToken);
		await transport.WriteAsync("exit\n", cancellationToken);
		string output = await SshHarness.ReadUntilAsync(transport, "farewell text", TimeSpan.FromSeconds(20), cancellationToken);

		Assert.Contains("farewell text", output, StringComparison.Ordinal);
		Assert.True(await StreamReading.PollAsync(() => !transport.IsAlive, TimeSpan.FromSeconds(10), cancellationToken));
	}

	/// <summary>
	/// Output that the device sent before it closed is still readable when the reader of the transport is behind: the device has sent its text and closed the channel while the reader still holds
	/// the first chunk it took from the stream, so the close is seen before the text is delivered.
	/// </summary>
	/// <remarks>
	/// Deterministic: the decoder of the encoding holds the reader inside its first decode (the prompt), the test releases it from a handler of the <c>Closed</c> event of the stream that is subscribed
	/// after the one of the transport and therefore runs after it, and the output of the device is read afterwards.
	/// </remarks>
	internal static async Task OutputIsStillReadableWhenTheReaderIsBehindTheCloseAsync(CarrierServer server, CancellationToken cancellationToken)
	{
		StallingEncoding encoding = new();
		await using SshShellTransport transport = await SshHarness.ConnectAsync(server, cancellationToken, encoding: encoding);
		transport.Connection.Shell!.Closed += (_, _) => encoding.Release();
		Assert.True(encoding.WaitUntilStalled(TimeSpan.FromSeconds(20), cancellationToken), "The reader never took the prompt from the stream.");

		await transport.WriteAsync("farewell text\n", cancellationToken);
		await transport.WriteAsync("exit\n", cancellationToken);
		string output = await SshHarness.ReadUntilAsync(transport, "farewell text", TimeSpan.FromSeconds(20), cancellationToken);

		Assert.StartsWith("lab$ ", output, StringComparison.Ordinal);
		Assert.Contains("farewell text", output, StringComparison.Ordinal);
		Assert.True(await StreamReading.PollAsync(() => !transport.IsAlive, TimeSpan.FromSeconds(10), cancellationToken));
		await AssertTheInboxEndsAsync(transport, cancellationToken);
	}

	/// <summary>A device that sends its text and closes the channel before the transport starts receiving has its text read: the transport starts on a stream that is closed already.</summary>
	internal static async Task OutputOfAShellClosedBeforeTheTransportStartedIsStillReadableAsync(CarrierServer server, CancellationToken cancellationToken)
	{
		DeviceTransportRequest request = SshHarness.Request(server);
		SshConnection connection = await SshConnection.OpenAsync(request, SshHarness.Pinned(server), cancellationToken);
		SshShellTransport transport;
		try
		{
			ShellStream shell = connection.Shell!;
			// Writing a string sends it at once. No flush may follow: the device can close the channel first, which disposes the stream.
			shell.Write("farewell text\nexit\n");
			Assert.True(await StreamReading.PollAsync(() => !shell.CanWrite, TimeSpan.FromSeconds(10), cancellationToken), "The device did not close the channel.");

			transport = SshShellTransport.Start(connection, request);
		}
		catch
		{
			await connection.DisposeAsync();
			throw;
		}

		await using (transport)
		{
			string output = await SshHarness.ReadUntilAsync(transport, "farewell text", TimeSpan.FromSeconds(20), cancellationToken);

			Assert.StartsWith("lab$ ", output, StringComparison.Ordinal);
			Assert.Contains("farewell text", output, StringComparison.Ordinal);
			Assert.False(transport.IsAlive);
			await AssertTheInboxEndsAsync(transport, cancellationToken);
		}
	}

	/// <summary>A transport that starts on a connection whose teardown has begun is closed at once, and its reader and its inbox end.</summary>
	internal static async Task TransportStartedOnAClosingConnectionIsClosedAtOnceAsync(CarrierServer server, CancellationToken cancellationToken)
	{
		DeviceTransportRequest request = SshHarness.Request(server);
		SshConnection connection = await SshConnection.OpenAsync(request, SshHarness.Pinned(server), cancellationToken);
		connection.Abort();

		await using SshShellTransport transport = SshShellTransport.Start(connection, request);

		// The prompt can have been queued before the transport was marked closed; what matters is that it is closed and that the reader and the inbox end.
		Assert.False(transport.IsAlive);
		await AssertTheInboxEndsAsync(transport, cancellationToken);
	}

	// Once the reader has stopped, nothing more is queued: what is left can be drained, and a wait then ends at once instead of waiting for text that cannot come.
	private static async Task AssertTheInboxEndsAsync(SshShellTransport transport, CancellationToken cancellationToken)
	{
		Assert.True(transport.ReaderThread.Join(TimeSpan.FromSeconds(10)), "The reader thread did not stop.");
		_ = transport.ReadAvailable();
		Assert.False(await transport.WaitForDataAsync(TimeSpan.FromSeconds(10), cancellationToken), "The inbox did not end after the reader stopped.");
	}

	/// <summary>Disposing twice, and from many threads at once, completes every call and disposes once.</summary>
	internal static async Task DisposeIsIdempotentAndConcurrentAsync(CarrierServer server, CancellationToken cancellationToken)
	{
		SshShellTransport transport = await SshHarness.ConnectAsync(server, cancellationToken);
		_ = await SshHarness.ReadUntilAsync(transport, "lab$ ", TimeSpan.FromSeconds(20), cancellationToken);

		Task[] disposals = [.. Enumerable.Range(0, 8).Select(_ => Task.Run(() => transport.DisposeAsync().AsTask(), cancellationToken))];
		await Task.WhenAll(disposals).WaitAsync(TimeSpan.FromSeconds(15), cancellationToken);
		await transport.DisposeAsync();

		Assert.False(transport.IsAlive);
		Assert.True(await server.WaitForNoSessionsAsync(TimeSpan.FromSeconds(15), cancellationToken));
	}

	private static void SpinFor(int microseconds)
	{
		long ticks = microseconds * Stopwatch.Frequency / 1_000_000;
		long start = Stopwatch.GetTimestamp();
		while (Stopwatch.GetTimestamp() - start < ticks)
		{
			Thread.SpinWait(20);
		}
	}
}
