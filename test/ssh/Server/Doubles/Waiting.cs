// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Text;

namespace GoldBull.Ssh.Server.Doubles;

/// <summary>Waits for what the server does on its own time. The token of the test bounds every wait.</summary>
internal static class Waiting
{
	public static async Task UntilAsync(Func<bool> condition, CancellationToken cancellationToken)
	{
		while (!condition())
		{
			await Task.Delay(10, cancellationToken);
		}
	}

	/// <summary>Waits until <paramref name="count"/> has not changed for a fifth of a second and returns it.</summary>
	public static async Task<int> UntilQuietAsync(Func<int> count, CancellationToken cancellationToken)
	{
		int seen;

		do
		{
			seen = count();
			await Task.Delay(200, cancellationToken);
		}
		while (count() != seen);

		return seen;
	}

	/// <summary>
	/// Advances the clock until <paramref name="task"/> completes, so that a timer the server has not yet set when the
	/// wait starts still fires.
	/// </summary>
	public static async Task AdvanceUntilAsync(ManualTimeProvider time, Task task, TimeSpan step, CancellationToken cancellationToken)
	{
		while (!task.IsCompleted)
		{
			time.Advance(step);
			await Task.WhenAny(task, Task.Delay(10, cancellationToken));
			cancellationToken.ThrowIfCancellationRequested();
		}

		await task;
	}

	/// <summary>Reads what the server sends until it closes the connection, and returns it as text.</summary>
	public static async Task<string> UntilDroppedAsync(ISshCarrier carrier, CancellationToken cancellationToken)
	{
		using MemoryStream received = new();

		try
		{
			await carrier.Stream.CopyToAsync(received, cancellationToken);
		}
		catch (IOException)
		{
			// A carrier that is aborted fails the read; it is closed all the same.
		}

		return Encoding.Latin1.GetString(received.ToArray());
	}
}
