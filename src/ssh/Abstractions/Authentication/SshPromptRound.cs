// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Ssh.Authentication;

/// <summary>
/// The questions of one keyboard-interactive round.
/// </summary>
/// <remarks>
/// <para>
/// A server sends a round and a client answers it. A round can have no questions, to show its name and instruction.
/// </para>
/// <para>
/// Specification: RFC 4256 sections 3.2 and 3.4.
/// </para>
/// </remarks>
public sealed class SshPromptRound
{
	/// <summary>Gets the name of the round.</summary>
	/// <value>Can be empty.</value>
	public string Name { get; init; } = string.Empty;

	/// <summary>Gets the text that precedes the questions.</summary>
	/// <value>Can be empty and can hold several lines.</value>
	public string Instruction { get; init; } = string.Empty;

	/// <summary>Gets the questions.</summary>
	/// <value>In the order the answers are given in.</value>
	public IReadOnlyList<SshPrompt> Prompts { get; init; } = [];
}
