// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using GoldBull.Ssh.Models;

namespace GoldBull.Ssh.Keys;

/// <summary>
/// The answer of a host key verifier.
/// </summary>
/// <remarks>
/// <para>
/// Specification: RFC 4251 section 9.3.4.
/// </para>
/// </remarks>
public sealed class SshHostKeyVerification
{
	/// <summary>Gets the decision.</summary>
	/// <value>What the verifier says about the key.</value>
	public required SshHostKeyDecision Decision { get; init; }

	/// <summary>Gets the key already known for the server.</summary>
	/// <value>Set with <see cref="SshHostKeyDecision.Changed"/> when the verifier has it; otherwise <see langword="null"/>.</value>
	public SshPublicKey? KnownKey { get; init; }

	/// <summary>Gets where the entry behind the decision is kept.</summary>
	/// <value>Text for people, such as a file and line, or <see langword="null"/>.</value>
	public string? Source { get; init; }
}
