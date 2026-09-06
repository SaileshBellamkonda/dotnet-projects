// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Core.Drivers;

/// <summary>
/// One problem found by <see cref="PlatformDescriptor.Validate"/>: where it is and what is wrong with it.
/// </summary>
/// <remarks>
/// The message is fixed text written by the validator. It names the member and the rule and never quotes a pattern, a command, or any other value of the descriptor, so a violation can be
/// put in a log or an exception message.
/// </remarks>
/// <param name="Path">The member that has the problem, for example <c>Prompt.Modes[1].Pattern</c>.</param>
/// <param name="Message">What is wrong with it.</param>
public sealed record PlatformViolation(string Path, string Message)
{
	/// <summary>Formats the violation as <c>Path: Message</c>.</summary>
	/// <returns>The formatted violation.</returns>
	public override string ToString() => $"{Path}: {Message}";
}
