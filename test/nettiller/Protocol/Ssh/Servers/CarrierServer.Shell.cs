// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using LibraryChannel = GoldBull.Ssh.Channels.ISshChannel;

namespace GoldBull.NetTiller.Protocol.Ssh;

internal sealed partial class CarrierServer
{
	private const int BLOCK_BYTES = 16 * 1024;

	private Task StartShell(LibraryChannel channel)
	{
		if (_options.RawShell)
		{
			ShellPeer peer = new(channel, _stopping);
			Volatile.Write(ref _shell, peer);
			return Task.Run(() => peer.ReadAsync(_stopping), CancellationToken.None);
		}

		return Task.Run(() => RunShellAsync(channel, _stopping), CancellationToken.None);
	}

	// The commands run one after the other on the reader: a client of these scenarios sends the next one when it has the answer.
	[SuppressMessage("Design", "CA1031:Do not catch general exception types", Justification = "The end of the channel or of the connection ends the shell, however it shows.")]
	private async Task RunShellAsync(LibraryChannel channel, CancellationToken cancellationToken = default)
	{
		StringBuilder line = new();
		byte[] buffer = new byte[BLOCK_BYTES];
		try
		{
			_ = await ServerChannel.TryWriteAsync(channel, _options.ShellBanner + PROMPT, cancellationToken);
			int read;
			while ((read = await channel.Stream.ReadAsync(buffer, cancellationToken)) > 0)
			{
				foreach (byte b in buffer.AsMemory(0, read).ToArray())
				{
					if (b is not ((byte)'\n' or (byte)'\r'))
					{
						_ = line.Append((char)b);
					}
					else if (line.Length > 0)
					{
						string command = line.ToString();
						_ = line.Clear();
						await RunShellCommandAsync(channel, command, cancellationToken);
					}
				}
			}
		}
		catch (Exception ex) when (ex is not OutOfMemoryException)
		{
			_ = ex;
		}
	}

	private static async Task RunShellCommandAsync(LibraryChannel channel, string command, CancellationToken cancellationToken = default)
	{
		string[] words = command.Split(' ', StringSplitOptions.RemoveEmptyEntries);
		switch (words[0])
		{
			case "exit":
				// The instant the client's disposal races with: no pause between the line and the close.
				await ServerChannel.TryCloseAsync(channel, 0, CancellationToken.None);
				break;
			case "numbered" when words.Length == 2:
				await SendNumberedAsync(channel, int.Parse(words[1], CultureInfo.InvariantCulture), cancellationToken);
				break;
			case "utf8split":
				await SendSplitUtf8Async(channel, cancellationToken);
				break;
			case "silent" when words.Length == 2:
				await Task.Delay(TimeSpan.FromSeconds(int.Parse(words[1], CultureInfo.InvariantCulture)), cancellationToken);
				_ = await ServerChannel.TryWriteAsync(channel, "silent done\r\n" + PROMPT, cancellationToken);
				break;
			case "flood" when words.Length == 2:
				await FloodAsync(channel, long.Parse(words[1], CultureInfo.InvariantCulture), (byte)'y', closeAfterwards: false, cancellationToken);
				break;
			default:
				_ = await ServerChannel.TryWriteAsync(channel, command + "\r\n" + PROMPT, cancellationToken);
				break;
		}
	}

	private static async Task SendNumberedAsync(LibraryChannel channel, int count, CancellationToken cancellationToken = default)
	{
		StringBuilder batch = new();
		for (int i = 1; i <= count; i++)
		{
			_ = batch.Append(CultureInfo.InvariantCulture, $"line {i:D7}\r\n");
			if (batch.Length >= BLOCK_BYTES - 64 || i == count)
			{
				if (!await ServerChannel.TryWriteAsync(channel, batch.ToString(), cancellationToken))
				{
					return;
				}

				_ = batch.Clear();
			}
		}

		_ = await ServerChannel.TryWriteAsync(channel, "numbered done\r\n" + PROMPT, cancellationToken);
	}

	private static async Task SendSplitUtf8Async(LibraryChannel channel, CancellationToken cancellationToken = default)
	{
		// One byte per write, so one per packet: a two-byte, a three-byte and a four-byte character each cross a packet boundary.
		foreach (byte b in Encoding.UTF8.GetBytes("café € \U0001F600"))
		{
			_ = await ServerChannel.TryWriteAsync(channel, (byte[])[b], cancellationToken);
		}

		_ = await ServerChannel.TryWriteAsync(channel, "\r\n" + PROMPT, cancellationToken);
	}

