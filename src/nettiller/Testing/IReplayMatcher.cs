// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Testing;

/// <summary>
/// Compares the text that a session writes with the writes of a recording, and says which reads of the recording the session has earned.
/// </summary>
internal interface IReplayMatcher
{
	/// <summary>Takes text that the session wrote, already masked.</summary>
	/// <param name="text">The text; it is not empty.</param>
	/// <param name="writesAccepted">How many writes were accepted before this one; the diff of a mismatch names it.</param>
	/// <param name="released">Receives the reads that the text made readable, in the recorded order.</param>
	/// <exception cref="ReplayMismatchException">The text is not what the recording expects at this point.</exception>
	void Accept(string text, int writesAccepted, List<ReplayEvent> released);
}
