// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Core.Engine;

/// <summary>
/// What stopped a reply before its prompt: the device waits for input that the caller did not mean to give.
/// </summary>
internal enum ReplyInterruption
{
	/// <summary>The reply ended at its prompt, or at a pattern the caller named.</summary>
	None = 0,

	/// <summary>The device asked a question, for the value of an argument the command lacked or for a confirmation, and waits on that line (<see cref="PromptSpec.ArgumentQuestionPattern"/>).</summary>
	ArgumentQuestion = 1,

	/// <summary>The device stopped its output at a pager and waits for a key (<see cref="PromptSpec.PagerPattern"/>).</summary>
	Pager = 2,
}
