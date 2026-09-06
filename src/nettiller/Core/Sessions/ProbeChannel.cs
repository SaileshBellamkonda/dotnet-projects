// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using GoldBull.NetTiller.Core.Engine;

namespace GoldBull.NetTiller.Core.Sessions;

/// <summary>
/// What a probe read returned: the text, and whether the read ended because a limit was reached.
/// </summary>
/// <param name="Text">The text the device printed, with escape sequences removed. It can hold device output: it is judged by patterns and never put in a message.</param>
/// <param name="TimedOut">Whether the time of the read ran out before the device was quiet.</param>
/// <param name="Truncated">Whether the read stopped at the most characters it may collect.</param>
internal readonly record struct ProbeReply(string Text, bool TimedOut, bool Truncated);

/// <summary>
/// The channel of a session as device type detection uses it: lines are written, and replies are read until the device is quiet, without ever failing on a late, silent or flooded device.
/// </summary>
/// <remarks>
/// <para>
/// Detection talks to a device it knows nothing about, so there is no prompt to read to. Every read ends when the device has been quiet for the quiet period, when its time runs out, or when it has sent the most
/// characters allowed, and a read that ends on a limit returns what it has instead of throwing: an exception that leaves a session operation poisons the session, and detection has to go on after a silent probe.
/// </para>
/// </remarks>
/// <param name="context">The context of the session.</param>
internal sealed class ProbeChannel(SessionContext context)
{
	/// <summary>Writes one line to the device.</summary>
	/// <param name="line">The line, which must be one line of printable text.</param>
	/// <param name="cancellationToken">A token to observe while waiting for the operation to complete.</param>
	/// <returns>A task that completes when the line was written.</returns>
	/// <exception cref="ArgumentException"><paramref name="line"/> is not one line of printable text; nothing was written.</exception>
	internal ValueTask WriteLineAsync(string line, CancellationToken cancellationToken) => context.WriteLineAsync(line, cancellationToken);

	/// <summary>Writes text to the device without a line end.</summary>
	/// <param name="text">The text.</param>
	/// <param name="cancellationToken">A token to observe while waiting for the operation to complete.</param>
	/// <returns>A task that completes when the text was written.</returns>
	internal ValueTask WriteAsync(string text, CancellationToken cancellationToken) => context.WriteRawAsync(text, WriteOrigin.Engine, cancellationToken);

	/// <summary>Reads until the device has been quiet for a time.</summary>
	/// <param name="quiet">How long the device must be silent after its last text; at least one millisecond is used.</param>
	/// <param name="timeout">The most time the read may take.</param>
	/// <param name="maxLength">The most characters the read collects.</param>
	/// <param name="cancellationToken">A token to observe while waiting for the operation to complete.</param>
	/// <returns>What the device printed, and how the read ended.</returns>
	internal async ValueTask<ProbeReply> ReadAsync(TimeSpan quiet, TimeSpan timeout, int maxLength, CancellationToken cancellationToken)
	{
		TimeSpan limit = context.ResolveTimeout(timeout);
		TimeSpan settle = quiet > TimeSpan.Zero ? quiet : TimeSpan.FromMilliseconds(1);
		ReadResult result = await context.ReadAsync(
			new ReadSpec
			{
				Mode = ReadMode.Quiet,
				Settle = settle > limit ? limit : settle,
				Timeout = limit,
				MaxLength = maxLength,
			},
			cancellationToken).ConfigureAwait(false);

		return new ProbeReply(result.Text, result.TimedOut, result.Truncated);
	}

	/// <summary>Gets the expression for a pattern, compiled once per session.</summary>
	/// <param name="pattern">The regular expression.</param>
	/// <param name="options">The options it is evaluated with.</param>
	/// <returns>The expression, evaluated with a match timeout.</returns>
	internal Regex Pattern(string pattern, RegexOptions options) => context.Patterns.Get(pattern, options);
}
