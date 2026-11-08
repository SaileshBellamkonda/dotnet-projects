// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Integration.NetTiller.Standalone;

/// <summary>
/// Polls for something that happens on the other side of a real network connection. A client call returns as soon as the client is done, which can be
/// before the scripted server has processed the last bytes the client sent (the logout of a session, a connection that closes), so a test never asserts such
/// a server-side effect at once: it waits for it up to a generous deadline, and the wait ends as soon as the effect is there.
/// </summary>
internal static class Eventually
{
	private static readonly TimeSpan _pollInterval = TimeSpan.FromMilliseconds(25);

	/// <summary>Waits until <paramref name="condition"/> holds, up to <paramref name="timeout"/>.</summary>
	/// <param name="condition">The condition; evaluated repeatedly, so it must be cheap and side-effect free.</param>
	/// <param name="timeout">The longest wait; use <see cref="TestTime.Soon"/>.</param>
	/// <param name="cancellationToken">A token that aborts the wait.</param>
	/// <returns><see langword="true"/> when the condition held; <see langword="false"/> when the deadline passed first (the condition is evaluated one last time then).</returns>
	public static async Task<bool> TrueAsync(Func<bool> condition, TimeSpan timeout, CancellationToken cancellationToken)
	{
		ArgumentNullException.ThrowIfNull(condition);

		using CancellationTokenSource deadline = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
		deadline.CancelAfter(timeout);
		try
		{
			while (!condition())
			{
				await Task.Delay(_pollInterval, deadline.Token);
			}

			return true;
		}
		catch (OperationCanceledException) when (!cancellationToken.IsCancellationRequested)
		{
			return condition();
		}
	}
}
