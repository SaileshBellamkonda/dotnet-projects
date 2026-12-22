// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using GoldBull.Ssh.Client.Connections;

namespace GoldBull.Ssh.Client.Pooling;

/// <summary>
/// The state of one pooled connection.
/// </summary>
/// <remarks>
/// <para>
/// Specification: none (GoldBull design).
/// </para>
/// </remarks>
public sealed class SshPooledConnectionInfo
{
	/// <summary>Gets what the connection was made with.</summary>
	/// <value>The identity.</value>
	public required SshConnectionIdentity Identity { get; init; }

	/// <summary>Gets how many places of the connection are taken.</summary>
	/// <value>Leases and pooled channels.</value>
	public required int Leases { get; init; }

	/// <summary>Gets when the connection was made.</summary>
	/// <value>The time authentication completed.</value>
	public required DateTimeOffset Established { get; init; }

	/// <summary>Gets when a place was last given back.</summary>
	/// <value>The time of <see cref="Established"/> until then.</value>
	public required DateTimeOffset LastUsed { get; init; }
}
