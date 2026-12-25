// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Ssh.Keys;

/// <summary>
/// What a secret provider is asked for.
/// </summary>
/// <remarks>
/// <para>
/// An instance is immutable and holds no secret.
/// </para>
/// <para>
/// Specification: none (GoldBull design).
/// </para>
/// </remarks>
public sealed class SshSecretRequest
{
	/// <summary>Gets the kind of secret.</summary>
	/// <value>A passphrase or a PIN.</value>
	public required SshSecretKind Kind { get; init; }

	/// <summary>Gets what the secret unlocks.</summary>
	/// <value>The path or name of a key file, or the label of a token, for a person to read.</value>
	public required string Subject { get; init; }
}
