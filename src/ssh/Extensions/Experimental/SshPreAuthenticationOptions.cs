// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Ssh.Extensions.Experimental;

/// <summary>
/// The shared secret of pre-authentication.
/// </summary>
/// <remarks>
/// <para>
/// Whoever can watch a connection can test guesses of the secret at leisure, so it has to be a random value and never a
/// password or another authentication value.
/// </para>
/// <para>
/// Specification: draft-gutmann-ssh-preauth-06 sections 3 and 7.
/// </para>
/// </remarks>
public sealed class SshPreAuthenticationOptions
{
	/// <summary>Gets or sets the secret both sides hold.</summary>
	/// <value>At least 16 bytes (GoldBull design); a shorter one stops the start.</value>
	public ReadOnlyMemory<byte> Secret { get; set; }
}
