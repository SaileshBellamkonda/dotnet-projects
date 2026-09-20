// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Testing.Contracts;

/// <summary>
/// A text that a device prints at the end of its output, with what the descriptor must make of it: a prompt, in a mode, or not a prompt.
/// </summary>
/// <remarks>
/// A platform lists the prompts a device shows in each of its modes, and a few lines that look like a prompt and are not (output that ends in a terminator character in the middle of a line, a banner). The scenario
/// checks the samples against the prompt rules of the descriptor the way the session reads them: the pattern of the prompt recognizes the text, and the first mode rule that matches the text gives the mode.
/// </remarks>
public sealed record DriverPromptSample
{
	/// <summary>Gets the text, as it ends the output of the device.</summary>
	/// <value>
	/// The text as the engine sees it, which is after the line ends were normalized: a prompt of several lines (Junos <c>[edit]</c> above the prompt, the context line of SR Linux) has a line feed, <c>\n</c>, between
	/// its lines, whatever the device sends.
	/// </value>
	public required string Text { get; init; }

	/// <summary>Gets whether the text is a prompt the descriptor must recognize.</summary>
	/// <value><see langword="true"/> by default. <see langword="false"/> for a text that must not be taken for a prompt.</value>
	public bool IsPrompt { get; init; } = true;

	/// <summary>Gets the mode that the descriptor must read from the prompt.</summary>
	/// <value>The mode, or <see langword="null"/> (the default) when the mode is not checked. Ignored for a text that is not a prompt.</value>
	public PlatformMode? Mode { get; init; }
}
