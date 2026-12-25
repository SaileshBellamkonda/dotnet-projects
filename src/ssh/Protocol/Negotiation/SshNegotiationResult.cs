// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Ssh.Protocol.Negotiation;

/// <summary>What two SSH_MSG_KEXINIT messages agree on.</summary>
/// <remarks>Specification: RFC 4253 sections 7 and 7.1.</remarks>
public sealed record SshNegotiationResult
{
	/// <summary>Gets the chosen algorithms.</summary>
	/// <value>One per category and direction.</value>
	public required SshNegotiatedAlgorithms Algorithms { get; init; }

	/// <summary>Gets a value indicating whether a guessed first packet would be right.</summary>
	/// <value>
	/// <see langword="true"/> when both sides put the same method and host key algorithm first, those two are chosen
	/// and every category has a common entry.
	/// </value>
	public required bool IsGuessRight { get; init; }
}
