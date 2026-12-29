// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Ssh.Client.Pooling;

/// <summary>
/// The settings of making lost connections again.
/// </summary>
/// <remarks>
/// <para>
/// It is settable, so that configuration can bind it. Instances are not safe for changes from several threads at once.
/// </para>
/// <para>
/// Specification: none (GoldBull design).
/// </para>
/// </remarks>
public sealed class SshReconnectOptions
{
	/// <summary>Gets or sets a value that indicates whether lost connections of a pool are made again.</summary>
	/// <value><see langword="false"/> by default.</value>
	/// <remarks>
	/// <para>
	/// While it is set, a connect that takes the place of a lost connection accepts no unknown host key other than the
	/// lost one's, whatever the policy for unknown keys says. After such a key was refused, that holds until a connect of
	/// the identity succeeds. A key the verifier trusts is accepted as always.
	/// </para>
	/// </remarks>
	public bool Enabled { get; set; }

	/// <summary>Gets or sets the delay before the first attempt.</summary>
	/// <value>1 second by default.</value>
	public TimeSpan FirstDelay { get; set; } = TimeSpan.FromSeconds(1);

	/// <summary>Gets or sets the greatest delay.</summary>
	/// <value>30 seconds by default.</value>
	public TimeSpan MaximumDelay { get; set; } = TimeSpan.FromSeconds(30);

	/// <summary>Gets or sets the most attempts after one loss.</summary>
	/// <value><see langword="null"/>, the default, for no limit.</value>
	public int? MaximumAttempts { get; set; }

	/// <summary>Gets or sets the most attempts of a pool that run at the same time.</summary>
	/// <value>16 by default.</value>
	public int MaximumConcurrentAttempts { get; set; } = 16;
}
