// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Core.Drivers;

/// <summary>
/// What a <see cref="ReadPattern"/> means to the read that carries it.
/// </summary>
/// <remarks>
/// A read ends when any of its patterns matches; the role tells the reader how to treat the match and the caller how to interpret it.
/// </remarks>
public enum ReadPatternRole
{
	/// <summary>The pattern recognizes a device prompt. The reader applies the prompt rules to it: a prompt that arrives in pieces is assembled, and when more text follows within the settle time the last prompt wins.</summary>
	Prompt = 0,

	/// <summary>The pattern recognizes text the caller waits for (an echo, a question, a banner). The match ends the read as it is.</summary>
	Expect = 1,

	/// <summary>The pattern recognizes a refusal of the device. The match ends the read early so the caller can report the refusal instead of waiting for the timeout.</summary>
	Refusal = 2,
}
