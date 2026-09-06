// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Core.Sessions;

public sealed partial class DeviceSession
{
	/// <summary>Runs the probes of device type detection under the rules of the session.</summary>
	/// <typeparam name="T">The type of the result.</typeparam>
	/// <param name="operation">The probes, which get the channel of the session.</param>
	/// <param name="cancellationToken">A <see cref="CancellationToken"/> to observe while waiting for the task to complete.</param>
	/// <returns>A task that returns the result of <paramref name="operation"/>.</returns>
	/// <exception cref="ArgumentNullException"><paramref name="operation"/> is <see langword="null"/>.</exception>
	/// <exception cref="ObjectDisposedException">The session is closed.</exception>
	/// <remarks>
	/// The operation is one at a time and judged like any other: an exception that leaves it poisons the session. The escape sequences of the terminal are removed from everything the device prints while it runs, because a
	/// device that is not known yet redraws its prompt with cursor movements or pages its output with them, and a pattern must see the text and not the movements. The setting is put back when the operation ends.
	/// </remarks>
	internal Task<T> RunProbesAsync<T>(Func<ProbeChannel, CancellationToken, ValueTask<T>> operation, CancellationToken cancellationToken = default)
	{
		ArgumentNullException.ThrowIfNull(operation);
		ThrowIfDisposed();

		return RunAsync(
			_driver.Platform.Timing.CommandSettle,
			async token =>
			{
				bool stripped = StripEscapeSequences;
				StripEscapeSequences = true;
				try
				{
					return await operation(new ProbeChannel(_context), token).ConfigureAwait(false);
				}
				finally
				{
					StripEscapeSequences = stripped;
				}
			},
			cancellationToken);
	}
}
