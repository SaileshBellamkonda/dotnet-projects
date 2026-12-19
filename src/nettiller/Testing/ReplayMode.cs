// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Testing;

/// <summary>
/// How strictly a replayed session has to repeat what a recording says the session wrote.
/// </summary>
/// <remarks>
/// <para>
/// A replay answers a session from a recording. The recording holds what the session wrote and what the device answered; the answers are given back when the session has written what the recording says it wrote. The mode says what counts as the same write. The comparison runs on the
/// text that the session wrote as one stream, so it does not matter how that text was cut into calls: <c>show ver</c> and <c>sion</c> in two calls equal <c>show version</c> in one (a secret is the exception, see below).
/// </para>
/// <para>
/// A text that is compared is first masked with the secrets of the connection, on both sides, so a recording that was made with the secrets masked equals what a session writes with them, and a recording that holds a secret in the clear still matches. Each call of the session is masked on its own, as the recorder masks each write on its own, so a secret that the session writes in two calls is not found in either and is a mismatch.
/// </para>
/// <para>
/// <see cref="ReplayMessageTransport"/> uses <see cref="Strict"/> and <see cref="Tolerant"/> for typed messages, where they say whether a request that the recording does not hold fails.
/// </para>
/// </remarks>
public enum ReplayMode
{
	/// <summary>The session writes exactly the recorded text, in the recorded order, character for character.</summary>
	Strict = 0,

	/// <summary>
	/// The session writes the recorded text in the recorded order, apart from differences that do not change what a device reads: line endings (a carriage return and a line feed, a line feed, a carriage return alone), terminal escape sequences (<c>ESC [</c> up to its final
	/// character), runs of spaces and tabs (one space is as good as many), and spaces at the start and at the end of a line.
	/// </summary>
	Tolerant = 1,

	/// <summary>
	/// The recorded lines are templates and the order does not matter. Every recorded line, compared as in <see cref="Tolerant"/>, is a regular expression that has to match a whole line that the session writes; a line that the session writes is answered with the reads that followed the first recorded
	/// line that matches it and was not used yet, and with the reads of the last one that matches it when all of them were used. A line that no recorded line matches is a mismatch.
	/// </summary>
	Fuzzy = 2,
}
