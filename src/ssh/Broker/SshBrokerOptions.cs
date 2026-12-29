// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Ssh.Broker;

/// <summary>
/// The settings of the broker and its clients.
/// </summary>
/// <remarks>
/// <para>
/// It is settable, so that configuration can bind it.
/// </para>
/// <para>
/// Specification: none (GoldBull design).
/// </para>
/// </remarks>
public sealed class SshBrokerOptions
{
	/// <summary>Gets or sets whether connections are shared.</summary>
	/// <value><see langword="false"/> by default: no endpoint is made or used.</value>
	public bool Enabled { get; set; }

	/// <summary>Gets or sets where the broker listens.</summary>
	/// <value>
	/// The path of a Unix domain socket, or the name of a named pipe on Windows. <see langword="null"/>, the default,
	/// means one of the current user's own. A socket path is absolute and has no <c>.</c> or <c>..</c> part. Every
	/// directory above the socket is owned by the user or root and not writable by group or others, so a path below a
	/// shared temporary directory is refused.
	/// </value>
	public string? Endpoint { get; set; }

	/// <summary>Gets or sets whether the broker may start in an elevated process.</summary>
	/// <value>
	/// <see langword="false"/> by default: the broker does not start in an elevated process on Windows, or with the
	/// effective user id 0 on Linux, since every process of that user could use what it holds.
	/// </value>
	public bool AllowElevated { get; set; }

	/// <summary>Gets or sets how long a connection without channels stays.</summary>
	/// <value>10 minutes by default. It is positive and at most 49 days.</value>
	public TimeSpan IdleTimeout { get; set; } = TimeSpan.FromMinutes(10);

	/// <summary>Gets or sets the most undelivered data the broker holds for one connection.</summary>
	/// <value>In bytes; 16 MiB by default and at least 2 MiB. The broker does not start with less.</value>
	public int MaximumBufferedBytes { get; set; } = 16 * 1024 * 1024;
}
