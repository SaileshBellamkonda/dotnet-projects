// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Protocol.Ssh;

/// <summary>
/// Reading helpers for the byte streams of channels.
/// </summary>
internal static class StreamReading
{
	/// <summary>Reads a stream to its end, with a limit on how long the whole read may take.</summary>
	/// <param name="stream">The stream.</param>
	/// <param name="timeout">The longest time to wait for the end.</param>
	/// <param name="cancellationToken">A token that abandons the read.</param>
	/// <returns>The bytes read.</returns>
	/// <exception cref="TimeoutException">The stream did not end in time.</exception>
	internal static async Task<byte[]> ReadToEndAsync(Stream stream, TimeSpan timeout, CancellationToken cancellationToken)
	{
		using CancellationTokenSource deadline = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
		deadline.CancelAfter(timeout);
		using MemoryStream received = new();
		byte[] buffer = new byte[8192];
		try
		{
			while (true)
			{
				int read = await stream.ReadAsync(buffer, deadline.Token);
				if (read <= 0)
				{
					return received.ToArray();
				}

				await received.WriteAsync(buffer.AsMemory(0, read), deadline.Token);
			}
		}
		catch (OperationCanceledException) when (!cancellationToken.IsCancellationRequested)
		{
			throw new TimeoutException($"The stream did not end within {timeout.TotalSeconds:0.#} s ({received.Length} bytes were read).");
		}
	}

	/// <summary>Reads a stream to its end and decodes it as UTF-8.</summary>
	/// <param name="stream">The stream.</param>
	/// <param name="timeout">The longest time to wait for the end.</param>
	/// <param name="cancellationToken">A token that abandons the read.</param>
	/// <returns>The text.</returns>
	internal static async Task<string> ReadTextToEndAsync(Stream stream, TimeSpan timeout, CancellationToken cancellationToken) =>
		Encoding.UTF8.GetString(await ReadToEndAsync(stream, timeout, cancellationToken));

	/// <summary>Reads exactly a number of bytes.</summary>
	/// <param name="stream">The stream.</param>
	/// <param name="count">The number of bytes.</param>
	/// <param name="timeout">The longest time to wait.</param>
	/// <param name="cancellationToken">A token that abandons the read.</param>
	/// <returns>The bytes.</returns>
	/// <exception cref="EndOfStreamException">The stream ended first.</exception>
	internal static async Task<byte[]> ReadExactlyAsync(Stream stream, int count, TimeSpan timeout, CancellationToken cancellationToken)
	{
		using CancellationTokenSource deadline = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
		deadline.CancelAfter(timeout);
		byte[] buffer = new byte[count];
		await stream.ReadExactlyAsync(buffer, deadline.Token);
		return buffer;
	}

	/// <summary>Polls a condition until it holds or the time is up.</summary>
	/// <param name="condition">The condition.</param>
	/// <param name="timeout">The longest time to wait.</param>
	/// <param name="cancellationToken">A token that abandons the wait.</param>
	/// <returns><see langword="true"/> when the condition held in time.</returns>
	internal static async Task<bool> PollAsync(Func<bool> condition, TimeSpan timeout, CancellationToken cancellationToken)
	{
		Stopwatch watch = Stopwatch.StartNew();
		while (!condition())
		{
			if (watch.Elapsed >= timeout)
			{
				return condition();
			}

			await Task.Delay(TimeSpan.FromMilliseconds(10), cancellationToken);
		}

		return true;
	}

	/// <summary>Polls an asynchronous condition (a question put to a container) until it holds or the time is up.</summary>
	/// <param name="condition">The condition.</param>
	/// <param name="timeout">The longest time to wait.</param>
	/// <param name="interval">The pause between two questions.</param>
	/// <param name="cancellationToken">A token that abandons the wait.</param>
	/// <returns><see langword="true"/> when the condition held in time.</returns>
	internal static async Task<bool> PollAsync(Func<Task<bool>> condition, TimeSpan timeout, TimeSpan interval, CancellationToken cancellationToken)
	{
		Stopwatch watch = Stopwatch.StartNew();
		while (!await condition())
		{
			if (watch.Elapsed >= timeout)
			{
				return await condition();
			}

			await Task.Delay(interval, cancellationToken);
		}

		return true;
	}
}