	private static async Task FloodAsync(LibraryChannel channel, long total, byte fill, bool closeAfterwards, CancellationToken cancellationToken = default)
	{
		byte[] block = new byte[BLOCK_BYTES];
		Array.Fill(block, fill);
		long remaining = total;
		while (remaining > 0)
		{
			int count = (int)Math.Min(remaining, block.Length);
			if (!await ServerChannel.TryWriteAsync(channel, block.AsMemory(0, count), cancellationToken))
			{
				return;
			}

			remaining -= count;
		}

		if (closeAfterwards)
		{
			await ServerChannel.TryCloseAsync(channel, 0, CancellationToken.None);
		}
	}

	/// <summary>
	/// The raw interactive shell as a peer of the transport contract: it sends bytes to the client, ends the shell, records what the client wrote, and can stop consuming it.
	/// </summary>
	[SuppressMessage("Design", "CA1001:Types that own disposable fields should be disposable", Justification = "A semaphore whose wait handle is never asked for holds nothing to dispose.")]
	internal sealed class ShellPeer(LibraryChannel channel, CancellationToken stopping)
	{
		private readonly Lock _sync = new();

		private readonly List<byte> _received = [];

		// The writes of the peer and the writes it scheduled take their turn: a channel has one writer at a time.
		private readonly SemaphoreSlim _writing = new(1, 1);

		private TaskCompletionSource? _paused;

		/// <summary>Sends bytes to the client.</summary>
		/// <param name="data">The bytes.</param>
		/// <param name="cancellationToken">A <see cref="CancellationToken"/> to observe while waiting for the task to complete.</param>
		/// <returns><see langword="true"/> when they were handed to the connection; <see langword="false"/> when the client is gone, in which case the rest is dropped.</returns>
		internal async Task<bool> SendAsync(ReadOnlyMemory<byte> data, CancellationToken cancellationToken = default)
		{
			using CancellationTokenSource linked = CancellationTokenSource.CreateLinkedTokenSource(stopping, cancellationToken);
			await _writing.WaitAsync(linked.Token).ConfigureAwait(false);
			try
			{
				return await ServerChannel.TryWriteAsync(channel, data, linked.Token).ConfigureAwait(false);
			}
			finally
			{
				_ = _writing.Release();
			}
		}

		/// <summary>Ends the shell the way a logout does: an end of file and a close with status zero.</summary>
		/// <param name="cancellationToken">A <see cref="CancellationToken"/> to observe while waiting for the task to complete.</param>
		/// <returns>A task that completes when the close was sent or cannot be.</returns>
		internal Task CloseAsync(CancellationToken cancellationToken = default) => ServerChannel.TryCloseAsync(channel, 0, cancellationToken);

		/// <summary>Stops consuming what the client writes, so the window of the client fills.</summary>
		internal void PauseReading()
		{
			lock (_sync)
			{
				_paused ??= new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
			}
		}

		/// <summary>Consumes again.</summary>
		internal void ResumeReading()
		{
			lock (_sync)
			{
				_ = _paused?.TrySetResult();
				_paused = null;
			}
		}

		/// <summary>Gets what the client has written so far.</summary>
		/// <returns>The bytes, in order.</returns>
		internal byte[] ReceivedBytes()
		{
			lock (_sync)
			{
				return [.. _received];
			}
		}

		/// <summary>Records the data of the client until the end of its input; a paused reader keeps the block it has and takes no further one.</summary>
		/// <param name="cancellationToken">A <see cref="CancellationToken"/> to observe while waiting for the task to complete.</param>
		/// <returns>A task that completes at the end of the input or of the connection.</returns>
		[SuppressMessage("Design", "CA1031:Do not catch general exception types", Justification = "The end of the channel or of the connection ends the reading, however it shows.")]
		internal async Task ReadAsync(CancellationToken cancellationToken = default)
		{
			byte[] buffer = new byte[BLOCK_BYTES];
			try
			{
				int read;
				while ((read = await channel.Stream.ReadAsync(buffer, cancellationToken).ConfigureAwait(false)) > 0)
				{
					Task resumed;
					lock (_sync)
					{
						resumed = _paused?.Task ?? Task.CompletedTask;
					}

					await resumed.WaitAsync(cancellationToken).ConfigureAwait(false);
					lock (_sync)
					{
						_received.AddRange(buffer.AsSpan(0, read));
					}
				}
			}
			catch (Exception ex) when (ex is not OutOfMemoryException)
			{
				_ = ex;
			}
		}
	}
}
