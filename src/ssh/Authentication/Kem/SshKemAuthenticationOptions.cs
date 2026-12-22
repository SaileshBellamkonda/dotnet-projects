// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Ssh.Authentication.Kem;

/// <summary>
/// The bounds of KEM authentication on a server.
/// </summary>
/// <remarks>
/// <para>
/// It is settable, so that configuration can bind it.
/// </para>
/// <para>
/// Specification: draft-liu-sshm-kem-userauth-00 sections 4.3 and 7.2.
/// </para>
/// </remarks>
public sealed class SshKemAuthenticationOptions
{
	/// <summary>Gets or sets the most encapsulations one connection gets.</summary>
	/// <value>6 by default. The connection ends after the failure of the last one.</value>
	public int MaximumAttempts { get; set; } = 6;

	/// <summary>Gets or sets how long a challenge waits for its response.</summary>
	/// <value>60 seconds by default.</value>
	public TimeSpan ChallengeTimeout { get; set; } = TimeSpan.FromSeconds(60);
}
