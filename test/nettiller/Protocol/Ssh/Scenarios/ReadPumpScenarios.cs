// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Protocol.Ssh;

/// <summary>
/// The read pump: output is read as it arrives, none is lost, a character split over packets is reassembled, and a device that floods a reader that does not keep up is cut off at the
/// buffer limit instead of filling the memory of the process.
/// </summary>
internal static class ReadPumpScenarios
{
	private static readonly TimeSpan _readTimeout = TimeSpan.FromSeconds(60);

	/// <summary>A large output arrives complete and in order.</summary>
	internal static async Task NoDataIsLostAsync(CarrierServer server, int lines, CancellationToken cancellationToken)
	{
		await using SshShellTransport transport = await SshHarness.ConnectAsync(server, cancellationToken);
		_ = await SshHarness.ReadUntilAsync(transport, "lab$ ", _readTimeout, cancellationToken);

		await transport.WriteAsync($"numbered {lines}\n", cancellationToken);
		string output = await SshHarness.ReadUntilAsync(transport, "numbered done", _readTimeout, cancellationToken);

		int expected = 1;
		foreach (string line in output.Split("\r\n", StringSplitOptions.RemoveEmptyEntries))
		{
			if (line.StartsWith("line ", StringComparison.Ordinal))
			{
				Assert.Equal(expected, int.Parse(line.AsSpan(5), CultureInfo.InvariantCulture));
				expected++;
			}
		}

		Assert.Equal(lines + 1, expected);
	}

	/// <summary>A text whose two-, three- and four-byte characters each cross a packet boundary is decoded intact.</summary>
	internal static async Task PartialUtf8IsReassembledAsync(CarrierServer server, CancellationToken cancellationToken)
	{
		await using SshShellTransport transport = await SshHarness.ConnectAsync(server, cancellationToken);
		_ = await SshHarness.ReadUntilAsync(transport, "lab$ ", _readTimeout, cancellationToken);

		await transport.WriteAsync("utf8split\n", cancellationToken);
		string output = await SshHarness.ReadUntilAsync(transport, "\U0001F600\r\n", _readTimeout, cancellationToken);

		Assert.Contains("café € \U0001F600", output, StringComparison.Ordinal);
		Assert.DoesNotContain('�', output);
	}

	/// <summary>A flood that nobody reads is cut off at the limit: the next read reports the limit, the connection is torn down, and no thread is left.</summary>
	internal static async Task FloodIsCutOffAtTheLimitAsync(CarrierServer server, int limit, CancellationToken cancellationToken)
	{
		IDeviceTransport created = await SshHarness.Factory(SshHarness.Pinned(server)).CreateAsync(SshHarness.Request(server, maxBufferedOutputLength: limit), cancellationToken);
		await using SshShellTransport transport = (SshShellTransport)created;
		_ = await SshHarness.ReadUntilAsync(transport, "lab$ ", _readTimeout, cancellationToken);

		await transport.WriteAsync("flood 50000000\n", cancellationToken);

		// Nothing reads: the buffer fills, the reader stops, and the connection is torn down by the transport itself.
		Assert.True(await StreamReading.PollAsync(() => !transport.IsAlive, TimeSpan.FromSeconds(30), cancellationToken), "The transport was still alive long after the limit was exceeded.");
		DeviceOutputLimitExceededException failure = Assert.Throws<DeviceOutputLimitExceededException>(transport.ReadAvailable);
		Assert.Equal(limit, failure.Limit);

		Assert.True(await server.WaitForNoSessionsAsync(TimeSpan.FromSeconds(30), cancellationToken), "The server still had a session after the transport cut the flood off.");
		Assert.True(await SshHarness.EndsWithinAsync(transport.ReaderTask, TimeSpan.FromSeconds(10), cancellationToken), "The reader did not stop.");
	}

	/// <summary>
	/// A reader that keeps up with a device never reaches the limit, however much is sent over time.
	/// </summary>
	/// <remarks>
	/// The transport has no back-pressure: it reads continuously and bounds what waits in the buffer, so "keeping up" means that the reader is never more than the limit behind. The reader sets the pace here: it asks the server for the
	/// next block only after it has read the block before, so no more than one block ever waits, however long the scheduler pauses the reader. The blocks together are many times the limit, so the limit is on what waits and not on
	/// what was received.
	/// </remarks>
	internal static async Task ReaderThatKeepsUpNeverOverflowsAsync(CarrierServer server, CancellationToken cancellationToken)
	{
		const int limit = 256 * 1024;
		const int blocks = 60;
		await using IDeviceTransport transport = await SshHarness.Factory(SshHarness.Pinned(server)).CreateAsync(SshHarness.Request(server, maxBufferedOutputLength: limit), cancellationToken);
		_ = await SshHarness.ReadUntilAsync(transport, "lab$ ", _readTimeout, cancellationToken);

		long received = 0;
		for (int block = 0; block < blocks; block++)
		{
			// 10000 lines of 14 characters: about half the limit. The prompt ends the block, so nothing of it is left for the next one.
			await transport.WriteAsync("numbered 10000\n", cancellationToken);
			string output = await SshHarness.ReadUntilAsync(transport, "numbered done\r\nlab$ ", _readTimeout, cancellationToken);

			Assert.InRange(output.Length, 1, limit);
			received += output.Length;
		}

		Assert.True(received > 30L * limit);
		Assert.True(transport.IsAlive);
	}
}
