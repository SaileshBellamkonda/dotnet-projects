// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Protocol.Ssh;

/// <summary>
/// Ending the standard input of an exec channel while a write to it is still blocked on the window of the device.
/// </summary>
[Collection(SshExclusiveCollection.NAME)]
public sealed class ExecEndOfInputTests
{
	private const int CHUNK_BYTES = 256 * 1024;

	private static CancellationToken Ct => TestContext.Current.CancellationToken;

	[Fact]
	public async Task CompleteWriting_WhileAWriteIsBlocked_WaitsForTheWrite_AndTheEndOfInputFollowsTheLastByte()
	{
		// Arrange
		using SinkDevice sink = new();
		await using CarrierServer server = await CarrierServer.StartAsync(new CarrierServerOptions { ExecHandler = sink.Handle }, cancellationToken: Ct);
		await using SshShellTransport transport = await SshHarness.ConnectAsync(server, Ct);
		await using ISshChannel channel = await transport.Channels.OpenExecAsync(SinkDevice.COMMAND, cancellationToken: Ct);
		byte[] chunk = new byte[CHUNK_BYTES];
		Array.Fill(chunk, (byte)'s');
		long written = 0;
		Task blocked;
		Task done;
		bool doneWhileBlocked;

		// Act
		try
		{
			// The device stops consuming, so the writes go on until one cannot complete: that one is stuck on the window of the device.
			blocked = Task.CompletedTask;
			for (int i = 0; i < 400 && blocked.IsCompleted; i++)
			{
				blocked = channel.Stream.WriteAsync(chunk, Ct).AsTask();
				written += CHUNK_BYTES;
				try
				{
					await blocked.WaitAsync(TimeSpan.FromMilliseconds(400), Ct);
				}
				catch (TimeoutException)
				{
				}
			}

			Assert.False(blocked.IsCompleted, "No write blocked, so the device could not be stalled.");
			done = channel.CompleteWritingAsync(Ct).AsTask();
			await Task.Delay(300, Ct);
			doneWhileBlocked = done.IsCompleted;
		}
		finally
		{
			sink.Open();
		}

		await blocked.WaitAsync(TimeSpan.FromSeconds(30), Ct);
		await done.WaitAsync(TimeSpan.FromSeconds(30), Ct);
		await sink.EndOfInput.WaitAsync(TimeSpan.FromSeconds(30), Ct);

		// Assert
		Assert.Multiple(
			() => Assert.False(doneWhileBlocked),
			() => Assert.Equal(written, sink.ReceivedBeforeEndOfInput),
			() => Assert.Equal(written, sink.Received));
	}

}
