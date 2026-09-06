// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Core.Engine;

/// <summary>
/// The one place that turns "the device sent too much" into an exception.
/// </summary>
/// <remarks>
/// <para>
/// A limit is counted once, on the text as the caller sees it (after line feeds are normalized and escape sequences are removed). A step that can grow the text (the expansion of an insert-line sequence)
/// checks the length it would produce before it builds it. The message names the limit only: the output is never quoted, because it can hold secrets.
/// </para>
/// </remarks>
internal static class OutputLimit
{
	/// <summary>Stops a read that has collected more than <paramref name="limit"/> characters.</summary>
	/// <param name="length">The number of characters collected, or that the next step would produce.</param>
	/// <param name="limit">The most characters that may be collected.</param>
	/// <param name="note">A sentence appended to the message, or <see langword="null"/> for none; it must not contain device output.</param>
	/// <exception cref="DeviceOutputLimitExceededException">Thrown when <paramref name="length"/> exceeds <paramref name="limit"/>; <see cref="DeviceOutputLimitExceededException.Limit"/> is <paramref name="limit"/>.</exception>
	/// <remarks>The length is compared as a 64-bit number, so a projected size beyond <see cref="int.MaxValue"/> cannot wrap around into the limit.</remarks>
	internal static void EnsureWithin(long length, int limit, string? note = null)
	{
		if (length > limit)
		{
			throw Exceeded(limit, note);
		}
	}

	/// <summary>Creates the exception for a read that reached its limit.</summary>
	/// <param name="limit">The limit that was reached.</param>
	/// <param name="note">A sentence appended to the message, or <see langword="null"/> for none; it must not contain device output.</param>
	/// <returns>The exception, not yet thrown.</returns>
	internal static DeviceOutputLimitExceededException Exceeded(int limit, string? note = null)
	{
		string size = limit > 0 ? $"more than {limit} characters" : "more output than the session may buffer";
		string message = $"The device sent {size} before the end of the read was detected, so the read was stopped. Raise NetTillerOptions.MaxBufferedOutputLength (or CommandOptions.MaxBufferedOutputLength for one command) if the device legitimately prints that much, or narrow the command.";
		return new DeviceOutputLimitExceededException(string.IsNullOrEmpty(note) ? message : $"{message} {note}")
		{
			Limit = limit,
		};
	}
}
