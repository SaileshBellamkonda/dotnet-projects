// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Ssh.Client.Pooling;

/// <summary>
/// The settings of a connection pool.
/// </summary>
/// <remarks>
/// <para>
/// It is settable, so that configuration can bind it. Instances are not safe for changes from several threads at once.
/// </para>
/// <para>
/// Specification: none (GoldBull design).
/// </para>
/// </remarks>
public sealed class SshPoolOptions
{
	/// <summary>Gets or sets the most connections of one identity.</summary>
	/// <value>4 by default.</value>
	public int MaximumConnectionsPerIdentity { get; set; } = 4;

	/// <summary>Gets or sets the most connections of the pool.</summary>
	/// <value>100 by default.</value>
	public int MaximumConnections { get; set; } = 100;

	/// <summary>Gets or sets the most leases and pooled channels of one connection.</summary>
	/// <value>10 by default.</value>
	public int MaximumLeasesPerConnection { get; set; } = 10;

	/// <summary>Gets or sets the most callers of the pool that wait for a connection to come free.</summary>
	/// <value>1000 by default.</value>
	/// <remarks>
	/// <para>
	/// A caller that finds no place and no connection being made for it waits. One more than this many fails at once with
	/// an <see cref="SshPoolExhaustedException"/>. Zero lets none wait.
	/// </para>
	/// </remarks>
	public int MaximumWaiters { get; set; } = 1000;

	/// <summary>Gets or sets how long an unused connection is kept before it is disconnected.</summary>
	/// <value>10 minutes by default.</value>
	public TimeSpan IdleTimeout { get; set; } = TimeSpan.FromMinutes(10);

	/// <summary>Gets or sets how long a caller waits for a place.</summary>
	/// <value>30 seconds by default.</value>
	public TimeSpan RentTimeout { get; set; } = TimeSpan.FromSeconds(30);

	/// <summary>Gets or sets how long disposing the pool waits for its connections to close.</summary>
	/// <value>10 seconds by default.</value>
	public TimeSpan ShutdownTimeout { get; set; } = TimeSpan.FromSeconds(10);
}
