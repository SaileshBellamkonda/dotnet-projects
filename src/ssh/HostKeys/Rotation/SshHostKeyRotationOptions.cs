// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Ssh.HostKeys.Rotation;

/// <summary>
/// The settings of host key rotation.
/// </summary>
/// <remarks>
/// <para>
/// It is settable, so that configuration can bind it.
/// </para>
/// <para>
/// A client and a server of one name each have their own, set in the delegate of their own verb. Settings bound under
/// the name of the builder alone reach neither.
/// </para>
/// <para>
/// Specification: draft-ietf-sshm-hostkey-update-02 sections 2.1, 5.3 and 5.5.
/// </para>
/// </remarks>
public sealed class SshHostKeyRotationOptions
{
	// GoldBull design, as is the default below: the draft asks for a limit and gives no number.
	// Gap EXP-G21.
	internal const int LARGEST_MAXIMUM = 1024;

	/// <summary>Gets or sets whether a client forgets the trusted keys its server no longer lists.</summary>
	/// <value>
	/// <see langword="false"/> by default. The key the connection used is never removed, nor is a certificate authority or
	/// a revocation.
	/// </value>
	public bool RemoveUnlistedKeys { get; set; }

	/// <summary>Gets or sets the most keys one advertisement or proof request may hold.</summary>
	/// <value>16 by default, from 1 to 1024 (GoldBull design). A larger advertisement is ignored and a larger proof request fails.</value>
	public int MaximumAdvertisedKeys { get; set; } = 16;
}
