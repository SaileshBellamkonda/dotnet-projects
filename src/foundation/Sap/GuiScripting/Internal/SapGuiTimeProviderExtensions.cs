// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Sap.GuiScripting.Internal;

/// <summary>
/// Blocking delay helper that takes its time from a <see cref="TimeProvider"/>.
/// </summary>
/// <remarks>
/// <para>
/// The SAP GUI object model is synchronous and thread-affine, so delays block the calling thread. Waiting on a timer that the provider owns keeps the delay under the control
/// of a fake provider in tests.
/// </para>
/// </remarks>
internal static class SapGuiTimeProviderExtensions
{
	/// <summary>
	/// Blocks the calling thread for a duration.
	/// </summary>
	/// <param name="timeProvider">The provider that owns the timer.</param>
	/// <param name="delay">The time to wait; a zero or negative duration returns immediately.</param>
	/// <param name="cancellationToken">A <see cref="CancellationToken"/> to observe while waiting.</param>
	/// <exception cref="OperationCanceledException">The <paramref name="cancellationToken"/> was canceled.</exception>
	internal static void Sleep(this TimeProvider timeProvider, TimeSpan delay, CancellationToken cancellationToken = default)
	{
		if (delay <= TimeSpan.Zero)
		{
			return;
		}

		using ManualResetEventSlim gate = new(false);
		using ITimer timer = timeProvider.CreateTimer(static state => ((ManualResetEventSlim)state!).Set(), gate, delay, Timeout.InfiniteTimeSpan);
		gate.Wait(cancellationToken);
	}
}
